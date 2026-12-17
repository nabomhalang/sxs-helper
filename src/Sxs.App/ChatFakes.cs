using Sxs.Core.Chat;

namespace Sxs.App;

/// <summary>윈도우에 닿지 않는 채팅 (창 없이 시험할 때 기본) — 아무것도 읽거나 쓰지 않는다.</summary>
internal sealed class NoChat : IChatPlatform
{
    public bool? ReadOldIme() => null;
    public void WriteOldIme(bool on) => throw new NotSupportedException("이 창에서는 바꿀 수 없어요");
    public DateTimeOffset BootTime { get; } = DateTimeOffset.Now;
    public int WindowsBuild => 0;
    public SpotPick PickAtCursor() => SpotPick.Fail("이 창에서는 지정할 수 없어요");
    public void StartEnterSend(Func<IReadOnlyDictionary<string, SendSpot>> spots, Action<SendNote> report) => throw new NotSupportedException("이 창에서는 켤 수 없어요");
    public void StopEnterSend() { }
    public bool EnterSendRunning => false;
    public void StartBarKey(Action<BarGame> pressed, Action<string> problem) => throw new NotSupportedException("이 창에서는 켤 수 없어요");
    public void StopBarKey() { }
    public (WindowBox Game, WindowBox Work) BarPlace(BarGame game) => default;
    public void FocusGame(BarGame game) { }
    public Task<bool> CopyAsync(string text) => Task.FromResult(false);
    public Task<SendNote> PasteAsync(BarGame game, SendSpot? spot) => Task.FromResult(new SendNote(game.EmulatorId, SendVerdict.Error, 0, DateTimeOffset.Now, ByBar: true));
}

/// <summary>
/// 그림 · 단추 시험용 가짜 채팅: 레지스트리 대신 칸 하나, 지정은 지어낸 블루스택 자리, 엔터는 <see cref="Fire"/> 로 지어낸다.
/// 키보드 훅 · 화면 찍기 · 누르기는 하지 않는다.
/// </summary>
internal sealed class DemoChat(bool oldIme, DateTimeOffset boot, int build = 26300, string pickError = "") : IChatPlatform
{
    private Action<SendNote>? _report;
    public bool OldImeValue { get; private set; } = oldIme;
    public int Writes { get; private set; }

    public bool? ReadOldIme() => OldImeValue;

    public void WriteOldIme(bool on)
    {
        OldImeValue = on;
        Writes++;
    }

    public DateTimeOffset BootTime { get; } = boot;
    public int WindowsBuild { get; } = build;

    public SpotPick PickAtCursor() => pickError.Length > 0 ? SpotPick.Fail(pickError)
        : new SpotPick(ChatEmulators.BlueStacks, DemoSpot, "");

    /// <summary>지어낸 블루스택 발송 버튼 자리 (16:9 게임 화면 오른쪽 아래).</summary>
    public static SendSpot DemoSpot => new(0.93, 0.88, 1077, 606, Convert.ToBase64String(new byte[SendGate.PatchBytes]))
    {
        Aspect = 1077.0 / 606,
        Version = SendGate.SpotVersion,
    };

    /// <summary>0.9.0 에서 지정한 꼴 (창 크기에 묶임 · 다시 지정해야 함).</summary>
    public static SendSpot OldSpot => new(0.93, 0.88, 1600, 900, Convert.ToBase64String(new byte[13 * 13 * 3]));

    public void StartEnterSend(Func<IReadOnlyDictionary<string, SendSpot>> spots, Action<SendNote> report) => _report = report;
    public void StopEnterSend() => _report = null;
    public bool EnterSendRunning => _report is not null;

    private Action<BarGame>? _pressed;
    private Action<string>? _problem;
    private TaskCompletionSource<SendNote>? _sending;

    /// <summary>창이 시킨 일 (차례대로).</summary>
    public List<string> Asked { get; } = [];
    public bool BarKeyRunning => _pressed is not null;

    public void StartBarKey(Action<BarGame> pressed, Action<string> problem) => (_pressed, _problem) = (pressed, problem);
    public void StopBarKey() => (_pressed, _problem) = (null, null);
    public (WindowBox Game, WindowBox Work) BarPlace(BarGame game) => (new WindowBox(100, 100, 1077, 606), new WindowBox(0, 0, 1920, 1040));
    public void FocusGame(BarGame game) => Asked.Add("focus");

    /// <summary>클립보드 · 키보드를 건드리지 않고 시킨 일만 적는다. 끝은 <see cref="FinishSend"/> 가 낸다.</summary>
    public Task<bool> CopyAsync(string text)
    {
        Asked.Add("copy:" + text);
        return Task.FromResult(true);
    }

    public Task<SendNote> PasteAsync(BarGame game, SendSpot? spot)
    {
        Asked.Add($"paste:{(spot is null ? "자리없음" : "자리있음")}");
        _sending = new TaskCompletionSource<SendNote>();
        return _sending.Task;
    }

    public void FinishSend(SendVerdict verdict, DateTimeOffset at) => _sending?.SetResult(new SendNote(ChatEmulators.BlueStacks, verdict, 0, at, ByBar: true));

    /// <summary>게임 창에서 Alt + Enter 를 누른 것처럼.</summary>
    public void PressBarKey() => _pressed?.Invoke(new BarGame(1, ChatEmulators.BlueStacks));

    public void BarProblem(string why) => _problem?.Invoke(why);

    /// <summary>엔터 한 번을 처리한 것처럼 창에 알린다.</summary>
    public void Fire(SendVerdict verdict, DateTimeOffset at) => _report?.Invoke(new SendNote(ChatEmulators.BlueStacks, verdict, verdict == SendVerdict.Press ? 4 : 61, at));
}
