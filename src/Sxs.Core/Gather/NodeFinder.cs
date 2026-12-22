using Sxs.Core.Maps;
using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>재료 둘레에 도는 빛의 색.</summary>
public enum NodeLight { None, White, Blue, Purple }

/// <summary>
/// 재료 둘레의 빛을 찾은 것: 고리 가운데 (X, Y) · 반지름 · 빛이 보인 각도 칸 수(72칸 중) · 흰 빛 · 파란 빛 · 가장 길게 이어진 칸 수 · 보랏빛 ·
/// 가장 길게 이어진 빛의 맞은편(±45도)에 걸린 칸 수.
/// </summary>
public readonly record struct NodeHit(int X, int Y, int Radius, int Hits, int White, int Blue, int Longest, int Purple = 0, int Across = 0)
{
    /// <summary>
    /// 재료로 치는 기준: 빛이 스무 칸 넘게 보이고, 그중 열 칸(50도) 넘게 이어져 있다.
    /// 파란 빛은 다른 것에 거의 안 걸리므로(실제 화면의 빈 칸 · 나무 · 바위에서 많아야 2칸) 열두 칸 · 이어진 여섯 칸이면 된다 —
    /// 빛이 돌다가 재료 그림에 반쯤 가린 순간에도 놓치지 않게.
    /// 빛이 한 바퀴를 거의 다 돌면 재료가 아니다 — 방금 누른 자리에 잠깐 뜨는 노란 동그라미가 그렇다 (72칸 중 71칸). 재료의 빛은 많아야 33칸이었다.
    /// </summary>
    public bool IsNode => Light != NodeLight.None;

    /// <summary>빛의 색 (보랏빛이 기준을 넘으면 보라 · 파란 빛이 넘으면 파랑 · 아니면 흰 빛 기준 · 다 아니면 없음).</summary>
    public NodeLight Light => Hits > NodeFinder.MaxHits ? NodeLight.None
        : Purple >= NodeFinder.MinPurple && Longest >= NodeFinder.MinBlueLongest && Across >= NodeFinder.MinAcross ? NodeLight.Purple
        : Blue >= NodeFinder.MinBlue && Longest >= NodeFinder.MinBlueLongest && Across >= NodeFinder.MinAcross ? NodeLight.Blue
        : Hits >= NodeFinder.MinHits && Longest >= NodeFinder.MinLongest ? NodeLight.White
        : NodeLight.None;
}

/// <summary>
/// 월드 화면에서 캘 수 있는 재료 알아보기 — 재료 둘레에는 가는 빛 두 줄이 반지름 37점쯤에서 돈다 (감자 = 흰 빛 · 두두베리 = 파란 빛).
/// 재료 그림을 하나하나 외우지 않고 그 빛만 본다: 반지름 R 의 점이 바로 안쪽 · 바깥쪽 **둘 다보다** 밝거나(흰 빛) 파란(파란 빛) 각도를 센다.
/// 나무 · 바위의 가장자리도 군데군데 걸리지만 길게 이어지지는 않는다 (실제 화면: 재료 11 ~ 13칸 · 그 밖 8칸 이하).
/// </summary>
public static class NodeFinder
{
    public const int MinHits = 20, MinLongest = 10, MinBlue = 12, MinBlueLongest = 6, MaxHits = 50;

    /// <summary>
    /// 파란 빛 · 보랏빛은 **맞은편에도** 이만큼은 걸려야 한다 — 재료의 빛은 두 줄이 마주 보고 있다.
    /// 12-20 안개의 나라: 해초 잎의 가장자리가 한쪽에만 12 ~ 14칸 이어진 파란 빛으로 읽혔다 (장면 183장 중 9곳 · 맞은편 0 ~ 1칸).
    /// 진짜(꽃잎어 · 갑각밤)는 물고기 몸이 한 줄을 반쯤 가린 순간에도 맞은편에 4칸은 보였다.
    /// </summary>
    public const int MinAcross = 3;

    /// <summary>맞은편으로 치는 폭: 가장 길게 이어진 빛의 가운데에서 반 바퀴 돈 곳의 ±45도 (5도씩 9칸).</summary>
    private const int AcrossReach = 9;

    /// <summary>보랏빛으로 치는 각도 칸 수 (파란 빛과 같은 문턱).</summary>
    public const int MinPurple = 12;

    /// <summary>
    /// 보랏빛: 「빨강 · 파랑 중 낮은 쪽 − 초록」 이 이만큼은 되고(<see cref="PurpleMin"/>), 바로 안쪽 · 바깥쪽보다 이만큼 높다(<see cref="PurpleStep"/>).
    /// 파란 빛(연보라에 가까운 하늘색 — 빨강과 초록이 비슷하다)은 앞의 값이 0 근처라 안 걸린다.
    /// </summary>
    public const int PurpleMin = 30, PurpleStep = 35;

