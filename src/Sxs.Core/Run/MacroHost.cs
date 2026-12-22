using Sxs.Core.Gather;
using Sxs.Core.Homework;
using Sxs.Core.Screens;

namespace Sxs.Core.Run;

/// <summary>매크로를 켤 때 창이 받는 것: 기록 · 상태를 받는 쪽과 「멈춰 달라고 했나」.</summary>
public sealed record MacroHooks(IRunLog Log, Func<bool> StopRequested);

/// <summary>손잡이가 돌리는 일: 던전 매크로 · 일일 숙제 대신 사기 · 자동 채집 (한 번에 하나만).</summary>
public enum MacroKind
{
    Dungeon,
    Homework,
    Gather,
}

/// <summary>창이 그릴 때 한 번에 떠 가는 지금 모습.</summary>
/// <param name="StopAsked">멈춰 달라고 했는데 아직 도는 중.</param>
/// <param name="Status">매크로가 마지막으로 알린 상태 (이번에 켠 뒤로 없으면 null).</param>
/// <param name="Outcome">끝났으면 어떻게 끝났나 (도는 중 · 한 번도 안 켰으면 null).</param>
/// <param name="Problem">뜻밖의 오류로 끝났으면 그 까닭, 아니면 빈칸.</param>
/// <param name="Lines">기록의 마지막 줄들 (많아야 <see cref="MacroHost.KeepLines"/>).</param>
/// <param name="TotalLines">지금까지 나온 기록 줄 수 (창이 새 줄만 덧붙이려고 본다).</param>
/// <param name="Runs">지금까지 켠 횟수.</param>
public sealed record MacroSnapshot(
    bool Running, bool StopAsked, RunStatus? Status, LiveOutcome? Outcome, string Problem, IReadOnlyList<string> Lines, long TotalLines, int Runs)
{
    /// <summary>마지막으로 켠 일 (도는 중이면 지금 일).</summary>
    public MacroKind Kind { get; init; }

    /// <summary>숙제 사기가 끝났으면 그 결과 (던전 · 도는 중 · 뜻밖의 오류면 null).</summary>
    public HomeworkRun? Homework { get; init; }

    /// <summary>자동 채집이 끝났으면 그 결과 (다른 일 · 도는 중 · 뜻밖의 오류면 null).</summary>
    public GatherRun? Gather { get; init; }

    /// <summary>여러 나라를 이어서 도는 중이면 지금 걸음 (몇 번째 나라 · 손으로 옮기기를 기다리나). 아니면 null.</summary>
    public GatherTripStep? Step { get; init; }

    /// <summary>여러 나라를 이어서 돈 판이 끝났으면 그 결과 (다른 일 · 도는 중 · 뜻밖의 오류면 null).</summary>
    public GatherTripRun? Trip { get; init; }
}

/// <summary>
/// 창이 던전 매크로를 켜고 끄는 손잡이. PowerShell 판에서는 창과 매크로가 프로세스 둘이었고 파일(status.json · macro.log · STOP)로 말했다 —
/// 여기서는 한 프로그램 안에서 매크로가 뒤에서 돈다.
/// <list type="bullet">
/// <item>한 번에 하나만 돈다 (던전 매크로 · 일일 숙제 대신 사기 · 자동 채집 중 하나). 도는 중에 또 켜면 아무 일도 안 한다.</item>
/// <item>숙제 사기 · 자동 채집은 돌리는 길을 넘겨받았을 때만 켤 수 있다 (<see cref="CanRunHomework"/> · <see cref="CanRunGather"/> — 기본은 못 켬. 창 없는 시험이 진짜 에뮬레이터에 닿지 않게).</item>
/// <item>멈추기는 「멈춰 달라」 는 표시만 한다 — 매크로는 하던 동작을 끝내고 바퀴 맨 위에서 멈춘다.</item>
/// <item>매크로 안에서 무슨 오류가 나도 여기서 잡아 기록에 남긴다. 창은 죽지 않는다.</item>
/// </list>
/// 상태가 바뀔 때마다 <see cref="Changed"/> 를 부른다 (**매크로 스레드에서** 불린다 — 창은 자기 스레드로 넘겨서 그려야 한다).
/// </summary>
public sealed class MacroHost
{
    /// <summary>들고 있는 기록 줄 수 (창의 기록 칸에 보이는 만큼).</summary>
    public const int KeepLines = 300;

