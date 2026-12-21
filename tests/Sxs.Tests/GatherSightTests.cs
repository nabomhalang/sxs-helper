using Sxs.Core.Gather;
using Sxs.Core.Maps;
using Sxs.Core.Vision;
using Xunit;

namespace Sxs.Tests;

/// <summary>자동 채집의 보는 쪽: 큰 지도에서 자리 찾기 · 월드 화면 글자. 그림은 다 만든 것 (게임 화면은 저장소에 안 담는다).</summary>
public sealed class GatherSightTests
{
    private static readonly (byte R, byte G, byte B) Grass = (132, 147, 105), Wood = (69, 109, 59), Void = (46, 48, 48), Water = (60, 110, 170);

    /// <summary>지어낸 나라: 씨앗으로 뿌린 풀 · 나무 · 언덕 · 물 · 지도 밖.</summary>
    private static GatherKingdom Kingdom(int w = 90, int h = 110, int seed = 7, bool inland = false)
    {
        var random = new Random(seed);
        var ground = new char[w * h];
        // inland = 물 · 지도 밖이 없는 안쪽 (숲의 나라 한가운데가 이렇다 — 화면 색이 풀 · 나무 둘뿐)
        for (int i = 0; i < ground.Length; i++) ground[i] = random.Next(100) switch { < 40 => '.', < 65 => 't', < 80 => 'h', < 84 => inland ? '.' : 'w', _ => inland ? 't' : ' ' };
        var areaAt = new short[w * h];
        Array.Fill(areaAt, (short)-1);
        var layer = new GatherLayer(GatherKind.Rare, "Potato", null, 240, 420, 20, [], [new GatherSpot(3, 4, -1)], new bool[w * h]);
        return new GatherKingdom(11, "Verdantglade", w, h, ground, areaAt, [], [layer]) { Origin = (2, 20) };
    }

    /// <summary>큰 지도 화면을 그린다: 화면 맨 왼쪽 위 칸이 (offsetX, offsetY).</summary>
    private static Picture Map(GatherKingdom k, int tile, int phaseX, int phaseY, int offsetX, int offsetY,
        Func<char, (byte R, byte G, byte B)>? paint = null, Box? view = null, Func<int, int, char, (byte R, byte G, byte B)?>? zone = null)
    {
        paint ??= ch => ch switch { '.' => Grass, 't' or 'h' => Wood, 'w' => Water, _ => Void };
        var rgb = new byte[900 * 1600 * 3];
        for (int y = 0; y < 1600; y++)
            for (int x = 0; x < 900; x++)
            {
                int cx = (int)Math.Floor((x - phaseX) / (double)tile) + offsetX, cy = (int)Math.Floor((y - phaseY) / (double)tile) + offsetY;
                char ch = cx >= 0 && cx < k.Width && cy >= 0 && cy < k.Height ? k.Ground[cy * k.Width + cx] : ' ';
                var c = zone?.Invoke(cx, cy, ch) ?? paint(ch);
                bool edge = view is { } v && x >= v.X0 && x <= v.X1 && y >= v.Y0 && y <= v.Y1 && (x - v.X0 < 2 || v.X1 - x < 2 || y - v.Y0 < 2 || v.Y1 - y < 2);
                int o = (y * 900 + x) * 3;
                (rgb[o], rgb[o + 1], rgb[o + 2]) = edge ? ((byte)255, (byte)255, (byte)255) : c;
            }
        return new Picture(900, 1600, rgb);
    }

    [Theory]
    [InlineData(20, 8, 3, 10, 30)]
    [InlineData(20, 0, 19, -4, 12)]      // 지도 왼쪽 바깥까지 보이는 자리
    [InlineData(27, 5, 11, 40, 70)]      // 다른 확대
    [InlineData(14, 13, 2, 30, 20)]
    public void 큰_지도에서_지금_보이는_자리를_찾는다(int tile, int phaseX, int phaseY, int offsetX, int offsetY)
    {
        var k = Kingdom();
        var fix = BigMap.Locate(Map(k, tile, phaseX, phaseY, offsetX, offsetY), k);
        Assert.NotNull(fix);
        Assert.Equal((tile, phaseX, phaseY, offsetX, offsetY), (fix.Tile, fix.PhaseX, fix.PhaseY, fix.OffsetX, fix.OffsetY));
        Assert.True(fix.Score > 0.95, $"점수 {fix.Score}");
        Assert.True(fix.Score - fix.RunnerUp > 0.5, $"둘째 {fix.RunnerUp}");
    }

