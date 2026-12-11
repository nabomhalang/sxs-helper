using Sxs.Core.Emulators;
using Sxs.Core.People;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Core.Run;

/// <summary>던전 매크로를 어떻게 돌릴지. PowerShell 판 macro.ps1 의 인자들.</summary>
public sealed record RunOptions
{
    /// <summary>이만큼 돌면 멈춘다 (0 = 끝없이).</summary>
    public int MaxCycles { get; init; }

    /// <summary>이만큼 지나면 멈춘다 (0 = 시간 제한 없음).</summary>
    public double MaxHours { get; init; }

    /// <summary>아는 화면이 이만큼(분) 안 나오면 멈춘다.</summary>
    public int IdleLimitMin { get; init; } = 10;

    /// <summary>쉬는 시간 끄기.</summary>
    public bool NoBreaks { get; init; }

    /// <summary>결과 화면 따봉 끄기.</summary>
    public bool NoThumbs { get; init; }

    /// <summary>
    /// 결과 화면에 「보상 수령」 이 남아 있으면 「보상 수령 → 확인」 을 누른다 (보상 수령 횟수 1회 소모).
    /// 기본은 꺼짐: 안 누르고 기다린다. 확인 창을 읽을 수단이 없으면 켜도 꺼진 것으로 돈다.
    /// </summary>
    public bool ClaimReward { get; init; }

    /// <summary>블랙리스트 끄기 (수락 화면에서 이름을 안 본다).</summary>
    public bool NoBlacklist { get; init; }

    /// <summary>파트너(게임이 채워 주는 동료)가 낀 매칭은 거절.</summary>
    public bool SkipPartner { get; init; }

    /// <summary>시험용: 고른 (던전, 난이도) 화면까지 가면 매칭은 안 누르고 멈춘다.</summary>
    public bool StopAtTarget { get; init; }

    /// <summary>
    /// 할 일 표 · 화면 지도 어디에도 없는 화면이 판 밖에서 이만큼(초) 그대로면 한 장 남긴다 (<see cref="RunParts.Unknown"/> 이 있을 때 · 0 = 안 모음).
    /// PowerShell 판 macro.ps1 -CollectAfterSec.
    /// </summary>
    public int CollectAfterSec { get; init; }

    public const int DefaultCollectAfterSec = 30;
}

/// <summary>보상 수령 확인 창에서 찾은 노란 「확인」 단추(Ok)와 그 안쪽 누를 칸(Tap).</summary>
public sealed record ClaimConfirm(Box Ok, Box Tap);

/// <summary>
/// 이 화면이 「보상 수령 횟수 1회를 소모하여 … 수령하시겠습니까?」 확인 창인지 본다 (글자로 읽는다 — 윈도우 글자 읽기가 있어야 한다).
/// 같은 꼴의 다른 창(루나를 쓰는 기부 · 구매 · 임대)은 아니라고 답해야 한다.
/// </summary>
public interface IClaimConfirmFinder
{
    /// <summary>확인 창이면 단추 자리, 아니면 null.</summary>
    ClaimConfirm? Find(Picture frame);
}

/// <summary>블랙리스트에서 찾은 사람: 이름과 어떻게 알아봤는지 (기록에 적는 말).</summary>
public sealed record BlackHit(string Name, string How);

/// <summary>블랙리스트 · 최근 만난 사람 장부.</summary>
public interface IPeopleBook
{
    /// <summary>블랙리스트에 있는 사람 수.</summary>
    int BlackCount { get; }

    /// <summary>글자 읽기를 못 쓰면 그 까닭 (그때는 이름 그림으로만 맞춘다). 쓸 수 있으면 빈칸.</summary>
    string ReaderProblem { get; }

    /// <summary>
    /// 수락 화면에서 본 사람들을 살핀다. remember 면 「최근 만난 사람」 에 남긴다.
    /// 블랙리스트에 있는 사람이 있으면 그 사람, 없으면 null.
    /// </summary>
    BlackHit? Check(Picture frame, MatchNames names, bool remember);
}

/// <summary>던전 매크로가 바깥에서 받는 것들.</summary>
public sealed record RunParts
{
    public required IEmulator Emulator { get; init; }
    public required IClock Clock { get; init; }
    public required IRandom Random { get; init; }
    public required IRunLog Log { get; init; }

    /// <summary>멈춰 달라는 요청이 왔는가. 바퀴 맨 위와 쉬는 동안에만 본다 — 누르는 도중에는 안 끊는다.</summary>
    public Func<bool> StopRequested { get; init; } = () => false;

    /// <summary>화면 지도 (던전 흐름 밖 화면의 이름을 기록에 적는 데만 쓴다). 없어도 돈다.</summary>
    public Atlas? Atlas { get; init; }

    /// <summary>지도를 못 읽었으면 그 까닭.</summary>
    public string AtlasProblem { get; init; } = "";

    /// <summary>보상 수령 확인 창을 읽는 것. 없으면 「결과에서 보상 받기」 는 꺼진 것으로 돈다.</summary>
    public IClaimConfirmFinder? ClaimConfirm { get; init; }

    /// <summary>확인 창을 읽을 수 없는 까닭 (기록에 적는다).</summary>
    public string ClaimConfirmProblem { get; init; } = "";

    /// <summary>블랙리스트 장부. 없으면 아무도 거절하지 않는다 (이름이 보일 때까지 기다리는 것은 그대로).</summary>
    public IPeopleBook? People { get; init; }

    /// <summary>모르는 화면을 남기는 곳. 없으면 안 모은다. 남기다 오류가 나도 매크로는 멈추지 않는다 (그 판에는 더 안 모음).</summary>
    public IUnknownScreens? Unknown { get; init; }
}