    private readonly object _gate = new();
    private readonly List<string> _lines = [];
    private readonly Func<LiveRequest, CancellationToken, Task<LiveOutcome>> _run;
    private readonly Func<HomeworkRequest, CancellationToken, Task<HomeworkRun>>? _homework;
    private readonly Func<GatherRequest, CancellationToken, Task<GatherRun>>? _gather;
    private readonly Func<GatherRequest, IReadOnlyList<GatherStop>, CancellationToken, Task<GatherTripRun>>? _trip;
    private readonly Func<DateTime> _now;
    private readonly HostLog _log;
    private volatile bool _stop;
    private bool _running;
    private RunStatus? _status;
    private LiveOutcome? _outcome;
    private HomeworkRun? _homeworkRun;
    private GatherRun? _gatherRun;
    private GatherTripStep? _step;
    private GatherTripRun? _tripRun;
    private MacroKind _kind;
    private string _problem = "";
    private long _total;
    private int _runs;
    private Task _task = Task.CompletedTask;

    /// <param name="run">매크로 돌리기 (기본은 <see cref="LiveSession.RunAsync"/>).</param>
    /// <param name="now">오류 줄에 적을 시각 (기본은 지금).</param>
    /// <param name="homework">숙제 사기 돌리기 (진짜는 <see cref="HomeworkSession.RunAsync"/>). **기본은 없음 = 숙제 사기를 못 켠다.**</param>
    /// <param name="gather">자동 채집 돌리기 (진짜는 <see cref="GatherSession.RunAsync"/>). **기본은 없음 = 자동 채집을 못 켠다.**</param>
    /// <param name="trip">여러 나라를 이어서 돌기 (진짜는 <see cref="GatherTrip.RunAsync"/>). **기본은 없음 = 이어서 돌기를 못 켠다.**</param>
    public MacroHost(Func<LiveRequest, CancellationToken, Task<LiveOutcome>>? run = null, Func<DateTime>? now = null,
        Func<HomeworkRequest, CancellationToken, Task<HomeworkRun>>? homework = null,
        Func<GatherRequest, CancellationToken, Task<GatherRun>>? gather = null,
        Func<GatherRequest, IReadOnlyList<GatherStop>, CancellationToken, Task<GatherTripRun>>? trip = null)
    {
        _run = run ?? LiveSession.RunAsync;
        _homework = homework;
        _gather = gather;
        _trip = trip;
        _now = now ?? (() => DateTime.Now);
        _log = new HostLog(this);
    }

    /// <summary>상태 · 기록이 바뀌었다. 매크로 스레드에서 불린다.</summary>
    public event Action? Changed;

    /// <summary>기록 한 줄이 생길 때마다 (파일에 적는 쪽). 매크로 스레드에서 불린다.</summary>
    public Action<string>? OnLine { get; set; }

    /// <summary>숙제 사기를 켤 수 있나 (돌리는 길을 넘겨받았나).</summary>
    public bool CanRunHomework => _homework is not null;

    /// <summary>자동 채집을 켤 수 있나 (돌리는 길을 넘겨받았나).</summary>
    public bool CanRunGather => _gather is not null;

    /// <summary>여러 나라를 이어서 돌 수 있나 (돌리는 길을 넘겨받았나).</summary>
    public bool CanRunTrip => _trip is not null;

    public bool Running
    {
        get
        {
            lock (_gate) return _running;
        }
    }

    /// <summary>지금 도는 일 (안 돌면 이미 끝난 일). 시험 · 끝나기를 기다릴 때.</summary>
    public Task Idle
    {
        get
        {
            lock (_gate) return _task;
        }
    }

    public MacroSnapshot Snapshot()
    {
        lock (_gate)
            return new MacroSnapshot(_running, _running && _stop, _status, _outcome, _problem, _lines.ToArray(), _total, _runs) { Kind = _kind, Homework = _homeworkRun, Gather = _gatherRun, Step = _running ? _step : null, Trip = _tripRun };
    }

    /// <summary>
    /// 매크로를 켠다. build 는 뒤 스레드에서 불린다 (자료 읽기 · 글자 읽기 켜기처럼 오래 걸리는 준비를 거기서 한다).
    /// 이미 도는 중이면 false.
    /// </summary>
    public bool Start(Func<MacroHooks, LiveRequest> build) => Begin(MacroKind.Dungeon, () => RunAsync(build));

    /// <summary>
    /// 일일 숙제 대신 사기를 켠다. build 는 뒤 스레드에서 불린다. 이미 도는 중이거나 돌리는 길이 없으면 false.
    /// </summary>
    public bool StartHomework(Func<MacroHooks, HomeworkRequest> build) =>
        _homework is { } run && Begin(MacroKind.Homework, () => RunHomeworkAsync(run, build));

    /// <summary>
    /// 자동 채집을 켠다. build 는 뒤 스레드에서 불린다. 이미 도는 중이거나 돌리는 길이 없으면 false.
    /// </summary>
    public bool StartGather(Func<MacroHooks, GatherRequest> build) =>
        _gather is { } run && Begin(MacroKind.Gather, () => RunGatherAsync(run, build));