    /// <summary>칸 가운데를 잘못 짚은 만큼(±16점) 옮겨 가며 본다.</summary>
    public const int Reach = 16;

    private const int Angles = 72, MinRadius = 31, MaxRadius = 41, Side = 6;

    /// <summary>고리가 그림 밖으로 안 나가려면 가운데가 가장자리에서 이만큼은 떨어져 있어야 한다.</summary>
    public const int Margin = Reach + MaxRadius + Side + 2;

    /// <summary>
    /// 그 등급 재료에 도는 빛의 색: 희귀 = 흰 빛 (감자 · 가시열매 · 아쿠아 댄서) · 영웅 = 파란 빛 (두두베리 · 갑각밤 · 꽃잎어) ·
    /// 가장 귀한 등급 = 보랏빛 (오아시스의 별 · 문어 — 12-20 에 받은 화면 두 장에서 본 것 · 새알은 미루어 본 것).
    /// 정제 광석(붉은 수정)에도 파란 빛이 돌지만 캐지 않는다 (번개를 쓰는지 아직 모른다) → None.
    /// </summary>
    public static NodeLight LightOf(GatherKind kind) => kind switch
    {
        GatherKind.Rare => NodeLight.White,
        GatherKind.Epic => NodeLight.Blue,
        GatherKind.Legendary => NodeLight.Purple,
        _ => NodeLight.None,
    };

    /// <summary>
    /// 빛만 보고 믿고 누를 수 있는 등급인가. **파란 빛 · 보랏빛이다.**
    /// 파란 빛: 맞은편에도 걸려야 한다는 조건(<see cref="MinAcross"/>)을 두면, 12-20 에 훑은 실제 화면 743장(숲 239 · 바위 321 · 안개 183)에서
    /// 빛이 도는 것(두두베리 · 갑각밤 · 꽃잎어 · 정제 광석 · 조개) 말고 걸린 것은 네 곳이다: 숲의 유적 벽 무늬 한 장면 · 바위의 물음표 석상 두 곳(세 장면 중 한 장면씩) ·
    /// 화면 위쪽의 깃발 단추 옆 (재료를 찾는 범위 밖). 한 자리를 두 번 봐서 두 번 다 보여야 누르므로 깜빡 걸리는 것은 안 눌린다.
    /// 조건이 없을 때는 안개의 나라 해초 잎에만 아홉 곳이 걸렸다.
    /// 보랏빛: 실제 화면 617장에서 한 번도 안 걸렸다 — 다만 진짜 보랏빛 재료는 받은 화면(크기를 줄인 것) 한 장에서만 맞춰 봤다.
    /// 흰 빛은 석상 · 캐릭터 · 고른 칸의 테두리 · 알림 글에도 재료만큼 걸리고 (20 ~ 29칸 · 이어진 10 ~ 16칸 — 진짜 감자가 22 ~ 27칸 · 12 ~ 13칸),
    /// 12-19 실제 게임에서는 두두베리 자리 옆의 벼를 재료로 보고 캤다. 그래서 흰 빛의 재료는 그림이 있을 때만 캔다.
    /// </summary>
    public static bool Trusted(GatherKind kind) => LightOf(kind) is NodeLight.Blue or NodeLight.Purple;

    /// <summary>이 빛이 그 등급 재료의 것인가 — 색이 맞아야 한다 (두두베리 자리의 흰 빛은 두두베리가 아니다).</summary>
    public static bool Sees(GatherKind kind, NodeHit hit) => LightOf(kind) is var want && want != NodeLight.None && hit.Light == want;

    private static readonly (double Cos, double Sin)[] Turn =
        Enumerable.Range(0, Angles).Select(k => (Math.Cos(2 * Math.PI * k / Angles), Math.Sin(2 * Math.PI * k / Angles))).ToArray();

