using Sxs.Core.Maps;
using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>
/// 한 판 동안 큰 지도에서 밝게 본 칸의 기억 (자료의 칸) — 지도 위에 뜬 어두운 창을 알아채는 데 쓴다 (<see cref="BigMap.Shade"/>).
/// </summary>
public sealed class LitCells(int width, int height)
{
    private readonly bool[] _lit = new bool[width * height];

    /// <summary>
    /// 밝게 봤던 칸 중 지금 어두운 칸의 수 — 둘레 여덟 칸까지 다 밝았던 칸만 센다 (자리를 한 칸 어긋나게 읽어도 구역의 가장자리가 안 걸리게).
    /// 그 수가 max 에 못 미치면 (덮인 것이 아니면) 지금 밝은 칸을 기억에 더한다.
    /// </summary>
    public int Covered(IReadOnlyList<(int X, int Y, bool Dark)> shade, int max)
    {
        int covered = 0;
        foreach (var (x, y, dark) in shade)
        {
            if (!dark || x < 1 || y < 1 || x >= width - 1 || y >= height - 1) continue;
            bool inside = true;
            for (int dy = -1; dy <= 1 && inside; dy++)
                for (int dx = -1; dx <= 1 && inside; dx++) inside = _lit[(y + dy) * width + x + dx];
            if (inside) covered++;
        }
        if (covered >= max) return covered;
        foreach (var (x, y, dark) in shade)
            if (!dark && x >= 0 && y >= 0 && x < width && y < height) _lit[y * width + x] = true;
        return covered;
    }
}

/// <summary>
/// 게임의 큰 지도(월드 화면에서 미니맵을 눌러 여는 것)에서 찾은 「화면의 점 ↔ 지도 자료의 칸」.
/// 칸은 <see cref="GatherKingdom.Ground"/> 처럼 위에서 아래로 센다.
/// </summary>
/// <param name="Tile">한 칸의 폭 (화면 점).</param>
/// <param name="PhaseX">칸 경계가 놓인 자리 (0 ≤ PhaseX &lt; Tile).</param>
/// <param name="OffsetX">화면 맨 왼쪽 칸(PhaseX 에서 시작하는 칸)의 열 번호.</param>
/// <param name="Score">바닥 무늬가 자료와 맞는 정도 (0 ~ 1 · 화면 색이 자료의 바닥으로 얼마나 정해지나).</param>
/// <param name="RunnerUp">두 칸 넘게 떨어진 다른 자리 중 가장 높은 점수 — Score 와 벌어져 있어야 믿는다.</param>
/// <param name="Cells">맞춰 본 칸 수.</param>
public sealed record BigMapFix(int Tile, int PhaseX, int PhaseY, int OffsetX, int OffsetY, double Score, double RunnerUp, int Cells)
{
    /// <summary>화면의 점이 놓인 칸.</summary>
    public (int X, int Y) CellAt(int px, int py) => (Floor(px - PhaseX) + OffsetX, Floor(py - PhaseY) + OffsetY);

    /// <summary>칸의 가운데가 놓인 화면의 점 (화면 밖일 수 있다).</summary>
    public (int X, int Y) PixelOf(int cellX, int cellY) => (PhaseX + (cellX - OffsetX) * Tile + Tile / 2, PhaseY + (cellY - OffsetY) * Tile + Tile / 2);

    /// <summary>
    /// 화면의 점이 가리키는 게임 좌표 (칸 안의 자리까지 — (25.5, 125.5) 는 칸 (25, 125) 의 한가운데). 자료에 원점이 없으면 null.
    /// </summary>
    public (double X, double Y)? GameAt(GatherKingdom kingdom, double px, double py) => kingdom.Origin is { } o
        ? (OffsetX + (px - PhaseX) / Tile + o.X, kingdom.Height - (OffsetY + (py - PhaseY) / Tile) + o.Y)
        : null;

    private int Floor(int v) => (int)Math.Floor(v / (double)Tile);
}

/// <summary>
/// 월드 화면이 비추는 곳: 화면 한가운데 (450, 800) 가 게임 좌표 (CenterX, CenterY) — 큰 지도의 흰 네모 가운데와 같다. 한 칸은 128점.
/// </summary>
public sealed record WorldView(double CenterX, double CenterY)
{
    public const int Tile = 128, MidX = 450, MidY = 800;

    /// <summary>게임 칸의 한가운데가 놓인 화면의 점 (세로는 게임이 아래에서 위로 센다).</summary>
    public (int X, int Y) PixelOf(int gameX, int gameY) =>
        ((int)Math.Round(MidX + Tile * (gameX + 0.5 - CenterX)), (int)Math.Round(MidY - Tile * (gameY + 0.5 - CenterY)));
}

