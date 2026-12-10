using Sxs.Core.Vision;

namespace Sxs.Core.People;

/// <summary>수락 화면의 한 칸에서 본 것. Band · Sig 가 없으면 이름을 못 찾은 칸.</summary>
public sealed record SlotName(int Slot, Area? Band, NameSig? Sig);

/// <summary>수락 화면에서 본 것. Me = 내 칸 번호(노란 이름 · 못 찾으면 -1), Others = 나를 뺀 칸들.</summary>
public sealed record MatchNames(int Me, IReadOnlyList<SlotName> Others);

/// <summary>
/// 매칭 성공(수락) 화면에서 같이 잡힌 사람 이름 찾기. PowerShell 판의 lib/names.ps1 (SxsNames).
/// 이름 글자 = 진한 회색(34,34,34) 속에 흰 테두리(225,225,225). 캐릭터 그림(칼 · 무기)의 검은 선도 이름 줄까지 내려오는데,
/// 그쪽은 흰 테두리가 없다 → 「4점 안에 테두리가 있는 진한 회색 점」 만 글자로 본다. 내 이름은 노란 글자라 그 칸은 건너뛴다.
/// </summary>
public static class NameReader
{
    /// <summary>이름 칸 넷 (900 x 1600 세로).</summary>
    public static readonly IReadOnlyList<Area> Slots = [.. Enumerable.Range(0, 4).Select(k => new Area(k * 225 + 4, 1118, 217, 108))];

    /// <summary>노란 점이 이보다 많으면 내 칸.</summary>
    public const int MeYellow = 500;

    /// <summary>이름 그림이 이만큼 맞으면 같은 사람.</summary>
    public const double SameMin = 0.88;

    // 글자 점 가까이에 테두리가 있어야 하는 거리
    private const int Near = 4;

    private static (int Min, int Max) Range(byte[] rgb, int o)
    {
        int r = rgb[o], g = rgb[o + 1], b = rgb[o + 2];
        return (Math.Min(r, Math.Min(g, b)), Math.Max(r, Math.Max(g, b)));
    }

    private static bool IsOutline(byte[] rgb, int o)
    {
        var (min, max) = Range(rgb, o);
        return min >= 212 && max <= 236 && max - min <= 10;
    }

    private static bool IsInk(byte[] rgb, int o)
    {
        var (min, max) = Range(rgb, o);
        return max <= 45 && min >= 22 && max - min <= 8;
    }