    [Fact]
    public void 화면의_점과_칸을_서로_바꾼다()
    {
        var k = Kingdom();
        var fix = BigMap.Locate(Map(k, 20, 8, 3, 10, 30), k)!;
        Assert.Equal((10, 30), fix.CellAt(8, 3));
        Assert.Equal((10, 30), fix.CellAt(27, 22));
        Assert.Equal((9, 29), fix.CellAt(7, 2));            // 경계 왼쪽 · 위는 앞 칸
        Assert.Equal((32, 69), fix.CellAt(450, 800));
        Assert.Equal((458, 793), fix.PixelOf(32, 69));      // 칸 가운데
        Assert.Equal((32, 69), fix.CellAt(458, 793));
        // 게임 좌표: 자료의 칸 + (ox, oy) · 세로는 아래에서 위로
        Assert.Equal((34, 60), k.Game(32, 69));
        Assert.Equal((32, 69), k.Cell((34, 60)));
    }

    [Fact]
    public void 색이_달라도_무늬로_찾는다()
    {
        // 다른 나라의 색 (모래 · 바위 …) 을 몰라도 된다 — 자료의 바닥이 같으면 색이 같다는 것만 쓴다
        var k = Kingdom();
        var sand = Map(k, 20, 8, 3, 10, 30, ch => ch switch { '.' => (214, 190, 140), 't' => (150, 120, 80), 'h' => (120, 96, 70), 'w' => (40, 90, 160), _ => (20, 20, 24) });
        var fix = BigMap.Locate(sand, k);
        Assert.NotNull(fix);
        Assert.Equal((10, 30), (fix.OffsetX, fix.OffsetY));
    }

    [Fact]
    public void 따로_칠한_구역이_화면에_크게_들어와도_자리를_찾는다()
    {
        // 12-20 실제 게임: 숲의 나라 「거미 여왕 숲」 은 큰 지도에서 풀 = 갈색 · 나무 · 언덕 = 회색으로 칠한다 (서른 칸 x 열아홉 칸).
        // 그 구역이 화면에 다 들어오자 「바닥이 같으면 색이 같다」 점수(칸 하나의 색을 보던 옛 점수)가 0.57 로 떨어져 멀쩡한 지도를 「다른 화면」 으로 보고 두 번 멈췄다
        // (둘째 자리 0.16 · 0.30). 이웃한 칸끼리 색이 다른지를 보는 지금 점수는 구역 안에서도 그대로라 0.79 · 둘째 0.03 이다.
        var k = Kingdom(inland: true);
        var frame = Map(k, 20, 18, 17, 10, 30, zone: (cx, cy, ch) => cx is >= 18 and <= 47 && cy is >= 53 and <= 71
            ? ch switch { '.' => (133, 125, 100), 't' or 'h' => (172, 172, 172), _ => null }
            : null);
        var fix = BigMap.Locate(frame, k);
        Assert.True(fix is not null, BigMap.Explain(frame, k));
        Assert.Equal((20, 18, 17, 10, 30), (fix!.Tile, fix.PhaseX, fix.PhaseY, fix.OffsetX, fix.OffsetY));
        Assert.True(fix.Score > 0.7 && fix.Score - fix.RunnerUp > 0.5, $"점수 {fix.Score} 둘째 {fix.RunnerUp}");
    }