/// <summary>
/// 큰 지도 읽기 — 누르지 않고 보기만 한다.
/// 큰 지도는 바닥을 칸마다 한 색으로 칠한다 (숲의 나라: 풀 = 밝은 초록 · 나무 · 언덕 = 짙은 초록 · 지도 밖 = 검정).
/// 색 이름을 정해 두지 않고 「자료의 바닥이 같으면 화면 색도 같다」 만 본다 — 나라마다 색이 달라도 되게.
/// </summary>
public static class BigMap
{
    /// <summary>바닥을 보는 높이 (위 · 아래의 어두운 띠와 단추를 뺀 곳).</summary>
    public const int BandTop = 340, BandBottom = 1280;

    /// <summary>
    /// 이 점수 밑이거나 둘째와 이만큼 안 벌어지면 「못 찾음」.
    /// 실제 큰 지도 65장(손 녹화 63 · 멈췄던 화면 2)은 점수 0.79 ~ 1.00 · 둘째 0.22 이하 · 벌어짐 0.74 이상이다.
    /// </summary>
    public const double MinScore = 0.5, MinLead = 0.3;

    /// <summary>점수와 둘째로 「찾았다」 고 할 수 있나.</summary>
    public static bool Sure(double score, double runnerUp) => score >= MinScore && score - runnerUp >= MinLead;

    private const int MinTile = 8, MaxTile = 48, MaxColors = 8, MinCells = 300;

    /// <summary>
    /// 색이 바뀌는 점 중 칸 경계에 놓인 몫이 이만큼은 돼야 지도의 칸으로 본다 · 가장 높은 몫에서 이만큼 안에 든 폭 중 가장 큰 것이 칸의 폭.
    /// (실제 화면: 참 폭 0.79 ~ 1.00 · 그 배수 0.42 ~ 0.56.)
    /// </summary>
    private const double MinGridShare = 0.65, GridSlack = 0.1;

    /// <summary>
    /// 지금 화면이 그 나라의 어디인지. 큰 지도가 아니거나 하나로 정하지 못하면 null.
    /// near = 조금 전에 찾은 자리: 그 둘레(±<see cref="NearCells"/>칸)부터 보고, 거기서 못 찾으면 나라 전체를 본다 (끌거나 누른 직후처럼 멀리 안 갔을 때 빠르게).
    /// </summary>
    public static BigMapFix? Locate(Picture frame, GatherKingdom kingdom, BigMapFix? near = null)
    {
        if (near is not null && Search(frame, kingdom, near) is { } close) return close;
        return Search(frame, kingdom, null);
    }

    /// <summary>near 둘레만 볼 때의 폭 (한 번 끌기 760점 = 38칸).</summary>
    public const int NearCells = 45;

    /// <summary>못 찾았을 때 어디서 걸렸는지 (기록에 남기는 한 줄 — 색 수 · 칸 폭 · 칸 수 · 점수).</summary>
    public static string Explain(Picture frame, GatherKingdom kingdom)
    {
        var notes = new List<string>();
        var fix = Search(frame, kingdom, null, notes);
        return fix is null ? string.Join(" · ", notes) : $"찾음 칸폭 {fix.Tile} 점수 {fix.Score:0.00}/{fix.RunnerUp:0.00}";
    }