    /// <summary>(cx, cy) 둘레에서 가장 잘 맞는 고리. 가장자리에 너무 가까우면 빈 값.</summary>
    public static NodeHit Probe(Picture frame, int cx, int cy)
    {
        if (cx < Margin || cy < Margin || cx >= frame.Width - Margin || cy >= frame.Height - Margin) return default;
        var best = default(NodeHit);
        Span<bool> marks = stackalloc bool[Angles];
        for (int oy = -Reach; oy <= Reach; oy += 2)
            for (int ox = -Reach; ox <= Reach; ox += 2)
                for (int radius = MinRadius; radius <= MaxRadius; radius++)
                {
                    int x0 = cx + ox, y0 = cy + oy, white = 0, blue = 0, purple = 0;
                    for (int k = 0; k < Angles; k++)
                    {
                        var light = LightAt(frame, x0, y0, radius, k);
                        marks[k] = light != NodeLight.None;
                        if (light == NodeLight.Purple) purple++;
                        else if (light == NodeLight.White) white++;
                        else if (light == NodeLight.Blue) blue++;
                    }
                    if (white + blue + purple <= best.Hits) continue;
                    int longest = 0, run = 0, end = 0;
                    for (int k = 0; k < Angles * 2 && run < Angles; k++)
                    {
                        run = marks[k % Angles] ? run + 1 : 0;
                        if (run > longest) (longest, end) = (run, k);
                    }
                    int opposite = end - (longest - 1) / 2 + Angles / 2, across = 0;
                    for (int k = opposite - AcrossReach; longest > 0 && k <= opposite + AcrossReach; k++)
                        if (marks[k % Angles]) across++;
                    best = new NodeHit(x0, y0, radius, white + blue + purple, white, blue, longest, purple, across);
                }
        return best;
    }

    /// <summary>고리의 k번째 각도(5도씩)에 걸린 빛의 색 — 그 점이 바로 안쪽 · 바깥쪽 둘 다보다 밝거나(흰 빛) 파랗거나(파란 빛) 보라다(보랏빛).</summary>
    private static NodeLight LightAt(Picture frame, int x0, int y0, int radius, int k)
    {
        var (cos, sin) = Turn[k];
        int p = At(frame, x0 + radius * cos, y0 + radius * sin);
        int outer = At(frame, x0 + (radius + Side) * cos, y0 + (radius + Side) * sin);
        int inner = At(frame, x0 + (radius - Side) * cos, y0 + (radius - Side) * sin);
        int r = Math.Min(frame.Rgb[p] - frame.Rgb[outer], frame.Rgb[p] - frame.Rgb[inner]);
        int g = Math.Min(frame.Rgb[p + 1] - frame.Rgb[outer + 1], frame.Rgb[p + 1] - frame.Rgb[inner + 1]);
        int b = Math.Min(frame.Rgb[p + 2] - frame.Rgb[outer + 2], frame.Rgb[p + 2] - frame.Rgb[inner + 2]);
        int redUp = Math.Max(0, Math.Max(frame.Rgb[p] - frame.Rgb[outer], frame.Rgb[p] - frame.Rgb[inner]));
        // 보랏빛을 먼저 본다 — 어두운 바닥(물속) 위에서는 세 색이 다 올라 흰 빛으로도, 모래 위에서는 파랑만 올라 파란 빛으로도 읽힌다
        int violet = Violet(frame, p);
        if (violet >= PurpleMin && violet - Math.Max(Violet(frame, outer), Violet(frame, inner)) >= PurpleStep) return NodeLight.Purple;
        if (Math.Min(r, Math.Min(g, b)) >= 8) return NodeLight.White;
        return b - redUp >= 30 ? NodeLight.Blue : NodeLight.None;
    }

    /// <summary>찾은 고리의 각도마다 걸린 빛을 글자로 (72칸 · 「.」 없음 · w 흰 · b 파랑 · p 보라) — 알아보기를 맞춰 볼 때 쓴다.</summary>
    public static string Marks(Picture frame, NodeHit hit)
    {
        if (hit.Radius == 0) return "";
        return string.Create(Angles, (frame, hit), static (span, s) =>
        {
            for (int k = 0; k < Angles; k++)
                span[k] = LightAt(s.frame, s.hit.X, s.hit.Y, s.hit.Radius, k) switch { NodeLight.Purple => 'p', NodeLight.White => 'w', NodeLight.Blue => 'b', _ => '.' };
        });
    }

    private static int At(Picture frame, double x, double y) => ((int)y * frame.Width + (int)x) * 3;

    /// <summary>
    /// 「공허의 틈」 을 재는 동그라미의 반지름. 틈에서 옆으로 뻗은 번개 가닥에 걸린 고리는 가운데가 틈의 몸 밖 40 ~ 50점에 잡히기도 해서, 고리(반지름 31 ~ 41점)보다 넉넉히 넓게 본다.
    /// (60점으로 재면 그런 곳이 1 ~ 6% 로 떨어져 문턱을 빠져나갔다 — 12-21 화면 한 장의 세 곳.)
    /// </summary>
    public const int RiftRadius = 100;

    /// <summary>동그라미 안의 점 중 「짙은 남보라」 가 이만큼 넘으면 틈에 걸린 빛이다.</summary>
    public const double RiftShare = 0.08;