    [Fact]
    public void 글자가_바닥_색으로_번져도_칸을_잡는다()
    {
        // 12-20 실제 게임: 바위의 나라 큰 지도는 갈색이 여섯 가지라, 지도 위의 글자 · 흰 네모의 가장자리가 바닥 색과 섞인 점이 다른 바닥 색으로 읽힌다
        // → 색이 바뀌는 점의 0.79 만 칸 경계에 놓였고 (숲의 나라는 1.00), 0.85 를 넘어야 한다던 옛 문턱에 걸려 지도를 못 읽고 멈췄다.
        var k = Kingdom();
        (byte, byte, byte) sand = (148, 126, 98), rock = (115, 88, 69);
        var clean = Map(k, 20, 8, 3, 10, 30, ch => ch switch { '.' => sand, 't' or 'h' => rock, 'w' => (70, 98, 122), _ => (88, 66, 58) });
        // 글자 열넷: 네 점마다 두 바닥 색이 번갈아 나오는 줄무늬 (칸 경계와 어긋난 자리)
        var rgb = (byte[])clean.Rgb.Clone();
        var random = new Random(4);
        for (int n = 0; n < 14; n++)
        {
            int x0 = 40 + random.Next(600), y0 = 360 + random.Next(880);
            for (int y = y0; y < y0 + 26; y++)
                for (int x = x0; x < x0 + 130; x++)
                {
                    var c = (x - x0) / 4 % 2 == 0 ? sand : rock;
                    int o = (y * 900 + x) * 3;
                    (rgb[o], rgb[o + 1], rgb[o + 2]) = c;
                }
        }
        var frame = new Picture(900, 1600, rgb);
        var fix = BigMap.Locate(frame, k);
        Assert.True(fix is not null, BigMap.Explain(frame, k));
        Assert.Equal((20, 8, 3, 10, 30), (fix!.Tile, fix.PhaseX, fix.PhaseY, fix.OffsetX, fix.OffsetY));
    }

    [Fact]
    public void 안_가_본_구역이_어둡게_덮여도_자리를_찾는다()
    {
        // 12-21 실제 게임: 바위의 나라 동쪽 끝 「덩굴 황야」(탐색도 0%)는 큰 지도에서 통째로 어둡게 덮여 있다. 자료에는 풀밭 · 언덕이 섞여 있는데 화면은 한 색이라,
        // 그 구역이 화면의 3분의 1 을 채우자 자리는 맞게 짚고도 점수가 0.44 (합격선 0.5) 로 떨어져 「다른 화면」 으로 보고 멈췄다.
        // 어두운 칸이 낀 쌍을 빼면 그 화면이 0.90 · 둘째 0.14 다.
        var k = Kingdom(inland: true);
        var frame = Map(k, 20, 10, 11, 20, 25, zone: (cx, cy, ch) => cx is >= 38 and <= 64 && cy is >= 40 and <= 75 ? Void : null);
        var fix = BigMap.Locate(frame, k);
        Assert.True(fix is not null, BigMap.Explain(frame, k));
        Assert.Equal((20, 10, 11, 20, 25), (fix!.Tile, fix.PhaseX, fix.PhaseY, fix.OffsetX, fix.OffsetY));
        Assert.True(fix.Score > 0.7 && fix.Score - fix.RunnerUp > 0.5, $"점수 {fix.Score} 둘째 {fix.RunnerUp}");
    }

    [Fact]
    public void 작은_섬만_보이는_지도는_어두운_칸까지_세서_찾는다()
    {
        // 화면에 땅이 16 × 10칸뿐이고 나머지는 지도 밖이다 — 밝은 칸끼리의 이웃 쌍(294)으로는 모자라다 (300 은 있어야 한다).
        // 어두운 칸을 무조건 빼면 전에 읽히던 이런 화면(안개의 나라 가장자리의 작은 섬)을 못 읽게 된다 → 이때는 전처럼 어두운 칸까지 세서 땅의 가장자리 꼴로 찾는다.
        const int w = 90, h = 110;
        var random = new Random(7);
        var ground = new char[w * h];
        for (int i = 0; i < ground.Length; i++) ground[i] = random.Next(100) switch { < 45 => '.', < 75 => 't', < 90 => 'h', _ => 'w' };
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (x < 40 || x >= 56 || y < 50 || y >= 60) ground[y * w + x] = ' ';
        var k = new GatherKingdom(11, "Verdantglade", w, h, ground, new short[w * h], [], []) { Origin = (2, 20) };
        var frame = Map(k, 20, 8, 3, 25, 15);
        var fix = BigMap.Locate(frame, k);
        Assert.True(fix is not null, BigMap.Explain(frame, k));
        Assert.Equal((20, 8, 3, 25, 15), (fix!.Tile, fix.PhaseX, fix.PhaseY, fix.OffsetX, fix.OffsetY));
    }