    private static BigMapFix? Search(Picture frame, GatherKingdom kingdom, BigMapFix? near, List<string>? notes = null)
    {
        if (frame.Width != 900 || frame.Height != 1600) { notes?.Add($"화면 크기 {frame.Width}x{frame.Height}"); return null; }
        var palette = Palette(frame);
        notes?.Add($"바닥 색 {palette.Count}가지");
        if (palette.Count < 2) return null;
        if (Grid(frame, palette, notes) is not var (tile, phaseX, phaseY)) return null;
        notes?.Add($"칸폭 {tile}");

        var cells = Cells(frame, palette, tile, phaseX, phaseY);
        notes?.Add($"읽은 칸 {cells.Count}");
        if (cells.Count < MinCells) return null;

        // 자료의 바닥을 번호로 (지도 밖 = 0)
        var kinds = new Dictionary<char, int> { [' '] = 0 };
        var ground = new byte[kingdom.Width * kingdom.Height];
        for (int n = 0; n < ground.Length; n++)
        {
            if (!kinds.TryGetValue(kingdom.Ground[n], out int kind)) kinds[kingdom.Ground[n]] = kind = kinds.Count;
            ground[n] = (byte)kind;
        }

        int cols = cells.Max(c => c.I) + 1, rows = cells.Max(c => c.J) + 1;
        int minX = -cols + 1, maxX = kingdom.Width - 1, minY = -rows + 1, maxY = kingdom.Height - 1;
        if (near is not null && near.Tile == tile)
        {
            (minX, maxX) = (Math.Max(minX, near.OffsetX - NearCells), Math.Min(maxX, near.OffsetX + NearCells));
            (minY, maxY) = (Math.Max(minY, near.OffsetY - NearCells), Math.Min(maxY, near.OffsetY + NearCells));
            if (minX > maxX || minY > maxY) return null;
        }
        var scores = new double[(maxX - minX + 1) * (maxY - minY + 1)];

        // 이웃한 두 칸(오른쪽 · 아래)의 화면 색이 다른가 — 그것이 「자료의 두 바닥이 무엇인가」 로 정해지는 만큼이 점수다.
        // 칸 하나의 색을 바닥에 대 보던 옛 점수는 게임이 구역을 통째로 다른 색으로 칠하면 깨졌다
        // (숲의 나라 「거미 여왕 숲」: 풀 = 갈색 · 나무 = 회색 → 12-20 실제 화면 둘이 0.57 로 떨어져 멈췄다).
        // 이웃끼리의 다름은 구역 안에서도 그대로다 (갈색 | 회색) — 어긋나는 것은 구역의 테두리뿐이다.
        // 화면에서 같은 색인 바닥들(나무 · 언덕)은 「늘 같다」 로 정해지므로 그것도 깎이지 않는다.
        var colorAt = new Dictionary<(int, int), int>(cells.Count);
        foreach (var (i, j, c) in cells) colorAt[(i, j)] = c;
        // 어두운 칸이 낀 쌍은 세지 않는다. 어두운 칸은 「지도 밖」 만이 아니다 — 게임은 **아직 안 가 본 구역**(탐색도 0%)도 통째로 어둡게 덮는다.
        // 그 구역은 자료에는 풀밭 · 언덕이 섞여 있는데 화면은 한 색이라, 넓게 들어오면 「바닥이 다른데 색은 같다」 가 쌓여 점수가 무너졌다
        // (12-21 실제 화면: 바위의 나라 동쪽 끝 「덩굴 황야」 — 자리는 맞게 짚고도 0.44 로 합격선 0.5 를 못 넘어 멈췄다. 빼면 0.90 · 둘째 0.14).
        // 전에 읽히던 실제 큰 지도 73장(숲 67 · 바위 2 · 안개 4)은 자리가 그대로고, 둘째 후보는 더 낮아진다 (숲 63장: 0.22 → 0.07).
        // 지도 밖이라는 것은 여전히 쓰인다: 밝은 칸이 자료의 「지도 밖」 에 놓이는 자리는 점수가 깎인다.
        // 밝은 칸끼리의 쌍이 모자라면 (작은 섬만 보이는 화면 — 안개의 나라 가장자리) 전처럼 어두운 칸까지 다 센다: 그때는 땅의 가장자리 꼴이 실마리다.
        // **어두운 것이 지도 위에 뜬 다른 창일 수도 있다** — 그것은 점수가 아니라 「밝던 칸이 어두워졌나」 로 본다 (<see cref="Shade"/> · 채집이 판마다 기억한다).
        int dark = Index(palette, Void);
        var pairs = Pairs(cells, colorAt, dark);
        if (pairs.Count < MinCells)
        {
            notes?.Add($"밝은 쌍 {pairs.Count} — 어두운 칸까지 셈");
            pairs = Pairs(cells, colorAt, -1);
        }
        notes?.Add($"이웃 쌍 {pairs.Count}");
        if (pairs.Count < MinCells) return null;
        int differs = pairs.Sum(p => p.Differ);
        double differEntropy = Entropy([differs, pairs.Count - differs], pairs.Count);
        if (differEntropy < 0.1) return null;      // 거의 한 색뿐인 화면 (무늬가 없다)
        var table = new int[kinds.Count * kinds.Count * 2];

        // 자리마다 수천 쌍을 보므로 가볍게: 자료 둘레를 「지도 밖」 으로 넉넉히 두른 판을 만들어 경계 검사를 없애고,
        // 쌍은 그 판에서의 두 칸 거리(왼쪽 위 칸 기준)와 「다른가」 만 들고 다닌다.
        int pad = Math.Max(cols, rows) + 1, wide = kingdom.Width + pad * 2;
        var padded = new byte[wide * (kingdom.Height + pad * 2)];
        for (int y = 0; y < kingdom.Height; y++) Array.Copy(ground, y * kingdom.Width, padded, (y + pad) * wide + pad, kingdom.Width);
        var first = new int[pairs.Count];
        var second = new int[pairs.Count];
        var differ2 = new int[pairs.Count];
        for (int n = 0; n < pairs.Count; n++) (first[n], second[n], differ2[n]) = (pairs[n].J * wide + pairs[n].I, pairs[n].J2 * wide + pairs[n].I2, pairs[n].Differ);
        int kindCount = kinds.Count;

        for (int oy = minY; oy <= maxY; oy++)
            for (int ox = minX; ox <= maxX; ox++)
            {
                Array.Clear(table);
                int origin = (oy + pad) * wide + ox + pad;
                for (int n = 0; n < first.Length; n++)
                {
                    int a = padded[origin + first[n]], b = padded[origin + second[n]];
                    table[(a < b ? a * kindCount + b : b * kindCount + a) * 2 + differ2[n]]++;
                }
                // 두 바닥을 알 때 남는 「색이 다른가」 의 뒤섞임 — 0 이면 바닥이 다 정한다
                double left = 0;
                for (int pair = 0; pair < kinds.Count * kinds.Count; pair++)
                {
                    int same = table[pair * 2], differ = table[pair * 2 + 1], total = same + differ;
                    if (same > 0 && differ > 0) left -= (same * Math.Log(same / (double)total) + differ * Math.Log(differ / (double)total)) / pairs.Count;
                }
                scores[(oy - minY) * (maxX - minX + 1) + ox - minX] = 1 - left / differEntropy;
            }

        int width = maxX - minX + 1, best = 0;
        for (int n = 1; n < scores.Length; n++) if (scores[n] > scores[best]) best = n;
        int bestX = best % width + minX, bestY = best / width + minY;
        double runnerUp = 0;
        for (int n = 0; n < scores.Length; n++)
        {
            int x = n % width + minX, y = n / width + minY;
            if (Math.Abs(x - bestX) <= 2 && Math.Abs(y - bestY) <= 2) continue;
            runnerUp = Math.Max(runnerUp, scores[n]);
        }
        notes?.Add($"점수 {scores[best]:0.00} · 둘째 {runnerUp:0.00} · 경계 ({phaseX},{phaseY}) · 왼쪽위 칸 ({bestX},{bestY})");
        if (!Sure(scores[best], runnerUp)) return null;
        return new BigMapFix(tile, phaseX, phaseY, bestX, bestY, scores[best], runnerUp, cells.Count);
    }

