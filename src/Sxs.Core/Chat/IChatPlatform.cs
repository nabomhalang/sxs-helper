namespace Sxs.Core.Chat;

/// <summary>발송 버튼 지정 결과: 에뮬레이터 id 와 자리, 아니면 까닭.</summary>
public sealed record SpotPick(string? EmulatorId, SendSpot? Spot, string Error)
{
    public static SpotPick Fail(string why) => new(null, null, why);
}

/// <summary>엔터 한 번을 처리한 결과 (창의 「최근」 줄).</summary>
public sealed record SendNote(string EmulatorId, SendVerdict Verdict, double Diff, DateTimeOffset At)
{
    public string Text => new SendCheck(Verdict, 0, 0, Diff).Note(EmulatorId);
}

/// <summary>
/// 채팅 화면이 윈도우에 닿는 곳 (레지스트리 · 키보드 훅 · 화면 찍기 · 누르기). 창 없이 그림을 뽑을 때는 가짜를 넣는다.
/// </summary>
public interface IChatPlatform
{
    /// <summary>이전 버전 입력기 스위치가 켜져 있나. 못 읽으면 null.</summary>
    bool? ReadOldIme();

    /// <summary>켜기(값 1) · 끄기(값 지움). 못 쓰면 예외.</summary>
    void WriteOldIme(bool on);

    /// <summary>이 PC 가 켜진 때.</summary>
    DateTimeOffset BootTime { get; }

    /// <summary>윈도우 빌드 번호 (모르면 0).</summary>
    int WindowsBuild { get; }

    /// <summary>지금 마우스가 올라가 있는 곳을 발송 버튼으로 (에뮬레이터 창 위여야 한다).</summary>
    SpotPick PickAtCursor();

    /// <summary>엔터로 보내기 켜기. 자리는 엔터마다 <paramref name="spots"/> 로 새로 읽는다. 결과는 다른 스레드에서 <paramref name="report"/> 로.</summary>
    void StartEnterSend(Func<IReadOnlyDictionary<string, SendSpot>> spots, Action<SendNote> report);

    void StopEnterSend();

    bool EnterSendRunning { get; }
}