    [Fact]
    public void 밝게_본_칸이_어두워지면_지도_위에_뜬_창으로_센다()
    {
        // 지도 점수는 어두운 칸을 안 보므로 어두운 창이 지도를 덮어도 점수는 그대로다 → 「밝던 칸이 어두워졌나」 를 따로 센다
        var k = Kingdom(inland: true);
        var clean = Map(k, 20, 10, 11, 20, 25);
        var rgb = (byte[])clean.Rgb.Clone();
        for (int y = 600; y < 900; y++)
            for (int x = 300; x < 600; x++)
            {
                int o = (y * 900 + x) * 3;
                (rgb[o], rgb[o + 1], rgb[o + 2]) = (37, 37, 38);        // 게임의 창 바탕색 (300 × 300점 = 225칸)
            }
        var panel = new Picture(900, 1600, rgb);
        var fix = BigMap.Locate(panel, k);
        Assert.True(fix is { OffsetX: 20, OffsetY: 25, Score: > 0.9 }, BigMap.Explain(panel, k));       // 점수로는 멀쩡한 지도다

        var lit = new LitCells(k.Width, k.Height);
        Assert.Equal(0, lit.Covered(BigMap.Shade(panel, fix!), 30));              // 처음 본 화면: 밝게 본 적이 없으니 모른다 (안 가 본 구역일 수 있다)
        lit = new LitCells(k.Width, k.Height);
        Assert.Equal(0, lit.Covered(BigMap.Shade(clean, fix!), 30));              // 깨끗한 지도를 먼저 봤다
        Assert.InRange(lit.Covered(BigMap.Shade(panel, fix!), 30), 150, 225);     // 그 뒤에 창이 떴다 — 가장자리 한 줄은 빼고 센다
        Assert.Equal(0, lit.Covered(BigMap.Shade(clean, fix!), 30));              // 창이 닫히면 다시 지도 (기억은 그대로)

        // 안 가 본 구역처럼 처음부터 어두웠던 칸은 몇 번을 봐도 세지 않고, 지도를 끌어 다른 자리에서 봐도 같은 칸으로 견준다
        var fog = Map(k, 20, 10, 11, 20, 25, zone: (cx, cy, ch) => cx is >= 38 and <= 64 && cy is >= 40 and <= 75 ? Void : null);
        var moved = Map(k, 20, 4, 17, 26, 31, zone: (cx, cy, ch) => cx is >= 38 and <= 64 && cy is >= 40 and <= 75 ? Void : null);
        lit = new LitCells(k.Width, k.Height);
        Assert.Equal(0, lit.Covered(BigMap.Shade(fog, BigMap.Locate(fog, k)!), 30));
        Assert.Equal(0, lit.Covered(BigMap.Shade(moved, BigMap.Locate(moved, k)!), 30));
        Assert.Equal(0, lit.Covered(BigMap.Shade(fog, BigMap.Locate(fog, k)!), 30));
    }

    [Fact]
    public void 지도_밖에_뒤의_화면이_비쳐도_칸을_잡는다()
    {
        // 12-20 실제 게임: 안개의 나라는 지도 밖의 어두운 곳에 뒤의 화면(산호 · 바위)이 어른거린다. 지도 밖이 화면의 절반을 넘자
        // 그 얼룩의 가장자리가 「색이 바뀌는 점」 의 대부분이 돼서 칸 경계에 놓인 몫이 0.55 로 떨어졌고, 지도를 못 읽고 멈췄다.
        var k = Kingdom();
        var clean = Map(k, 20, 8, 3, 60, 70);           // 화면의 오른쪽 3분의 1 · 아래 절반이 나라 밖
        var rgb = (byte[])clean.Rgb.Clone();
        (byte, byte, byte)[] dark = [(34, 37, 39), (45, 44, 43), (52, 50, 48), (40, 47, 55)];
        for (int y = 0; y < 1600; y++)
            for (int x = 0; x < 900; x++)
            {
                int o = (y * 900 + x) * 3;
                if ((rgb[o], rgb[o + 1], rgb[o + 2]) != Void) continue;
                (rgb[o], rgb[o + 1], rgb[o + 2]) = dark[(x / 7 * 31 + y / 7 * 17) % dark.Length];       // 일곱 점짜리 얼룩 (칸 경계와 어긋난다)
            }
        var frame = new Picture(900, 1600, rgb);
        var fix = BigMap.Locate(frame, k);
        Assert.True(fix is not null, BigMap.Explain(frame, k));
        Assert.Equal((20, 8, 3, 60, 70), (fix!.Tile, fix.PhaseX, fix.PhaseY, fix.OffsetX, fix.OffsetY));
    }