    /// <summary>
    /// 큰 지도를 누른 뒤 지도가 그대로인가 — 누르기 전 장면(before · 그때 읽은 자리 fix)과 칸 가운데의 색이 거의 다 같다.
    /// 지도를 누르면 흰 네모만 그 자리로 옮겨지고 지도는 안 움직인다. 그런데 나라 끝에서는 화면 대부분이 지도 밖이라,
    /// 네모가 몇 칸을 덮기만 해도 지도를 다시 못 읽는다 (12-22 실제 게임: 바위의 나라 북동쪽 끝 — 누르기 전에는 읽혔고 누른 뒤에는 「거의 한 색뿐인 화면」).
    /// 그때는 누르기 전에 읽은 자리를 그대로 쓴다. 지도 위에 다른 창이 뜨거나 지도가 움직였으면 칸의 색이 바뀌어서 여기에 안 걸린다.
    /// 지도 밖(어두운 칸)은 견주지 않는다 — 누르기 전에 밝았던 칸만 센다.
    /// 흰 네모(옮기기 전 · 뒤)의 안과 둘레 <see cref="BoxMargin"/> 점도 견주지 않는다: 실제 네모는 줄 바깥 5점쯤이 어둡게 번지고,
    /// 안은 가장자리에서 30점 안쪽까지 점점 어두워진다 (12-22 실제 화면 — 가장자리 바로 안은 바닥보다 25 어둡다). 네모가 옮겨지면 그 칸들은 지도가 그대로여도 색이 바뀐다.
    /// </summary>
    public static bool Unmoved(Picture before, Picture after, BigMapFix fix)
    {
        if (before.Width != after.Width || before.Height != after.Height) return false;
        Box? was = ViewBox(before), now = ViewBox(after);
        int seen = 0, same = 0, half = fix.Tile / 2;
        for (int y = (fix.PhaseY + half) % fix.Tile; y < before.Height; y += fix.Tile)
        {
            if (y < BandTop || y > BandBottom) continue;
            for (int x = (fix.PhaseX + half) % fix.Tile; x < before.Width; x += fix.Tile)
            {
                // 네모를 못 찾은 화면이면 그 둘레를 못 빼서 색이 바뀐 칸으로 센다 — 그대로라고 잘못 보기보다 멈추는 쪽이다
                if (Under(was, x, y) || Under(now, x, y)) continue;
                int color = Color(before, x, y);
                if (color == Void) continue;
                seen++;
                if (Same(color, Color(after, x, y))) same++;
            }
        }
        return seen >= MinUnmoved && same >= seen * UnmovedShare;
    }

