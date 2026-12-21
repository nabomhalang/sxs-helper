using System.Text.Json;

namespace Sxs.Core.Mac;

/// <summary>저장된 발송 버튼 자리 하나 (보이는 글 · 다시 지정해야 하나).</summary>
public sealed record MacChatSpot(string App, string Label, bool Ok);

/// <summary>맥 채팅 일꾼이 알려 준 지금 상태 (한 줄 = 통째로 새 상태).</summary>
public sealed record MacChatState
{
    /// <summary>손쉬운 사용 (엔터를 보고 누르기).</summary>
    public bool Accessibility { get; init; }

    /// <summary>화면 기록 (발송 버튼 자리 그림 대조).</summary>
    public bool Screen { get; init; }

    public bool EnterSend { get; init; }

    /// <summary>한글 입력칸 (게임 위에 뜨는 작은 칸 → 붙여 넣기).</summary>
    public bool KoreanBar { get; init; }

    /// <summary>한글 입력칸 단축키를 못 맡은 까닭 (없으면 빈칸).</summary>
    public string BarError { get; init; } = "";

    /// <summary>발송 버튼 자리를 찍을 때까지 남은 초. 세고 있지 않으면 null.</summary>
    public int? Countdown { get; init; }

    public bool Picking { get; init; }
    public string PickError { get; init; } = "";
    public string PickDone { get; init; } = "";

    /// <summary>「최근」 줄 (아직 없으면 빈칸).</summary>
    public string Last { get; init; } = "";

    /// <summary>마지막 엔터를 눌러 보냈나 (Last 가 있을 때만 뜻이 있다).</summary>
    public bool LastSent { get; init; }

    public int Sent { get; init; }
    public int Skipped { get; init; }
    public string SaveError { get; init; } = "";

    /// <summary>권한을 한 번이라도 물었나 — 켰는데 그대로면 앱을 껐다 켜야 한다.</summary>
    public bool Asked { get; init; }

    public IReadOnlyList<MacChatSpot> Spots { get; init; } = [];
    public string SettingsPath { get; init; } = "";

    public bool Permitted => Accessibility && Screen;