    [Fact]
    public void 큰_지도의_차원문_표시_둘레를_안다()
    {
        var k = Kingdom();
        // 물은 실제 큰 지도의 색으로 (숲의 나라 = 밝은 하늘색) — 표시와 헷갈리면 물가의 자리를 못 누른다
        var clean = Map(k, 20, 8, 3, 10, 30, ch => ch switch { '.' => Grass, 't' or 'h' => Wood, 'w' => (120, 170, 220), _ => Void });
        var rgb = (byte[])clean.Rgb.Clone();
        for (int dy = -15; dy <= 15; dy++)
            for (int dx = -15; dx <= 15; dx++)
                if (dx * dx + dy * dy <= 15 * 15)
                {
                    int o = ((800 + dy) * 900 + 400 + dx) * 3;
                    (rgb[o], rgb[o + 1], rgb[o + 2]) = (38, 130, 180);
                }
        var frame = new Picture(900, 1600, rgb);
        Assert.True(BigMap.NearPortal(frame, 400, 800));
        Assert.True(BigMap.NearPortal(frame, 421, 821));        // 실제 게임에서 표시가 눌린 거리 (가운데에서 27점)
        Assert.False(BigMap.NearPortal(frame, 400, 860));
        Assert.False(BigMap.NearPortal(frame, 460, 800));
        for (int y = 400; y <= 1200; y += 40)
            for (int x = 80; x <= 620; x += 40) Assert.False(BigMap.NearPortal(clean, x, y), $"({x}, {y})");       // 물이 있어도 표시로 안 본다
        // 누를 칸: 표시 옆이면 떨어진 가까운 칸 · 멀면 그 칸 그대로
        var fix = BigMap.Locate(frame, k)!;
        var near = fix.CellAt(410, 810);
        var aim = GatherRunner.Aim(frame, fix, near.X, near.Y);
        Assert.NotNull(aim);
        Assert.True(aim.Value.OffX != 0 || aim.Value.OffY != 0);
        Assert.False(BigMap.NearPortal(frame, aim.Value.At.X, aim.Value.At.Y));
        var far = fix.CellAt(200, 600);
        Assert.Equal((fix.PixelOf(far.X, far.Y), 0, 0), GatherRunner.Aim(frame, fix, far.X, far.Y));
    }

    [Theory]
    [InlineData(0.79, 0.03, true)]       // 12-20 실제 화면 (거미 여왕 숲이 다 보일 때 · 이웃 점수)
    [InlineData(1.00, 0.22, true)]
    [InlineData(0.55, 0.20, true)]
    [InlineData(0.55, 0.30, false)]      // 둘째와 안 벌어지면 하나로 못 정한다
    [InlineData(0.45, 0.00, false)]      // 너무 낮으면 벌어져도 안 받는다
    public void 점수가_넉넉하고_둘째와_벌어져야_찾았다고_한다(double score, double runnerUp, bool sure) =>
        Assert.Equal(sure, BigMap.Sure(score, runnerUp));

    [Fact]
    public void 다른_나라의_지도면_못_찾는다()
    {
        Assert.Null(BigMap.Locate(Map(Kingdom(seed: 8), 20, 8, 3, 10, 30), Kingdom(seed: 7)));
    }