    /// <summary>흰 네모의 안이나 둘레 <see cref="BoxMargin"/> 점 안인가.</summary>
    private static bool Under(Box? box, int x, int y) =>
        box is { } b && x >= b.X0 - BoxMargin && x <= b.X1 + BoxMargin && y >= b.Y0 - BoxMargin && y <= b.Y1 + BoxMargin;

    /// <summary><see cref="Unmoved"/> 가 흰 네모 둘레에서 빼는 폭 (실제 화면에서 줄 바깥으로 번지는 것은 5점쯤).</summary>
    public const int BoxMargin = 12;

    /// <summary>
    /// <see cref="Unmoved"/> 의 문턱: 견준 밝은 칸이 이만큼은 있고, 그중 이만큼이 같은 색이다 (지명 글자 · 깜빡이는 표시에 몇 칸은 바뀐다).
    /// </summary>
    public const int MinUnmoved = 40;
    public const double UnmovedShare = 0.9;

    /// <summary>
    /// 큰 지도 위의 흰 네모 (월드 화면에 보일 범위). 없으면 null.
    /// 흰 가로줄 둘이 같은 폭으로 위아래에 놓이고, 세로가 가로의 1.5 ~ 2.1 배 (화면 비율)인 것.
    /// </summary>
    public static Box? ViewBox(Picture frame)
    {
        var runs = new List<(int X0, int X1, int Y)>();
        for (int y = 60; y < frame.Height - 60; y++)
        {
            int start = -1;
            for (int x = 0; x <= frame.Width; x++)
            {
                bool white = x < frame.Width && White(frame, x, y);
                if (white && start < 0) start = x;
                if (!white && start >= 0)
                {
                    if (x - start >= 60) runs.Add((start, x - 1, y));
                    start = -1;
                }
            }
        }
        foreach (var top in runs)
        {
            // 줄은 두 점 두께 → 맨 위 줄과, 짝이 맞는 것 중 맨 아래 줄
            int bottomY = -1, w = top.X1 - top.X0 + 1;
            foreach (var bottom in runs)
            {
                int h = bottom.Y - top.Y + 1;
                if (Math.Abs(top.X0 - bottom.X0) <= 3 && Math.Abs(top.X1 - bottom.X1) <= 3 && h >= w * 1.5 && h <= w * 2.1) bottomY = Math.Max(bottomY, bottom.Y);
            }
            if (bottomY >= 0) return new Box(top.X0, top.Y, top.X1, bottomY);
        }
        return null;
    }

    /// <summary>차원문 표시를 피할 때 보는 둘레 (점). 12-20 실제 게임: 표시 가운데에서 27점 떨어진 곳을 눌렀는데 표시가 눌렸다.</summary>
    public const int PortalReach = 40;

    private const int MinPortalPoints = 40;

    /// <summary>
    /// 큰 지도의 그 점 둘레(±<see cref="PortalReach"/>)에 차원문 표시(짙은 하늘색 소용돌이)가 있나.
    /// 표시가 눌리면 흰 네모는 안 옮겨지고 다른 화면이 뜬다 → 그 옆은 누르지 않는다.
    /// 빨강이 낮고 파랑이 높은 점을 센다 — 실제 화면: 표시 둘레에서 171 ~ 272점 · 그 밖(땅 · 글자 · 흰 네모 · 캐릭터 표시)은 0 ~ 1점.
    /// 지도의 물은 빨강이 높거나(숲의 나라 · 밝은 하늘색) 파랑이 낮아서(바위의 나라) 안 걸린다.
    /// </summary>
    public static bool NearPortal(Picture frame, int x, int y)
    {
        int n = 0;
        for (int yy = Math.Max(0, y - PortalReach); yy <= Math.Min(frame.Height - 1, y + PortalReach); yy++)
            for (int xx = Math.Max(0, x - PortalReach); xx <= Math.Min(frame.Width - 1, x + PortalReach); xx++)
            {
                int o = (yy * frame.Width + xx) * 3;
                if (frame.Rgb[o] <= 90 && frame.Rgb[o + 2] >= 150 && frame.Rgb[o + 2] - frame.Rgb[o] >= 80 && ++n >= MinPortalPoints) return true;
            }
        return false;
    }

