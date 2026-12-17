namespace Sxs.Core.Chat;

/// <summary>발송 버튼 지정 결과: 에뮬레이터 id 와 자리, 아니면 까닭.</summary>
public sealed record SpotPick(string? EmulatorId, SendSpot? Spot, string Error)
{
    public static SpotPick Fail(string why) => new(null, null, why);
}

/// <summary>엔터 한 번 · 한글 입력칸에서 보내기 한 번을 처리한 결과 (창의 「최근」 줄).</summary>
public sealed record SendNote(string EmulatorId, SendVerdict Verdict, double Diff, DateTimeOffset At, bool ByBar = false)
{
    public string Text => ByBar ? KoreanBarPlan.Note(Verdict) : new SendCheck(Verdict, 0, 0, Diff).Note(EmulatorId);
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

    /// <summary>
    /// 한글 입력칸 켜기: 게임 창이 맨 앞일 때만 Alt + Enter 를 맡고, 눌리면 다른 스레드에서 <paramref name="pressed"/> 로 알린다.
    /// 그 키를 못 맡으면 까닭을 <paramref name="problem"/> 으로 (풀리면 빈 글).
    /// </summary>
    void StartBarKey(Action<BarGame> pressed, Action<string> problem);

    void StopBarKey();

    /// <summary>게임 창 자리 · 그 모니터에서 쓸 수 있는 곳 (부른 스레드의 화면 배율 기준 픽셀).</summary>
    (WindowBox Game, WindowBox Work) BarPlace(BarGame game);

    /// <summary>게임 창을 다시 맨 앞으로 (입력칸을 닫기 직전에 — 우리가 맨 앞일 때만 윈도우가 들어준다).</summary>
    void FocusGame(BarGame game);

    /// <summary>
    /// 글을 클립보드로 옮긴다. 게임을 앞으로 보내기 <b>전에</b> 부른다: LD플레이어는 창이 키보드 초점을 받는 순간에만
    /// 클립보드를 가져가서, 그 뒤에 쓰면 이전에 복사한 글이 붙는다.
    /// </summary>
    Task<bool> CopyAsync(string text);

    /// <summary>클립보드에 든 글을 게임에 Ctrl+V → 자리를 지정해 뒀으면 발송 버튼까지. 예외를 안 던진다.</summary>
    Task<SendNote> PasteAsync(BarGame game, SendSpot? spot);
}