    [Fact]
    public void 지도가_아닌_화면은_못_찾는다()
    {
        var flat = new byte[900 * 1600 * 3];
        Array.Fill(flat, (byte)120);
        Assert.Null(BigMap.Locate(new Picture(900, 1600, flat), Kingdom()));
        var noise = new byte[900 * 1600 * 3];
        new Random(3).NextBytes(noise);
        Assert.Null(BigMap.Locate(new Picture(900, 1600, noise), Kingdom()));
        Assert.Null(BigMap.Locate(new Picture(450, 800, new byte[450 * 800 * 3]), Kingdom()));
    }

    [Fact]
    public void 흰_네모를_찾고_그_가운데가_어느_칸인지_안다()
    {
        var k = Kingdom();
        var box = new Box(397, 359, 529, 600);
        var frame = Map(k, 20, 8, 3, 10, 30, view: box);
        Assert.Equal(box, BigMap.ViewBox(frame));
        var fix = BigMap.Locate(frame, k);
        Assert.NotNull(fix);
        Assert.Equal((10, 30), (fix.OffsetX, fix.OffsetY));
        Assert.Equal((32, 53), fix.CellAt(463, 479));
        Assert.Null(BigMap.ViewBox(Map(k, 20, 8, 3, 10, 30)));
    }

    [Fact]
    public void 누른_뒤_지도가_그대로인지_칸의_색으로_안다()
    {
        // 큰 지도를 누르면 흰 네모만 옮겨지고 지도는 그대로다 — 그때는 누르기 전에 읽은 자리를 그대로 써도 된다
        var k = Kingdom(inland: true);
        var before = Map(k, 20, 10, 11, 20, 25, view: new Box(397, 359, 529, 600));
        var fix = BigMap.Locate(before, k)!;
        Assert.NotNull(fix);
        Assert.True(BigMap.Unmoved(before, Map(k, 20, 10, 11, 20, 25, view: new Box(150, 900, 282, 1141)), fix));       // 네모만 옮겨졌다
        Assert.True(BigMap.Unmoved(before, before, fix));
        Assert.False(BigMap.Unmoved(before, Map(k, 20, 10, 11, 21, 25, view: new Box(150, 900, 282, 1141)), fix));      // 지도가 한 칸 움직였다
        Assert.False(BigMap.Unmoved(before, Map(k, 20, 10, 11, 20, 26), fix));

        // 지도 위에 어두운 창이 떴다 (게임의 창 바탕 · 300 × 400점 = 300칸) — 밝던 칸이 어두워진다
        var rgb = (byte[])before.Rgb.Clone();
        for (int y = 600; y < 1000; y++)
            for (int x = 300; x < 600; x++)
            {
                int o = (y * 900 + x) * 3;
                (rgb[o], rgb[o + 1], rgb[o + 2]) = (37, 37, 38);
            }
        Assert.False(BigMap.Unmoved(before, new Picture(900, 1600, rgb), fix));
        Assert.False(BigMap.Unmoved(before, new Picture(900, 1500, new byte[900 * 1500 * 3]), fix));     // 다른 크기의 화면
    }

    /// <summary>
    /// 실제 게임의 흰 네모처럼 둘레를 칠한다 (12-22 바위의 나라 화면에서 잰 것): 줄 바로 바깥 5점은 어둡게 번지고,
    /// 네모 안은 가장자리에서 30점 안쪽까지 점점 어두워진다 (가장자리 바로 안은 바닥보다 25 어둡다 — 같은 바닥으로 치는 차이 10 을 넘는다).
    /// </summary>
    private static Picture Shade(Picture frame, Box box)
    {
        var rgb = (byte[])frame.Rgb.Clone();
        for (int y = Math.Max(0, box.Y0 - 5); y <= Math.Min(frame.Height - 1, box.Y1 + 5); y++)
            for (int x = Math.Max(0, box.X0 - 5); x <= Math.Min(frame.Width - 1, box.X1 + 5); x++)
            {
                bool inside = x > box.X0 + 2 && x < box.X1 - 2 && y > box.Y0 + 2 && y < box.Y1 - 2;
                int edge = Math.Min(Math.Min(Math.Abs(x - box.X0), Math.Abs(x - box.X1)), Math.Min(Math.Abs(y - box.Y0), Math.Abs(y - box.Y1)));
                if (edge <= 2) continue;                                       // 줄 자체 (흰색 · 그대로)
                int dark = inside ? Math.Max(0, 25 - (edge - 3) * 25 / 30) : 20;
                if (dark == 0) continue;
                int o = (y * frame.Width + x) * 3;
                for (int c = 0; c < 3; c++)
                    if (rgb[o + c] > 58) rgb[o + c] = (byte)Math.Max(59, rgb[o + c] - dark);
            }
        return new Picture(frame.Width, frame.Height, rgb);
    }