    /// <summary>
    /// 큰 지도에 보이는 차원문 표시의 가운데들. 실제 화면(12-20 · 12-23 의 큰 지도 스무 장): 온전한 표시 하나 = 142 ~ 345점 · 폭과 높이 17 ~ 24점.
    /// 글자에 반쯤 가렸거나 물에 붙은 표시는 크기가 달라 빠진다 (다른 표시를 쓰면 된다). 범례 · 아래 단추 줄의 표시는 안 본다.
    /// </summary>
    public static IReadOnlyList<(int X, int Y)> Portals(Picture frame)
    {
        const int join = 6;
        bool On(int x, int y)
        {
            if (x < 0 || y < 40 || x >= frame.Width || y >= 1420 || (x >= 670 && y <= 330)) return false;
            int o = (y * frame.Width + x) * 3;
            return frame.Rgb[o] <= 90 && frame.Rgb[o + 2] >= 150 && frame.Rgb[o + 2] - frame.Rgb[o] >= 80;
        }
        var seen = new HashSet<int>();
        var all = new List<(int X, int Y)>();
        for (int y = 40; y < Math.Min(1420, frame.Height); y++)
            for (int x = 0; x < frame.Width; x++)
            {
                if (!On(x, y) || !seen.Add(y * frame.Width + x)) continue;
                int n = 0, x0 = x, x1 = x, y0 = y, y1 = y;
                var rest = new Queue<(int X, int Y)>();
                rest.Enqueue((x, y));
                while (rest.TryDequeue(out var at))
                {
                    n++;
                    (x0, x1, y0, y1) = (Math.Min(x0, at.X), Math.Max(x1, at.X), Math.Min(y0, at.Y), Math.Max(y1, at.Y));
                    for (int dy = -join; dy <= join; dy++)
                        for (int dx = -join; dx <= join; dx++)
                            if (On(at.X + dx, at.Y + dy) && seen.Add((at.Y + dy) * frame.Width + at.X + dx)) rest.Enqueue((at.X + dx, at.Y + dy));
                }
                if (n is >= 130 and <= 420 && x1 - x0 is >= 12 and <= 30 && y1 - y0 is >= 12 and <= 30) all.Add(((x0 + x1) / 2, (y0 + y1) / 2));
            }
        return all;
    }

    // ---------- 안쪽

    /// <summary>화면의 칸: 가운데와 네 귀가 다 같은 바닥 색인 칸만 (글자 · 아이콘 · 네모가 걸친 칸은 뺀다). I · J = 화면에서 몇째 칸.</summary>
    private static List<(int I, int J, int Color)> Cells(Picture frame, List<int> palette, int tile, int phaseX, int phaseY)
    {
        var cells = new List<(int I, int J, int Color)>();
        int quarter = Math.Max(2, tile / 4);
        for (int j = 0, y; (y = phaseY + j * tile + tile / 2) < BandBottom; j++)
        {
            if (y < BandTop) continue;
            for (int i = 0, x; (x = phaseX + i * tile + tile / 2) < frame.Width; i++)
            {
                if (Covered(x, y)) continue;
                int c = Index(palette, frame, x, y);
                if (c < 0 || Index(palette, frame, x - quarter, y - quarter) != c || Index(palette, frame, x + quarter, y - quarter) != c
                    || Index(palette, frame, x - quarter, y + quarter) != c || Index(palette, frame, x + quarter, y + quarter) != c) continue;
                cells.Add((i, j, c));
            }
        }
        return cells;
    }

    /// <summary>이웃한 두 칸(오른쪽 · 아래)과 그 둘의 화면 색이 다른가. skip 색의 칸이 낀 쌍은 뺀다 (-1 = 다 센다).</summary>
    private static List<(int I, int J, int I2, int J2, int Differ)> Pairs(List<(int I, int J, int Color)> cells, Dictionary<(int, int), int> colorAt, int skip)
    {
        var pairs = new List<(int I, int J, int I2, int J2, int Differ)>(cells.Count * 2);
        foreach (var (i, j, c) in cells)
        {
            if (c == skip) continue;
            if (colorAt.TryGetValue((i + 1, j), out int right) && right != skip) pairs.Add((i, j, i + 1, j, right == c ? 0 : 1));
            if (colorAt.TryGetValue((i, j + 1), out int below) && below != skip) pairs.Add((i, j, i, j + 1, below == c ? 0 : 1));
        }
        return pairs;
    }

