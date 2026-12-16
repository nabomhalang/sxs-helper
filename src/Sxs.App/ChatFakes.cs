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

    /// <summary>엔터 한 번을 처리한 것처럼 창에 알린다.</summary>
    public void Fire(SendVerdict verdict, DateTimeOffset at) => _report?.Invoke(new SendNote(ChatEmulators.BlueStacks, verdict, verdict == SendVerdict.Press ? 4 : 61, at));
}