    /// <summary>
    /// (x, y) 의 빛이 「공허의 틈」 에 걸린 것인가 — 밝은 보라 번개가 두른 짙은 남보라 수정 (가로 110 · 세로 280점쯤). 12-21 부터 나라 곳곳에 서 있다.
    /// 그 가장자리와 번개 가닥이 보랏빛 고리로 읽힌다: 12-21 실제 게임에서 오아시스의 별 자리 옆의 틈을 재료로 보고 눌러 「공허의 틈」 창이 떴다
    /// (그날 틈이 보인 화면 11장에서 보랏빛 12 ~ 28칸 · 이어진 6 ~ 14칸 — 진짜 오아시스의 별보다 뚜렷하다). 그래서 틈에 걸린 빛은 재료로 안 본다.
    /// 재는 법: 빛의 가운데에서 100점 안에 짙은 남보라(틈의 속)가 8% 넘게 차 있다 — 진짜 재료의 둘레에는 그 색이 없다.
    /// 그 11장을 8점 간격으로 촘촘히 훑어 나온 틈의 보랏빛 75곳은 12 ~ 37% · 오아시스의 별은 0% ·
    /// 틈이 없던 12-20 화면 706장(숲 · 바위 · 안개)은 어디를 재도 3% 를 못 넘는다 (가장 큰 것이 안개의 나라의 보라색 산호).
    /// **틈의 바로 옆 칸에 난 진짜 재료도 틈으로 볼 수 있다** (틈의 몸이 100점 안에 들어온다) — 틈을 누르는 것보다 재료 하나를 지나치는 쪽을 골랐다.
    /// </summary>
    public static bool NearRift(Picture frame, int x, int y) => RiftNear(frame, x, y) >= RiftShare;

    /// <summary>
    /// 틈은 세로로 길어서, 고리가 뾰족한 끝에 걸리면 둘레 100점 안에는 끝만 조금 들어온다 → 원을 이만큼 위 · 아래로 옮긴 것도 잰다.
    /// 12-21 시험판 8 로 실제로 돈 판의 화면: 틈의 위쪽 끝 옆 (600, 1138) 에 걸린 고리가 제자리 원으로는 7% (문턱 8% 바로 밑) 였다 —
    /// 그 자리는 다른 고리가 틈으로 읽혀서 안 눌렀지만, 그것 하나만 보였으면 눌렀을 것이다. 아래로 옮긴 원에는 27% 가 찬다.
    /// </summary>
    public const int RiftShift = 90;

    /// <summary>(x, y) 둘레의 원과 그것을 위 · 아래로 옮긴 원, 셋 중 짙은 남보라가 가장 많이 찬 몫.</summary>
    public static double RiftNear(Picture frame, int x, int y) =>
        Math.Max(RiftAround(frame, x, y), Math.Max(RiftAround(frame, x, y - RiftShift), RiftAround(frame, x, y + RiftShift)));

    /// <summary>(x, y) 에서 radius 점 안의 점 중 짙은 남보라의 몫 (두 점마다 하나 · 화면 밖은 빼고).</summary>
    public static double RiftAround(Picture frame, int x, int y, int radius = RiftRadius)
    {
        int deep = 0, all = 0;
        for (int dy = -radius; dy <= radius; dy += 2)
            for (int dx = -radius; dx <= radius; dx += 2)
            {
                int px = x + dx, py = y + dy;
                if (dx * dx + dy * dy > radius * radius || px < 0 || py < 0 || px >= frame.Width || py >= frame.Height) continue;
                all++;
                if (DeepViolet(frame, (py * frame.Width + px) * 3)) deep++;
            }
        return all == 0 ? 0 : (double)deep / all;
    }

    /// <summary>
    /// 틈의 속 색: 파랑이 뚜렷하고 (90 넘게) 빨강 · 초록은 어두운데 빨강이 초록보다 크다 — 실제 화면에서 (54 ~ 81, 26 ~ 51, 102 ~ 158).
    /// 깊은 물 · 소용돌이는 초록이 빨강보다 커서 (36, 63, 113) 여기에 안 든다.
    /// </summary>
    private static bool DeepViolet(Picture frame, int o)
    {
        int r = frame.Rgb[o], g = frame.Rgb[o + 1], b = frame.Rgb[o + 2];
        return b >= 90 && r <= 115 && g <= 80 && b - g >= 55 && b - r >= 30 && r - g >= 10;
    }

    /// <summary>그 점이 얼마나 보라인가: 빨강 · 파랑 중 낮은 쪽에서 초록을 뺀 값 (보라 = 빨강 · 파랑이 같이 높고 초록이 낮다).</summary>
    private static int Violet(Picture frame, int o) => Math.Min(frame.Rgb[o], frame.Rgb[o + 2]) - frame.Rgb[o + 1];
}