    /// <summary>{"ev":"state",…} 한 줄. 상태가 아니거나 깨졌으면 null.</summary>
    public static MacChatState? Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || Text(root, "ev") != "state") return null;
        var spots = new List<MacChatSpot>();
        if (root.TryGetProperty("spots", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var item in list.EnumerateArray())
                if (item.ValueKind == JsonValueKind.Object) spots.Add(new(Text(item, "app"), Text(item, "label"), Flag(item, "ok")));
        return new MacChatState
        {
            Accessibility = Flag(root, "accessibility"),
            Screen = Flag(root, "screen"),
            EnterSend = Flag(root, "enter"),
            KoreanBar = Flag(root, "bar"),
            BarError = Text(root, "barError"),
            Countdown = root.TryGetProperty("countdown", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : null,
            Picking = Flag(root, "picking"),
            PickError = Text(root, "pickError"),
            PickDone = Text(root, "pickDone"),
            Last = Text(root, "last"),
            LastSent = Text(root, "lastVerdict") == "press",
            Sent = Number(root, "sent"),
            Skipped = Number(root, "skipped"),
            SaveError = Text(root, "saveError"),
            Asked = Flag(root, "asked"),
            Spots = spots,
            SettingsPath = Text(root, "settingsPath"),
        };
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static int Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;
}

/// <summary>맥 채팅 화면이 쓰는 것 (창 없는 점검에서는 가짜).</summary>
public interface IMacChat : IDisposable
{
    /// <summary>못 쓰면 그 까닭 (일꾼을 못 켬 · 꺼짐). 쓸 수 있으면 빈칸.</summary>
    string Problem { get; }

    MacChatState State { get; }

    /// <summary>상태나 까닭이 바뀌었다 (아무 스레드에서나 불린다).</summary>
    event Action? Changed;

    void SetEnterSend(bool on);
    void SetKoreanBar(bool on);
    void Pick();
    void CancelPick();
    void ClearSpots();
    void AskAccessibility();
    void AskScreen();

    /// <summary>진단 글 (문제가 생겼을 때 붙여 넣을 것). 못 받으면 빈칸.</summary>
    Task<string> DiagnosticsAsync();

    /// <summary>일꾼을 켠다 (이미 켜져 있으면 그대로). 키 화면으로 잠겨 있다가 풀렸을 때.</summary>
    void Wake() { }

    /// <summary>일꾼을 끈다 — 엔터 보기 · 한글 입력칸이 멈춘다 (스위치 값은 일꾼이 저장해 둔 그대로). 키 화면으로 잠글 때.</summary>
    void Sleep() { }
}

/// <summary>
/// 맥 채팅: 일꾼(`--serve-chat`)을 켜 두고 상태를 받는다. 엔터 보기 · 누르기 · 화면 찍기는 전부 일꾼이 한다.
/// 일꾼이 뜻밖에 꺼지면 한 번은 스스로 다시 켠다 (두 번째부터는 까닭을 보여 주고 멈춘다).
/// </summary>
public sealed class MacChat : IMacChat
{
    public static readonly IReadOnlyList<string> Args = ["--serve-chat"];

    private readonly string _file;
    private readonly Lock _gate = new();
    private HelperProcess? _helper;
    private TaskCompletionSource<string>? _diag;
    private MacChatState _state = new();
    private string _problem = "";
    private int _restarts;
    private bool _disposed;

    /// <param name="start">false 면 <see cref="Wake"/> 할 때까지 일꾼을 안 켠다 (키를 확인하기 전).</param>
    public MacChat(string helperFile, bool start = true)
    {
        _file = helperFile;
        if (start) lock (_gate) StartLocked();
    }

    public void Wake()
    {
        lock (_gate)
        {
            if (_disposed || _helper is not null) return;
            _restarts = 0;
            StartLocked();
        }
        Changed?.Invoke();
    }

    public void Sleep()
    {
        HelperProcess? helper;
        lock (_gate)
        {
            helper = _helper;
            _helper = null;         // 꺼지는 일꾼의 마지막 줄은 남의 것으로 보고 넘긴다 (다시 켜지 않는다)
            _diag?.TrySetResult("");
            _diag = null;
        }
        helper?.Dispose();
        Changed?.Invoke();
    }

    public event Action? Changed;

    public string Problem
    {
        get { lock (_gate) return _problem; }
    }

    public MacChatState State
    {
        get { lock (_gate) return _state; }
    }

    private void StartLocked()
    {
        HelperProcess? mine = null;
        mine = HelperProcess.Start(_file, Args, line => OnLine(mine, line), out string problem);
        _helper = mine;
        _problem = problem;
    }

    private void OnLine(HelperProcess? from, string? line)
    {
        if (line is null)
        {
            lock (_gate)
            {
                if (_disposed || (from is not null && !ReferenceEquals(from, _helper))) return;
                _diag?.TrySetResult("");
                _diag = null;
                _helper?.Dispose();
                _helper = null;
                if (_restarts++ < 1) StartLocked();
                else _problem = "채팅 도우미가 꺼졌어요 · 앱을 껐다 켜 주세요";
            }
            Changed?.Invoke();
            return;
        }
        try
        {
            using var doc = JsonDocument.Parse(line);
            if (MacChatState.Parse(doc.RootElement) is { } state)
            {
                lock (_gate)
                {
                    _state = state;
                    _problem = "";
                }
                Changed?.Invoke();
            }
            else if (doc.RootElement.TryGetProperty("ev", out var ev) && ev.GetString() == "diag")
            {
                string text = doc.RootElement.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
                TaskCompletionSource<string>? waiting;
                lock (_gate)
                {
                    waiting = _diag;
                    _diag = null;
                }
                waiting?.TrySetResult(text);
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // 모르는 줄은 넘긴다
        }
    }

    private void Send(object message)
    {
        HelperProcess? helper;
        lock (_gate) helper = _helper;
        helper?.Write(JsonSerializer.Serialize(message));
    }

    public void SetEnterSend(bool on) => Send(new { op = "enter", on });
    public void SetKoreanBar(bool on) => Send(new { op = "bar", on });
    public void Pick() => Send(new { op = "pick" });
    public void CancelPick() => Send(new { op = "cancel" });
    public void ClearSpots() => Send(new { op = "clear" });
    public void AskAccessibility() => Send(new { op = "ask", what = "accessibility" });
    public void AskScreen() => Send(new { op = "ask", what = "screen" });

    public async Task<string> DiagnosticsAsync()
    {
        var waiting = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (_helper is not { Alive: true }) return "";
            _diag?.TrySetResult("");
            _diag = waiting;
        }
        Send(new { op = "diag" });
        var done = await Task.WhenAny(waiting.Task, Task.Delay(TimeSpan.FromSeconds(10))).ConfigureAwait(false);
        return done == waiting.Task ? await waiting.Task.ConfigureAwait(false) : "";
    }

    public void Dispose()
    {
        HelperProcess? helper;
        lock (_gate)
        {
            _disposed = true;
            helper = _helper;
            _helper = null;
        }
        helper?.Dispose();
    }
}
