using Sxs.Core.Maps;
using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>재료 둘레에 도는 빛의 색.</summary>
public enum NodeLight { None, White, Blue }

/// <summary>재료 둘레의 빛을 찾은 것: 고리 가운데 (X, Y) · 반지름 · 빛이 보인 각도 칸 수(72칸 중) · 흰 빛 · 파란 빛 · 가장 길게 이어진 칸 수.</summary>
public readonly record struct NodeHit(int X, int Y, int Radius, int Hits, int White, int Blue, int Longest)
{
    /// <summary>
    /// 재료로 치는 기준: 빛이 스무 칸 넘게 보이고, 그중 열 칸(50도) 넘게 이어져 있다.
    /// 파란 빛은 다른 것에 거의 안 걸리므로(실제 화면의 빈 칸 · 나무 · 바위에서 많아야 2칸) 열두 칸 · 이어진 여섯 칸이면 된다 —
    /// 빛이 돌다가 재료 그림에 반쯤 가린 순간에도 놓치지 않게.
    /// 빛이 한 바퀴를 거의 다 돌면 재료가 아니다 — 방금 누른 자리에 잠깐 뜨는 노란 동그라미가 그렇다 (72칸 중 71칸). 재료의 빛은 많아야 33칸이었다.
    /// </summary>
    public bool IsNode => Light != NodeLight.None;

    /// <summary>빛의 색 (파란 빛이 기준을 넘으면 파랑 · 아니면 흰 빛 기준 · 둘 다 아니면 없음).</summary>
    public NodeLight Light => Hits > NodeFinder.MaxHits ? NodeLight.None
        : Blue >= NodeFinder.MinBlue && Longest >= NodeFinder.MinBlueLongest ? NodeLight.Blue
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

    /// <summary>칸 가운데를 잘못 짚은 만큼(±16점) 옮겨 가며 본다.</summary>
    public const int Reach = 16;

    private const int Angles = 72, MinRadius = 31, MaxRadius = 41, Side = 6;

    /// <summary>고리가 그림 밖으로 안 나가려면 가운데가 가장자리에서 이만큼은 떨어져 있어야 한다.</summary>
    public const int Margin = Reach + MaxRadius + Side + 2;

    /// <summary>그 등급 재료에 도는 빛의 색 — 실제 화면에서 본 것만 (감자 = 흰 빛 · 두두베리 = 파란 빛). 본 적 없는 등급은 None 이고, 찾지 않는다.</summary>
    public static NodeLight LightOf(GatherKind kind) => kind switch
    {
        GatherKind.Rare => NodeLight.White,
        GatherKind.Epic => NodeLight.Blue,
        _ => NodeLight.None,
    };

    /// <summary>
    /// 빛만 보고 믿고 누를 수 있는 등급인가. **파란 빛뿐이다**: 실제 화면 45장을 통째로 훑어도 재료 말고는 파란 칸이 2칸을 못 넘었다.
    /// 흰 빛은 석상 · 캐릭터 · 고른 칸의 테두리 · 알림 글에도 재료만큼 걸리고 (20 ~ 29칸 · 이어진 10 ~ 16칸 — 진짜 감자가 22 ~ 27칸 · 12 ~ 13칸),
    /// 12-19 실제 게임에서는 두두베리 자리 옆의 벼를 재료로 보고 캤다. 그래서 창은 믿을 수 있는 등급만 돈다.
    /// </summary>
    public static bool Trusted(GatherKind kind) => LightOf(kind) == NodeLight.Blue;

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
                    int x0 = cx + ox, y0 = cy + oy, white = 0, blue = 0;
                    for (int k = 0; k < Angles; k++)
                    {
                        var (cos, sin) = Turn[k];
                        int p = At(frame, x0 + radius * cos, y0 + radius * sin);
                        int outer = At(frame, x0 + (radius + Side) * cos, y0 + (radius + Side) * sin);
                        int inner = At(frame, x0 + (radius - Side) * cos, y0 + (radius - Side) * sin);
                        int r = Math.Min(frame.Rgb[p] - frame.Rgb[outer], frame.Rgb[p] - frame.Rgb[inner]);
                        int g = Math.Min(frame.Rgb[p + 1] - frame.Rgb[outer + 1], frame.Rgb[p + 1] - frame.Rgb[inner + 1]);
                        int b = Math.Min(frame.Rgb[p + 2] - frame.Rgb[outer + 2], frame.Rgb[p + 2] - frame.Rgb[inner + 2]);
                        int redUp = Math.Max(0, Math.Max(frame.Rgb[p] - frame.Rgb[outer], frame.Rgb[p] - frame.Rgb[inner]));
                        marks[k] = false;
                        if (Math.Min(r, Math.Min(g, b)) >= 8)
                        {
                            white++;
                            marks[k] = true;
                        }
                        else if (b - redUp >= 30)
                        {
                            blue++;
                            marks[k] = true;
                        }
                    }
                    if (white + blue <= best.Hits) continue;
                    int longest = 0, run = 0;
                    for (int k = 0; k < Angles * 2 && run < Angles; k++)
                    {
                        run = marks[k % Angles] ? run + 1 : 0;
                        longest = Math.Max(longest, run);
                    }
                    best = new NodeHit(x0, y0, radius, white + blue, white, blue, longest);
                }
        return best;
    }

    private static int At(Picture frame, double x, double y) => ((int)y * frame.Width + (int)x) * 3;
}