    /// <summary>
    /// 여러 나라를 이어서 도는 자동 채집을 켠다 (<see cref="GatherTrip"/>). build 는 뒤 스레드에서 불린다. 이미 도는 중이거나 돌리는 길이 없으면 false.
    /// </summary>
    public bool StartGatherTrip(Func<MacroHooks, (GatherRequest Shared, IReadOnlyList<GatherStop> Stops)> build) =>
        _trip is { } run && Begin(MacroKind.Gather, () => RunTripAsync(run, build));

    private bool Begin(MacroKind kind, Func<Task> body)
    {
        lock (_gate)
        {
            if (_running) return false;
            _running = true;
            _stop = false;
            _kind = kind;
            _status = null;
            _outcome = null;
            _homeworkRun = null;
            _gatherRun = null;
            _step = null;
            _tripRun = null;
            _problem = "";
            _runs++;
            _task = Task.Run(body);
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>멈춰 달라고 한다. 하던 동작은 끝내고 멈춘다.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            if (!_running || _stop) return;
            _stop = true;
        }
        Changed?.Invoke();
    }

    private async Task RunAsync(Func<MacroHooks, LiveRequest> build)
    {
        LiveOutcome? outcome = null;
        string problem = "";
        try
        {
            var request = build(new MacroHooks(_log, () => _stop));
            outcome = await _run(request, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            problem = Fail(e, "매크로가 멈췄어요 — ");
        }
        lock (_gate)
        {
            _running = false;
            _outcome = outcome;
            _problem = problem;
        }
        Changed?.Invoke();
    }

    private async Task RunHomeworkAsync(Func<HomeworkRequest, CancellationToken, Task<HomeworkRun>> run, Func<MacroHooks, HomeworkRequest> build)
    {
        HomeworkRun? result = null;
        string problem = "";
        try
        {
            var request = build(new MacroHooks(_log, () => _stop));
            result = await run(request, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            problem = Fail(e, "숙제 사기가 멈췄어요 — ");
        }
        lock (_gate)
        {
            _running = false;
            _homeworkRun = result;
            _problem = problem;
        }
        Changed?.Invoke();
    }

    private async Task RunGatherAsync(Func<GatherRequest, CancellationToken, Task<GatherRun>> run, Func<MacroHooks, GatherRequest> build)
    {
        GatherRun? result = null;
        string problem = "";
        try
        {
            var request = build(new MacroHooks(_log, () => _stop));
            result = await run(request, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            problem = Fail(e, "자동 채집이 멈췄어요 — ");
        }
        lock (_gate)
        {
            _running = false;
            _gatherRun = result;
            _problem = problem;
        }
        Changed?.Invoke();
    }

    private async Task RunTripAsync(Func<GatherRequest, IReadOnlyList<GatherStop>, CancellationToken, Task<GatherTripRun>> run,
        Func<MacroHooks, (GatherRequest Shared, IReadOnlyList<GatherStop> Stops)> build)
    {
        GatherTripRun? result = null;
        string problem = "";
        try
        {
            var (shared, stops) = build(new MacroHooks(_log, () => _stop));
            result = await run(shared with { OnStep = SetStep }, stops, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            problem = Fail(e, "자동 채집이 멈췄어요 — ");
        }
        lock (_gate)
        {
            _running = false;
            _tripRun = result;
            _problem = problem;
        }
        Changed?.Invoke();
    }

    private void SetStep(GatherTripStep step)
    {
        lock (_gate) _step = step;
        Changed?.Invoke();
    }

    /// <summary>뜻밖의 오류를 기록에 남기고 까닭을 돌려준다: 자료가 잘못됐을 때는 그 말 그대로, 그 밖에는 무슨 오류인지도 같이.</summary>
    private string Fail(Exception e, string head)
    {
        string problem = e is GameDataException or ArgumentException ? e.Message : $"{e.GetType().Name}: {e.Message}";
        AddLine(ListRunLog.Format(_now(), head + problem), raise: false);
        return problem;
    }

    private void AddLine(string line, bool raise = true)
    {
        lock (_gate)
        {
            _lines.Add(line);
            if (_lines.Count > KeepLines) _lines.RemoveRange(0, _lines.Count - KeepLines);
            _total++;
        }
        try
        {
            OnLine?.Invoke(line);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 기록 파일에 못 적어도 매크로는 계속 돈다
        }
        if (raise) Changed?.Invoke();
    }

    private void SetStatus(RunStatus status)
    {
        lock (_gate) _status = status;
        Changed?.Invoke();
    }

    private sealed class HostLog(MacroHost host) : IRunLog
    {
        public void Line(DateTime at, string message) => host.AddLine(ListRunLog.Format(at, message));

        public void Status(RunStatus status) => host.SetStatus(status);
    }
}