    private static Area Clip(Area a, Picture src)
    {
        int x0 = Math.Max(a.X, 0), y0 = Math.Max(a.Y, 0);
        int x1 = Math.Min(a.X + a.W, src.Width), y1 = Math.Min(a.Y + a.H, src.Height);
        return new Area(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    /// <summary>노란 글자 점 수 (내 이름 칸 가리기).</summary>
    public static int CountYellow(Picture src, Area rect)
    {
        var area = Clip(rect, src);
        int count = 0;
        for (int y = area.Y; y < area.Y + area.H; y++)
            for (int x = area.X; x < area.X + area.W; x++)
            {
                int o = (y * src.Width + x) * 3;
                if (src.Rgb[o] > 170 && src.Rgb[o + 1] > 170 && src.Rgb[o + 2] < 120) count++;
            }
        return count;
    }

    /// <summary>글자 점 지도 (rect 기준 좌표 · [x + y * rect.W]).</summary>
    private static bool[] TextMap(Picture src, Area rect)
    {
        var big = Clip(new Area(rect.X - Near, rect.Y - Near, rect.W + 2 * Near, rect.H + 2 * Near), src);
        int w = big.W, h = big.H;
        var map = new bool[Math.Max(0, rect.W) * Math.Max(0, rect.H)];
        if (w <= 0 || h <= 0) return map;
        // 테두리 점 누적합 (네모 안 개수를 바로 센다)
        var sums = new int[(w + 1) * (h + 1)];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int outline = IsOutline(src.Rgb, ((big.Y + y) * src.Width + big.X + x) * 3) ? 1 : 0;
                sums[(y + 1) * (w + 1) + x + 1] = sums[(y + 1) * (w + 1) + x] + sums[y * (w + 1) + x + 1] - sums[y * (w + 1) + x] + outline;
            }
        int ox = rect.X - big.X, oy = rect.Y - big.Y;
        for (int y = 0; y < rect.H; y++)
            for (int x = 0; x < rect.W; x++)
            {
                int bx = x + ox, by = y + oy;
                if (bx < 0 || by < 0 || bx >= w || by >= h) continue;
                int x0 = Math.Max(0, bx - Near), x1 = Math.Min(w, bx + Near + 1), y0 = Math.Max(0, by - Near), y1 = Math.Min(h, by + Near + 1);
                bool near = sums[y1 * (w + 1) + x1] - sums[y1 * (w + 1) + x0] - sums[y0 * (w + 1) + x1] + sums[y0 * (w + 1) + x0] > 0;
                if (near && IsInk(src.Rgb, ((big.Y + by) * src.Width + big.X + bx) * 3)) map[y * rect.W + x] = true;
            }
        return map;
    }

    /// <summary>글자 점이 있는 줄들을 틈 gapMax 줄까지 이어 묶는다: (첫 줄, 끝 줄, 점 수).</summary>
    private static void AddGroups(int[] rows, int lo, int hi, int gapMax, List<(int A, int B, int Sum)> groups)
    {
        int a = -1, b = -1, sum = 0, gap = 0;
        for (int y = lo; y <= hi + 1; y++)
        {
            bool on = y <= hi && rows[y] > 0;
            if (on)
            {
                if (a < 0)
                {
                    a = y;
                    sum = 0;
                }
                b = y;
                sum += rows[y];
                gap = 0;
                continue;
            }
            if (a < 0) continue;
            gap++;
            if (gap > gapMax || y > hi)
            {
                groups.Add((a, b, sum));
                a = -1;
                gap = 0;
            }
        }
    }

    /// <summary>
    /// 이름 줄: 글자 점이 있는 줄을 틈 5줄까지 이어 묶고(「흙」 처럼 위아래가 떨어진 글자), 높이 8 ~ 40 중 점이 가장 많은 것.
    /// 40 넘게 붙으면(칼 끝이 이름 바로 위에 닿은 경우) 틈 2줄로 다시 나눠 본다. 없으면 null.
    /// </summary>
    public static Area? FindBand(Picture src, Area rect)
    {
        if (rect.W <= 0 || rect.H <= 0) return null;
        var map = TextMap(src, rect);
        var rows = new int[rect.H];
        for (int y = 0; y < rect.H; y++)
            for (int x = 0; x < rect.W; x++)
                if (map[y * rect.W + x]) rows[y]++;
        var wide = new List<(int A, int B, int Sum)>();
        AddGroups(rows, 0, rect.H - 1, 5, wide);
        var candidates = new List<(int A, int B, int Sum)>();
        foreach (var g in wide)
        {
            if (g.B - g.A + 1 > 40) AddGroups(rows, g.A, g.B, 2, candidates);
            else candidates.Add(g);
        }
        (int A, int B, int Sum)? best = null;
        foreach (var g in candidates)
        {
            int height = g.B - g.A + 1;
            if (height < 8 || height > 40 || g.Sum < 15) continue;
            if (best is null || g.Sum > best.Value.Sum) best = g;
        }
        if (best is not { } found) return null;
        int xa = rect.W, xb = -1;
        for (int y = found.A; y <= found.B; y++)
            for (int x = 0; x < rect.W; x++)
                if (map[y * rect.W + x])
                {
                    if (x < xa) xa = x;
                    if (x > xb) xb = x;
                }
        return new Area(rect.X + xa, rect.Y + found.A, xb - xa + 1, found.B - found.A + 1);
    }

    /// <summary>이름 그림: 이름 줄에서 글자 점만, 딱 맞게 자르고 2점 여백. 글자 점이 없으면 null.</summary>
    public static NameSig? Sig(Picture src, Area band)
    {
        if (band.W <= 0 || band.H <= 0) return null;
        var map = TextMap(src, band);
        int xa = band.W, xb = -1, ya = band.H, yb = -1;
        for (int y = 0; y < band.H; y++)
            for (int x = 0; x < band.W; x++)
                if (map[y * band.W + x])
                {
                    if (x < xa) xa = x;
                    if (x > xb) xb = x;
                    if (y < ya) ya = y;
                    if (y > yb) yb = y;
                }
        if (xb < 0) return null;
        int w = xb - xa + 5, h = yb - ya + 5;
        var ink = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int sx = x - 2 + xa, sy = y - 2 + ya;
                ink[y * w + x] = sx >= xa && sx <= xb && sy >= ya && sy <= yb && map[sy * band.W + sx];
            }
        return new NameSig(w, h, ink);
    }