    [Fact]
    public void 흰_네모의_둘레가_어두워져도_지도가_그대로인지_안다()
    {
        // 실제 게임의 네모는 둘레가 어둡게 번진다 — 네모가 옮겨지면 옛 자리 · 새 자리 둘레의 칸 색이 바뀌지만 지도는 그대로다
        var k = Kingdom(inland: true);
        var was = new Box(397, 359, 529, 600);
        var now = new Box(150, 900, 282, 1141);
        var before = Shade(Map(k, 20, 10, 11, 20, 25, view: was), was);
        var fix = BigMap.Locate(before, k)!;
        Assert.NotNull(fix);
        Assert.True(BigMap.Unmoved(before, Shade(Map(k, 20, 10, 11, 20, 25, view: now), now), fix));
        Assert.False(BigMap.Unmoved(before, Shade(Map(k, 20, 10, 11, 21, 25, view: now), now), fix));      // 지도가 한 칸 움직였다

        // 나라 끝: 지도가 왼쪽 아래 귀퉁이에만 있고, 옮겨진 네모가 그 칸들 위에 걸렸다 (12-22 실제 화면 — 밝은 칸 300 남짓 중 80 남짓을 네모가 덮음)
        (byte R, byte G, byte B)? Corner(int cx, int cy, char ch) => cx < 36 && cy >= 70 ? null : Void;
        var top = new Box(600, 380, 732, 621);                                 // 누르기 전 네모는 지도 밖에
        var low = new Box(124, 1002, 256, 1243);                               // 누른 뒤 네모는 지도 칸 위에
        var edgeBefore = Shade(Map(k, 20, 10, 11, 20, 25, zone: Corner, view: top), top);
        var edgeFix = new BigMapFix(20, 10, 11, 20, 25, 1, 0, 0);
        Assert.True(BigMap.Unmoved(edgeBefore, Shade(Map(k, 20, 10, 11, 20, 25, zone: Corner, view: low), low), edgeFix));
        Assert.False(BigMap.Unmoved(edgeBefore, Shade(Map(k, 20, 10, 11, 20, 26, zone: (cx, cy, ch) => cx < 36 && cy >= 71 ? null : Void, view: low), low), edgeFix));

        // 누르기 전 네모도 지도 칸 위에 있었다 — 옛 자리의 어두운 칸도 빼야 한다. 줄 바깥 4점에 칸 가운데가 오게 놓아 번진 것도 빼는지 본다
        // (칸 가운데는 가로 20k · 세로 1 + 20k — 칸 경계가 10 · 11 에서 시작한다)
        var near = new Box(44, 945, 176, 1186);                               // 40 = 44 - 4 · 180 = 176 + 4 · 941 = 945 - 4
        var moved = new Box(144, 1005, 276, 1246);                            // 140 = 144 - 4 · 280 = 276 + 4 · 1001 = 1005 - 4
        var nearBefore = Shade(Map(k, 20, 10, 11, 20, 25, zone: Corner, view: near), near);
        Assert.Equal(near, BigMap.ViewBox(nearBefore));
        Assert.True(BigMap.Unmoved(nearBefore, Shade(Map(k, 20, 10, 11, 20, 25, zone: Corner, view: moved), moved), edgeFix));
        Assert.False(BigMap.Unmoved(nearBefore, Shade(Map(k, 20, 10, 11, 21, 25, zone: (cx, cy, ch) => cx < 37 && cy >= 70 ? null : Void, view: moved), moved), edgeFix));
    }

