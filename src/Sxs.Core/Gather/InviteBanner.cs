using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>
/// 화면 왼쪽에서 나오는 초대 띠 — 「파티 초대: … [X] / [✓]」 (12-21 실제 게임: 미니맵을 누른 순간 큰 지도 위에 떴다. 왼쪽 끝 ~ x 530 · y 1069 ~ 1199).
/// 띠의 [X] · [✓] 는 큰 지도를 누르는 곳 · 재료를 누르는 범위(y 390 ~ 1205) 안에 있어서, 모르고 누르면 초대를 받아 버린다 →
/// 떠 있는 동안에는 아무것도 누르지 않고 사라지기를 기다린다 (띠 아래의 줄어드는 주황 막대가 남은 시간이다).
/// </summary>
public static class InviteBanner
{
    /// <summary>
    /// 수락(✓) 단추의 그림(data/gather/invite.png · 60 × 60 · 밝은 몸통 위의 불투명한 단추)이 놓이는 가로 자리.
    /// 띠가 화면 왼쪽 끝에 붙어 나와서 가로 자리는 늘 같다고 본다 (본 것은 한 번: 세로 1128).
    /// </summary>
    public const int MarkX = 446;

    /// <summary>세로로 훑는 범위 — 띠가 다른 높이에 뜰 수도 있어서 (본 적은 없다).</summary>
    public const int FromY = 200, ToY = 1500;

    /// <summary>초대 띠가 떠 있는가: 수락 단추의 그림이 그 가로 자리의 어느 높이에든 있다. 그림이 없으면 (자료를 못 읽음) 늘 false.</summary>
    public static bool Shown(Picture frame, Picture? mark) => mark is not null && Matcher.FindY(frame, mark, MarkX, FromY, ToY, Screens.ScreenTable.Threshold) >= 0;
}