    private static NameSig Dilate(NameSig sig)
    {
        var grown = new bool[sig.Ink.Length];
        for (int y = 0; y < sig.Height; y++)
            for (int x = 0; x < sig.Width; x++)
            {
                if (!sig.Ink[y * sig.Width + x]) continue;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx >= 0 && yy >= 0 && xx < sig.Width && yy < sig.Height) grown[yy * sig.Width + xx] = true;
                    }
            }
        return new NameSig(sig.Width, sig.Height, grown);
    }

    /// <summary>
    /// 두 이름 그림이 같은 사람인가 (0 ~ 1). 1점 어긋남은 봐준다:
    /// 한쪽 글자 점 중 다른 쪽(1점 두껍게)에 들어가는 몫을 양쪽으로 재서 작은 값, 2점까지 밀어 보며 가장 큰 값.
    /// 크기가 3점 넘게 다르면 0.
    /// </summary>
    public static double Same(NameSig? a, NameSig? b)
    {
        if (a is null || b is null) return 0;
        if (Math.Abs(a.Width - b.Width) > 3 || Math.Abs(a.Height - b.Height) > 3) return 0;
        int countA = a.Ink.Count(v => v), countB = b.Ink.Count(v => v);
        if (countA == 0 || countB == 0) return 0;
        var grownA = Dilate(a);
        var grownB = Dilate(b);
        double best = 0;
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int inA = 0, inB = 0;
                for (int y = 0; y < a.Height; y++)
                    for (int x = 0; x < a.Width; x++)
                        if (a.Ink[y * a.Width + x] && grownB.At(x - dx, y - dy)) inA++;
                for (int y = 0; y < b.Height; y++)
                    for (int x = 0; x < b.Width; x++)
                        if (b.Ink[y * b.Width + x] && grownA.At(x + dx, y + dy)) inB++;
                double score = Math.Min((double)inA / countA, (double)inB / countB);
                if (score > best) best = score;
            }
        return best;
    }

    /// <summary>
    /// 수락 화면 읽기 (글자는 안 읽는다 — 자리와 그림만). 창이 막 뜬 순간엔 이름이 아직 안 그려져 있어서
    /// Me 가 -1 이면 부르는 쪽이 조금 뒤 다시 찍어 읽는다.
    /// </summary>
    public static MatchNames Read(Picture frame)
    {
        int me = -1;
        var others = new List<SlotName>();
        for (int k = 0; k < Slots.Count; k++)
        {
            if (CountYellow(frame, Slots[k]) > MeYellow)
            {
                me = k;
                continue;
            }
            var band = FindBand(frame, Slots[k]);
            others.Add(new SlotName(k, band, band is { } found ? Sig(frame, found) : null));
        }
        return new MatchNames(me, others);
    }

    /// <summary>
    /// 글자 읽기에 넘길 작은 회색 그림 (이름 줄 둘레 6점까지). 키우기 · 여백은 글자 읽는 쪽이 한다.
    /// mode 0 = 진할수록 검게(34 → 0, 90 넘으면 흰색, 색 있는 점은 흰색) · mode 2 = 글자 점만 검게.
    /// </summary>
    public static (int Width, int Height, byte[] Gray) ReadableGray(Picture src, Area band, int mode)
    {
        const int pad = 6;
        var r = Clip(new Area(band.X - pad, band.Y - pad, band.W + pad * 2, band.H + pad * 2), src);
        var map = mode == 2 ? TextMap(src, r) : [];
        var gray = new byte[r.W * r.H];
        for (int y = 0; y < r.H; y++)
            for (int x = 0; x < r.W; x++)
            {
                int value;
                if (mode == 2)
                {
                    value = map[y * r.W + x] ? 0 : 255;
                }
                else
                {
                    var (min, max) = Range(src.Rgb, ((r.Y + y) * src.Width + r.X + x) * 3);
                    value = max - min > 20 ? 255 : max <= 50 ? 0 : max < 90 ? (max - 50) * 255 / 40 : 255;
                }
                gray[y * r.W + x] = (byte)value;
            }
        return (r.W, r.H, gray);
    }
}