    [Fact]
    public void 나라_끝에서_지도가_귀퉁이만_보여도_그대로인지_안다()
    {
        // 12-22 실제 게임: 바위의 나라 북동쪽 끝 — 화면의 왼쪽 아래 귀퉁이에만 지도가 있고 나머지는 지도 밖이다.
        // 어두운 칸은 견주지 않으므로, 밝은 칸이 적어도(여기서는 12 × 8칸) 그 칸들이 그대로면 그대로다
        var k = Kingdom(inland: true);
        (byte R, byte G, byte B)? Corner(int cx, int cy, char ch) => cx < 32 && cy >= 72 ? null : Void;        // 왼쪽 아래 12 × 8칸만 지도 (offset 20, 25 → 화면 칸 0 ~ 11 · 47 ~ 54)
        var before = Map(k, 20, 10, 11, 20, 25, zone: Corner);
        var after = Map(k, 20, 10, 11, 20, 25, zone: Corner, view: new Box(80, 1000, 212, 1241));
        var fix = new BigMapFix(20, 10, 11, 20, 25, 1, 0, 0);
        Assert.True(BigMap.Unmoved(before, after, fix));
        Assert.False(BigMap.Unmoved(before, Map(k, 20, 10, 11, 21, 25, zone: (cx, cy, ch) => cx < 33 && cy >= 72 ? null : Void), fix));     // 한 칸 움직였다
        // 밝은 칸이 너무 적으면(여기서는 2 × 16칸 = 32칸 · 문턱 40) 그대로인지 모른다고 본다
        var tiny = Map(k, 20, 10, 11, 20, 25, zone: (cx, cy, ch) => cx < 21 && cy >= 72 ? null : Void);
        Assert.False(BigMap.Unmoved(tiny, tiny, fix));
    }

    // ---------- 월드 화면 글자

    [Theory]
    [InlineData("숲의 나라 16 (25, 125)", 25, 125)]
    [InlineData("꽃바다 밀림 (24.79)", 24, 79)]           // 쉼표가 점으로 읽힘
    [InlineData("····(136,99)", 136, 99)]
    public void 좌표를_읽는다(string text, int x, int y) => Assert.Equal((x, y), WorldReader.Position([text]));

    [Theory]
    [InlineData("소원 꽃바다 (32,5기")]       // 끝 숫자와 괄호가 뭉개짐 → 버린다
    [InlineData("소원 꽃바다 (25,7")]
    [InlineData("숲의 나라 16")]
    [InlineData("")]
    public void 끝까지_안_읽힌_좌표는_버린다(string text) => Assert.Null(WorldReader.Position([text]));

    [Fact]
    public void 여러_번_읽은_것_중_많이_나온_좌표를_고른다()
    {
        Assert.Equal((32, 57), WorldReader.Position(["소원 꽃바다 (32,5기", "소원 꽃바다 (32, 57)", "(32,57)"]));
        Assert.Equal((32, 57), WorldReader.Position(["(82,57)", "(32,57)", "(32, 57)"]));
        Assert.Null(WorldReader.Position([]));
    }

    [Theory]
    [InlineData("감자x4", "감자", 4)]
    [InlineData("두두베리 x2", "두두베리", 2)]
    [InlineData("새알X1", "새알", 1)]
    public void 캔_것을_읽는다(string text, string item, int count) => Assert.Equal((item, count), WorldReader.Loot([text]));

    [Theory]
    [InlineData("")]
    [InlineData("감자")]
    [InlineData("x4")]
    [InlineData("현재 상태에서 할 수 없어요.")]
    public void 캔_것이_아닌_글은_버린다(string text) => Assert.Null(WorldReader.Loot([text]));

    [Fact]
    public void 멀리서_재료를_누르면_뜨는_거절_알림을_안다()
    {
        Assert.True(WorldReader.Refused(["", "현재 상태에서 할 수 없어요."]));
        Assert.False(WorldReader.Refused(["소원 꽃바다"]));
        Assert.False(WorldReader.Refused([]));
    }

    [Fact]
    public void 두두베리는_게임에_뜨는_이름으로() => Assert.Equal("두두베리", GatherNames.Item("Rounberry"));
}
