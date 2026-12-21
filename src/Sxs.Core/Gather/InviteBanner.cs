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

    /// <summary>가로로 훑는 폭 (양쪽으로) — 띠가 한두 점 옆에 그려져도 알아보게. 한 점 밀리면 차이가 14, 두 점이면 28 이다.</summary>
    public const int SlackX = 2;

    /// <summary>
    /// 맞았다고 보는 평균 색 차이. 화면을 알아보는 다른 조각(6)보다 느슨하다 — 놓치면 초대를 받아 버릴 수 있고, 잘못 봐도 잠깐 기다릴 뿐이라서.
    /// 띠 없는 실제 화면 1,035장에서 가장 비슷한 곳이 63.5 (가로 ±2점까지 훑어도) 라 이 값으로도 잘못 볼 여지가 멀다.
    /// </summary>
    public const double Threshold = 25;

    /// <summary>
    /// 초대 띠가 떠 있는가: 수락 단추의 그림이 그 가로 자리(±<see cref="SlackX"/>)의 어느 높이에든 있다. 그림이 없으면 (자료를 못 읽음) 늘 false.
    /// 살필 때마다 부르는 것이라 (캔 것의 띠는 2초쯤만 뜬다) 성긴 점으로 먼저 거르고, 걸린 자리만 그림 전체로 잰다 — 한 장에 3ms 쯤 (그림 전체로만 훑으면 25ms).
    /// </summary>
    public static bool Shown(Picture frame, Picture? mark)
    {
        if (mark is null || MarkX - SlackX < 0 || MarkX + SlackX + mark.Width > frame.Width) return false;
        int y1 = Math.Min(ToY, frame.Height - mark.Height);
        for (int y = FromY; y <= y1; y++)
            for (int x = MarkX - SlackX; x <= MarkX + SlackX; x++)
                if (Rough(frame, mark, x, y) && Matcher.Diff(frame, mark, x, y) <= Threshold) return true;
        return false;
    }

    /// <summary>성긴 점(가로 · 세로 여섯 점마다 하나)의 평균 색 차이가 기준의 두 배 안인가 — 그림 전체로 잴 자리만 남긴다.</summary>
    private static bool Rough(Picture frame, Picture mark, int x, int y)
    {
        const int Step = 6;
        byte[] f = frame.Rgb, t = mark.Rgb;
        long sum = 0;
        int n = 0;
        for (int j = Step / 2; j < mark.Height; j += Step)
        {
            int fo = ((y + j) * frame.Width + x + Step / 2) * 3, to = (j * mark.Width + Step / 2) * 3;
            for (int i = Step / 2; i < mark.Width; i += Step, fo += Step * 3, to += Step * 3)
            {
                sum += Math.Abs(f[fo] - t[to]) + Math.Abs(f[fo + 1] - t[to + 1]) + Math.Abs(f[fo + 2] - t[to + 2]);
                n += 3;
            }
        }
        return sum <= 2 * Threshold * n;
    }
}