    /// <summary>
    /// 찾은 자리에서 읽히는 칸마다 「자료의 어느 칸인가 · 어두운가」 (글자 · 아이콘이 걸친 칸은 빠진다).
    /// 어두운 칸은 지도 밖 · 안 가 본 구역일 수도, **지도 위에 뜬 다른 창**일 수도 있다. 앞의 둘은 자료의 같은 칸에서 늘 어둡고, 창은 밝던 칸을 덮는다
    /// → 채집이 「밝게 본 칸」 을 기억해 두고 견준다 (점수는 어두운 칸을 안 보므로, 어두운 창이 떠도 점수로는 모른다).
    /// </summary>
    public static IReadOnlyList<(int X, int Y, bool Dark)> Shade(Picture frame, BigMapFix fix)
    {
        if (frame.Width != 900 || frame.Height != 1600) return [];
        var palette = Palette(frame);
        int dark = Index(palette, Void);
        return [.. Cells(frame, palette, fix.Tile, fix.PhaseX, fix.PhaseY).Select(c => (c.I + fix.OffsetX, c.J + fix.OffsetY, c.Color == dark))];
    }

    /// <summary>범례 · 확대 막대 · 제목처럼 지도 위에 떠 있는 것들의 자리.</summary>
    private static bool Covered(int x, int y) => (x > 650 && y < 340) || (x > 810 && y > 950) || (x < 270 && y < 200);

    private static bool White(Picture p, int x, int y)
    {
        // 네모의 줄은 살짝 비치는 흰색 (실제 화면에서 229 ~ 239)
        int o = (y * p.Width + x) * 3;
        return p.Rgb[o] >= 220 && p.Rgb[o + 1] >= 220 && p.Rgb[o + 2] >= 220;
    }

    /// <summary>
    /// 세 색이 다 이 밑이면 「지도 밖」 의 어두운 바탕으로 친다 (한 색으로 묶는다).
    /// 안개의 나라는 지도 밖이 비쳐서 뒤의 월드 화면(산호 · 바위)이 어둡게 어른거린다 → 그 얼룩이 칸 경계 아닌 곳에서 색이 바뀌는 점이 돼서
    /// 지도 밖이 화면의 절반을 채우자 칸을 못 잡았다 (12-20 실제 화면: 경계에 놓인 몫 0.47).
    /// 실제 지도의 바닥 색 중 가장 어두운 것은 안개의 나라 깊은 물 (34, 59, 85) 이라 이 문턱에 안 걸린다.
    /// </summary>
    private const int VoidMax = 58, Void = 0x282828;

    private static int Color(Picture p, int x, int y)
    {
        int o = (y * p.Width + x) * 3;
        return p.Rgb[o] <= VoidMax && p.Rgb[o + 1] <= VoidMax && p.Rgb[o + 2] <= VoidMax ? Void : p.Rgb[o] << 16 | p.Rgb[o + 1] << 8 | p.Rgb[o + 2];
    }

    /// <summary>같은 바닥으로 치는 색 차이 (빨강 · 초록 · 파랑 저마다). 게임이 같은 바닥도 한두 단계씩 다르게 칠한다.</summary>
    private const int Near = 10;

    private static bool Same(int a, int b) =>
        Math.Abs((a >> 16) - (b >> 16)) <= Near && Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) <= Near && Math.Abs((a & 255) - (b & 255)) <= Near;

    private static int Index(List<int> palette, int color)
    {
        for (int i = 0; i < palette.Count; i++) if (Same(palette[i], color)) return i;
        return -1;
    }

    private static int Index(List<int> palette, Picture p, int x, int y) =>
        x < 0 || y < 0 || x >= p.Width || y >= p.Height ? -1 : Index(palette, Color(p, x, y));

    /// <summary>띠 안에서 자주 나오는 색 무리 (3% 넘는 것 · 많아야 여덟) — 큰 지도의 바닥 색들.</summary>
    private static List<int> Palette(Picture frame)
    {
        var count = new Dictionary<int, int>();
        int total = 0;
        for (int y = BandTop; y < BandBottom; y += 4)
            for (int x = 0; x < frame.Width; x += 4)
            {
                if (Covered(x, y)) continue;
                int c = Color(frame, x, y);
                count[c] = count.GetValueOrDefault(c) + 1;
                total++;
            }
        // 많은 색부터 대표로 삼고, 대표와 비슷한 색은 거기에 더한다
        var heads = new List<int>();
        var sizes = new List<int>();
        foreach (var (color, n) in count.OrderByDescending(c => c.Value).ThenBy(c => c.Key))
        {
            int at = Index(heads, color);
            if (at >= 0) sizes[at] += n;
            else if (n * 500 >= total)
            {
                heads.Add(color);
                sizes.Add(n);
            }
        }
        return heads.Zip(sizes).Where(c => c.Second * 100 >= total * 3).OrderByDescending(c => c.Second).Take(MaxColors).Select(c => c.First).ToList();
    }

    /// <summary>
    /// 칸의 폭과 경계 자리: 바닥 색이 바뀌는 점은 모두 칸 경계에 놓인다 → 폭으로 나눈 나머지가 한 값에 몰리는 가장 큰 폭.
    /// (참 폭의 약수도 똑같이 몰리므로 큰 쪽을 고른다.)
    /// </summary>
    private static (int Tile, int PhaseX, int PhaseY)? Grid(Picture frame, List<int> palette, List<string>? notes = null)
    {
        var across = new List<int>();
        var down = new List<int>();
        for (int y = BandTop; y < BandBottom; y += 7) Edges(frame, palette, y, horizontal: true, across);
        for (int x = 4; x < frame.Width; x += 7) Edges(frame, palette, x, horizontal: false, down);
        notes?.Add($"색 바뀌는 점 가로 {across.Count} · 세로 {down.Count}");
        if (across.Count < 40 || down.Count < 40) return null;

        // 폭마다 「경계에 놓인 몫」 (가로 · 세로 중 낮은 쪽)
        var shares = new (int PhaseX, int PhaseY, double Share)[MaxTile + 1];
        double top = 0;
        for (int tile = MinTile; tile <= MaxTile; tile++)
        {
            var (px, shareX) = Peak(across, tile);
            var (py, shareY) = Peak(down, tile);
            shares[tile] = (px, py, Math.Min(shareX, shareY));
            top = Math.Max(top, shares[tile].Share);
        }
        // 참 폭과 그 약수는 몫이 거의 같고 (가장 높다), 참 폭의 배수는 경계가 두 자리로 갈려 절반쯤으로 떨어진다 → 가장 높은 몫에 가까운 것 중 가장 큰 폭.
        // 몫이 1 이 아닐 수 있다: 지도 위의 글자 · 흰 네모의 가장자리가 바닥 색과 섞여 경계 아닌 곳에서도 색이 바뀐다
        // (숲의 나라는 1.00 · 바위의 나라는 갈색이 여섯 가지라 0.79 — 12-20 실제 화면. 0.85 를 넘어야 한다던 옛 문턱에 걸려 멈췄다).
        (int Tile, int PhaseX, int PhaseY)? found = null;
        if (top >= MinGridShare)
            for (int tile = MaxTile; tile >= MinTile && found is null; tile--)
                if (shares[tile].Share >= top - GridSlack) found = (tile, shares[tile].PhaseX, shares[tile].PhaseY);
        if (found is null) notes?.Add($"칸 경계가 한 폭에 안 몰림 (가장 높은 몫 {top:0.00})");
        return found;
    }

    private static void Edges(Picture frame, List<int> palette, int line, bool horizontal, List<int> into)
    {
        int last = -1, lastAt = -10, end = horizontal ? frame.Width : BandBottom;
        for (int at = horizontal ? 0 : BandTop; at < end; at++)
        {
            int x = horizontal ? at : line, y = horizontal ? line : at;
            if (Covered(x, y)) { last = -1; continue; }
            int c = Index(palette, Color(frame, x, y));
            if (c < 0) continue;
            if (last >= 0 && c != last && at - lastAt <= 3) into.Add(at);
            last = c;
            lastAt = at;
        }
    }

    /// <summary>나머지가 가장 몰린 값과 그 몫 (양옆 한 점까지 같은 것으로 친다).</summary>
    private static (int Phase, double Share) Peak(List<int> edges, int tile)
    {
        var hist = new int[tile];
        foreach (int e in edges) hist[e % tile]++;
        int best = 0, bestCount = -1;
        for (int i = 0; i < tile; i++)
        {
            int n = hist[i] + hist[(i + 1) % tile] + hist[(i + tile - 1) % tile];
            if (n > bestCount || (n == bestCount && hist[i] > hist[best])) (best, bestCount) = (i, n);
        }
        // 몰린 세 값 중 가장 많은 값이 경계다 (경계 아닌 곳에서 바뀐 점이 한쪽 옆에 더 얹히면 가운데가 한 점 밀린다)
        int left = (best + tile - 1) % tile, right = (best + 1) % tile, peak = best;
        if (hist[left] > hist[peak]) peak = left;
        if (hist[right] > hist[peak]) peak = right;
        return (peak, bestCount / (double)edges.Count);
    }

    private static double Entropy(int[] counts, int total)
    {
        double h = 0;
        foreach (int n in counts) if (n > 0) h -= n / (double)total * Math.Log(n / (double)total);
        return h;
    }
}
