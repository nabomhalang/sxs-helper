using System.Text;
using Sxs.Core.Maps;
using Xunit;

namespace Sxs.Tests;

public sealed class GatherMapTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-gather-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static byte[] Json(string ground = ".3t3", string at = "A2B.B2", string spots = "[[0,0,0,-1,0],[2,1,0,-1,1]]", string icon = "materials/item_8124.png", string tier = "rare", string origin = "") => Encoding.UTF8.GetBytes(
        "{\"maps\":[{\"id\":11,\"name\":\"Verdantglade\",\"w\":3,\"h\":2," + origin + "\"t\":\"" + ground + "\",\"a\":[\"Verdantglade I\",\"Verdantglade IX\"],\"at\":\"" + at + "\"," +
        "\"L\":[{\"tier\":\"" + tier + "\",\"name\":\"Potato\",\"icon\":\"" + icon + "\",\"lo\":210,\"hi\":390,\"daily\":20,\"gives\":[[\"Potato\",4,70],[\"Refined Ore\",\"110&ndash;130\",30]],\"s\":" + spots + ",\"gz\":\".g2.g2\"}," +
        "{\"tier\":\"gem\",\"name\":\"Mine\",\"icon\":\"home/gem-box.webp\",\"lo\":1800,\"hi\":1800,\"daily\":5,\"gives\":[[\"T1 Gem\",1,100]],\"s\":[]}]}]}");

    // ---------- 자료 읽기

    [Fact]
    public void 아랫줄부터_적힌_자료를_위에서_아래로_읽는다()
    {
        var k = Assert.Single(GatherAtlas.Parse(Json()).Kingdoms);
        Assert.Equal("ttt...", new string(k.Ground));
        Assert.Equal([-1, 1, 1, 0, 0, 1], k.AreaAt.Select(a => (int)a));
        var layer = k.Layers[0];
        Assert.Equal([new GatherSpot(0, 1, 0), new GatherSpot(2, 0, 1)], layer.Spots);
        Assert.Equal([false, true, true, false, true, true], layer.Zone);
        Assert.Equal("item_8124.png", layer.Icon);
        Assert.Null(k.Layers[1].Icon);       // png 가 아닌 그림은 모양으로
        Assert.Equal("110~130", layer.Drops[1].Amount);
    }

    [Theory]
    [InlineData("../../evil.png")]
    [InlineData("materials/../item_1.png")]
    [InlineData("materials/item_1.png?x=1")]
    [InlineData("https://example.com/item_1.png")]
    public void 이상한_그림_이름은_주소나_파일_이름으로_안_쓴다(string icon) => Assert.Null(GatherAtlas.Parse(Json(icon: icon)).Kingdoms[0].Layers[0].Icon);

    [Fact]
    public void 모르는_갈래는_빼고_나머지를_보인다() => Assert.Equal(GatherKind.Gem, Assert.Single(GatherAtlas.Parse(Json(tier: "mythic")).Kingdoms[0].Layers).Kind);

    public static TheoryData<byte[]> Broken => new()
    {
        Encoding.UTF8.GetBytes("<!doctype html><html></html>"),
        Encoding.UTF8.GetBytes("{}"),
        Encoding.UTF8.GetBytes("{\"maps\":[]}"),
        Encoding.UTF8.GetBytes("{\"maps\":[{\"id\":11,\"name\":\"x\",\"w\":99999,\"h\":2}]}"),
        Json(ground: ".9999999"),
        Json(ground: ".99999999999999999999"),
        Json(at: "Z6"),
        Json(spots: "[[3,0,0,-1,0]]"),
        Json(spots: "[[0,0,0,-1,7]]"),
        Json(spots: "[[0,0]]"),
        Json(spots: "\"?\""),
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void 꼴이_다르면_반쯤_읽지_않고_그만둔다(byte[] json) => Assert.ThrowsAny<FormatException>(() => GatherAtlas.Parse(json));

    [Theory]
    [InlineData("I", 1)]
    [InlineData("IV", 4)]
    [InlineData("IX", 9)]
    [InlineData("XIV", 14)]
    [InlineData("XVIII", 18)]
    [InlineData("", null)]
    [InlineData("East", null)]
    public void 로마_숫자를_읽는다(string text, int? number) => Assert.Equal(number, GatherNames.Roman(text));

    [Fact]
    public void 구역은_우리말_이름에_번호로()
    {
        var k = GatherAtlas.Parse(Json()).Kingdoms[0];
        Assert.Equal("숲의 나라 9", GatherNames.Area(k, 1));
        Assert.Equal("Moon Cake", GatherNames.Item("Moon Cake"));       // 새로 생긴 재료는 적힌 그대로
        Assert.Equal(["모르는 재료 Moon Cake"], GatherViews.Problems(new GatherAtlas([.. Enumerable.Range(0, 7).Select(_ => k with { Layers = [k.Layers[0] with { Name = "Moon Cake" }] })])));
    }

    /// <summary>사이트에 지금 있는 나라 · 재료(12-23 에 여덟째 나라가 생겼다)가 창에 영어로 안 남는다.</summary>
    [Fact]
    public void 있는_나라와_재료는_다_우리말로()
    {
        Assert.Empty(GatherViews.Problems(GatherAtlas.Parse(DemoGather.Data())));
        Assert.All(["Sweet Azurite Blueberry", "Premium Obsidian Sea Cucumber", "Radiant Pink Diamond Fruit"], (string n) => Assert.NotEqual(n, GatherNames.Item(n)));
    }

    // ---------- 받아 두기

    private GatherStore Store(DemoGather site) => new(_dir, site);

    [Fact]
    public async Task 한_번_받으면_사이트가_안_돼도_열린다()
    {
        var site = new DemoGather();
        Assert.Null(Store(site).Saved());
        Assert.Equal(8, (await Store(site).FetchAsync(have: false, default))!.Kingdoms.Count);
        site.Down = true;
        Assert.Equal(8, Store(site).Saved()!.Kingdoms.Count);
        Assert.Null(await Store(new DemoGather()).FetchAsync(have: true, default));       // 바뀐 것이 없으면 다시 안 받는다
    }

    private sealed class Says(byte[]? body) : IGatherWeb
    {
        public Task<GatherReply> GetAsync(Uri from, string? tag, int maxBytes, CancellationToken ct) => Task.FromResult(new GatherReply(body, "\"new\""));
    }

    [Fact]
    public async Task 못_읽는_것이_오면_받아_둔_지도를_덮어쓰지_않는다()
    {
        await Store(new DemoGather()).FetchAsync(have: false, default);
        await Assert.ThrowsAsync<FormatException>(() => new GatherStore(_dir, new Says("<html>"u8.ToArray())).FetchAsync(have: true, default));
        Assert.Equal(8, Store(new DemoGather()).Saved()!.Kingdoms.Count);
        Assert.Equal("\"demo\"", File.ReadAllText(Path.Combine(_dir, "gathermap.tag")));
        await Assert.ThrowsAsync<InvalidDataException>(() => new GatherStore(_dir, new Says(null)).FetchAsync(have: false, default));
    }

    [Fact]
    public async Task 받아_둔_파일이_깨졌으면_없는_것으로_보고_통째로_다시_받는다()
    {
        await Store(new DemoGather()).FetchAsync(have: false, default);
        File.WriteAllText(Path.Combine(_dir, "gathermap.json"), "{\"maps\":[");
        var site = new DemoGather();
        var source = new GatherSource(Store(site));
        await source.OpenAsync();
        await source.ReloadAsync();
        Assert.Equal(GatherState.Ready, source.State);
        Assert.Equal(8, source.Atlas!.Kingdoms.Count);
        Assert.Equal("gathermap.json", site.Asked[0]);       // 표시를 안 보냈다
    }

    [Fact]
    public async Task 재료_그림은_한_번만_받고_그림이_아니면_안_쓴다()
    {
        var site = new DemoGather();
        Assert.NotNull(await Store(site).IconAsync("item_1.png", default));
        Assert.NotNull(await Store(site).IconAsync("item_1.png", default));
        Assert.Single(site.Asked);
        Assert.Null(await new GatherStore(_dir, new Says("<html>"u8.ToArray())).IconAsync("item_2.png", default));
        Assert.False(File.Exists(Path.Combine(_dir, "icons", "item_2.png")));
        site.Down = true;
        Assert.Null(await Store(site).IconAsync("item_3.png", default));
    }

    [Fact]
    public async Task 사이트에는_하루에_한_번만_묻는다()
    {
        var site = new DemoGather();
        var now = DateTime.UtcNow;
        async Task<GatherSource> Open()
        {
            var source = new GatherSource(Store(site), () => now);
            await source.OpenAsync();
            await source.OpenAsync();
            return source;
        }
        Assert.Equal(GatherState.Ready, (await Open()).State);
        Assert.Equal(GatherState.Ready, (await Open()).State);
        Assert.Single(site.Asked);
        now += TimeSpan.FromHours(25);
        await Open();
        Assert.Equal(["gathermap.json", "gathermap.json \"demo\""], site.Asked.Distinct());
    }

    [Fact]
    public async Task 못_받으면_화면을_오가도_다시_부르지_않고_다시_받기로만()
    {
        var site = new DemoGather { Down = true };
        var source = new GatherSource(Store(site));
        await source.OpenAsync();
        await source.OpenAsync();
        Assert.Equal((GatherState.Failed, 1), (source.State, site.Asked.Count));
        Assert.NotNull(GatherViews.Cover(source.State, hasMap: false));
        site.Down = false;
        await source.ReloadAsync();
        Assert.Equal(GatherState.Ready, source.State);
        Assert.Null(GatherViews.Cover(source.State, hasMap: true));
    }

    // ---------- 보는 자리

    private static GatherBoard Board(int kingdom = 14)
    {
        var board = new GatherBoard();
        board.Resize(500, 600);
        board.Show(GatherAtlas.Parse(DemoGather.Data()).Kingdoms.First(k => k.Id == kingdom));
        return board;
    }

    private static (double X, double Y) First(GatherBoard board) => board.At(board.Kingdom!.Layers.First(l => board.IsOn(l.Kind)).Spots[0]);

    [Fact]
    public void 왕국_전체가_창에_들어오고_창이_커지면_따라_커진다()
    {
        var board = Board();
        void Inside(double w, double h) => Assert.All(board.Kingdom!.Layers.SelectMany(l => l.Spots), s => Assert.True(board.At(s) is var (x, y) && x >= 0 && y >= 0 && x <= w && y <= h));
        Inside(500, 600);
        board.Resize(1000, 900);
        Inside(1000, 900);
        Assert.Contains(board.Kingdom!.Layers.SelectMany(l => l.Spots), s => board.At(s).X > 500);
    }

    [Fact]
    public void 휠은_마우스_밑에_있던_자리를_그대로_둔다()
    {
        var board = Board();
        var (x, y) = First(board);
        board.Wheel(3, x, y);
        var (x2, y2) = First(board);
        Assert.Equal(x, x2, 6);
        Assert.Equal(y, y2, 6);
    }

    [Fact]
    public void 아무리_끌거나_줄여도_지도를_잃어버리지_않는다()
    {
        var board = Board();
        for (int i = 0; i < 50; i++) board.Pan(900, -700);
        for (int i = 0; i < 50; i++) board.Wheel(-4, 10, 10);
        Assert.Contains(board.Kingdom!.Layers.SelectMany(l => l.Spots), s => board.At(s) is var (x, y) && x >= 0 && y >= 0 && x <= 500 && y <= 600);
        for (int i = 0; i < 50; i++) board.Wheel(4, 250, 300);
        board.Fit();
        Assert.True(First(board) is var (a, b) && a is >= 0 and <= 500 && b is >= 0 and <= 600);
    }

    [Fact]
    public void 채집_자리를_가리키면_알려_주고_끈_재료는_안_잡힌다()
    {
        var board = Board();
        board.Wheel(4, First(board).X, First(board).Y);
        var (x, y) = First(board);
        Assert.True(board.Point(x, y));
        Assert.False(board.Point(x + 1, y));
        Assert.Equal(GatherKind.Gem, board.Hover!.Layer.Kind);
        board.Turn(GatherKind.Gem, false);
        Assert.Null(board.Hover);
        board.Point(x, y);
        Assert.NotEqual(GatherKind.Gem, board.Hover?.Layer.Kind);
    }

    [Fact]
    public void 구역을_누르면_그_구역만_크게_본다()
    {
        var board = Board();
        foreach (var kind in Enum.GetValues<GatherKind>()) board.Turn(kind, false);      // 자리에 안 걸리게
        int area = board.Kingdom!.AreaAt[board.Kingdom.Height / 2 * board.Kingdom.Width + board.Kingdom.Width / 2];
        Assert.True(board.Tap(250, 300));
        Assert.Equal(area, board.Area);
        Assert.False(board.Tap(250, 300) && board.Area == area);
        board.Show(board.Kingdom);
        Assert.Equal(-1, board.Area);
        Assert.False(board.Tap(1, 1));       // 지도 밖
    }

    [Fact]
    public void 구역별_수를_더하면_전체와_같고_많은_차례다()
    {
        var board = Board();
        var areas = board.Areas();
        Assert.Equal(board.Count(-1), areas.Sum(a => a.Count));
        Assert.Equal(areas.OrderByDescending(a => a.Count).Select(a => a.Count), areas.Select(a => a.Count));
        board.Focus(areas[0].Area);
        Assert.Equal($"채집 자리 {areas[0].Count}곳", GatherViews.Head(board).Sub);
    }

    private sealed class CountingPen : IGatherPen
    {
        public int Marks, Icons, Texts, Rings;
        public GatherRaster? Last;
        public HashSet<GatherKind> Kinds { get; } = [];
        public void Raster(GatherRaster image, double x, double y, double width, double height) => Last = image;
        public void Lines(IReadOnlyList<GatherLine> lines, double scale, double x, double y, uint color, double width) => Assert.NotEmpty(lines);
        public void Text(string text, double x, double y, double size, uint color, uint halo) => Texts++;
        public void Mark(GatherKind kind, double x, double y, double r, uint color, uint rim, double rimWidth) { Marks++; Kinds.Add(kind); }
        public void Ring(double x, double y, double r, uint color, double width) => Rings++;
        public bool Icon(string icon, double x, double y, double size, uint back, uint rim) { Icons++; return true; }
    }

    [Fact]
    public void 켠_재료만_그리고_크게_보면_그림으로_바뀐다()
    {
        var board = Board();
        var pen = new CountingPen();
        board.Paint(pen);
        Assert.Equal(board.Count(-1), pen.Marks);
        Assert.Equal(board.Kingdom!.Areas.Count, pen.Texts);
        var raster = pen.Last;
        board.Pan(3, 3);
        board.Paint(pen = new());
        Assert.Same(raster, pen.Last);       // 옮기기만 하면 바탕을 다시 안 만든다
        board.Turn(GatherKind.Gem, false);
        board.Paint(pen = new());
        Assert.NotSame(raster, pen.Last);
        Assert.DoesNotContain(GatherKind.Gem, pen.Kinds);
        var (x, y) = First(board);
        for (int i = 0; i < 6; i++) board.Wheel(4, x, y);
        board.Point(First(board).X, First(board).Y);
        board.Paint(pen = new());
        Assert.True(pen.Icons > 0 && pen.Marks == 0 && pen.Rings == 1);
    }

    // ---------- 글

    [Fact]
    public void 자리_설명은_구역과_나오는_것과_시간()
    {
        var k = GatherAtlas.Parse(Json()).Kingdoms[0];
        Assert.Equal(("감자", "숲의 나라 1\n감자 4개 (70%) · 정제 광석 110~130개 (30%)\n4~7분마다 밝은 곳 어디선가 다시 나요"), GatherViews.Spot(k, new GatherHit(k.Layers[0], k.Layers[0].Spots[0])));
        Assert.Equal("30분마다 · 하루 5번", GatherViews.LayerSub(k.Layers[1]));
    }

    [Fact]
    public void 게임_좌표는_자료의_칸에_ox_oy를_더한_것()
    {
        // 자료는 아랫줄부터 세고 게임도 그렇다: 자료 (0,0) · (2,1) 에 (2,20) 을 더한 (2,20) · (4,21)
        var k = GatherAtlas.Parse(Json(origin: "\"ox\":2,\"oy\":20,")).Kingdoms[0];
        Assert.Equal((2, 20), k.Origin);
        Assert.Equal([(2, 20), (4, 21)], k.Layers[0].Spots.Select(s => k.Game(s)!.Value));
        Assert.StartsWith("숲의 나라 1 (2, 20)\n감자 4개", GatherViews.Spot(k, new GatherHit(k.Layers[0], k.Layers[0].Spots[0])).Text);
        Assert.StartsWith("숲의 나라 9 (4, 21)\n", GatherViews.Spot(k, new GatherHit(k.Layers[0], k.Layers[0].Spots[1])).Text);
    }

    [Fact]
    public void 구역이_없는_자리는_좌표만()
    {
        var k = GatherAtlas.Parse(Json(spots: "[[0,0,0,-1,-1]]", origin: "\"ox\":-3,\"oy\":0,")).Kingdoms[0];
        Assert.StartsWith("(-3, 0)\n감자 4개", GatherViews.Spot(k, new GatherHit(k.Layers[0], k.Layers[0].Spots[0])).Text);
    }

    [Theory]
    [InlineData("")]                                        // 자료에 없음
    [InlineData("\"ox\":2,")]                               // 하나만
    [InlineData("\"ox\":\"2\",\"oy\":20,")]                 // 수가 아님
    [InlineData("\"ox\":2.5,\"oy\":20,")]
    [InlineData("\"ox\":99999,\"oy\":20,")]                 // 말이 안 되는 수
    public void 게임_좌표를_모르면_지도는_그대로_보이고_좌표만_안_적는다(string origin)
    {
        var k = GatherAtlas.Parse(Json(origin: origin)).Kingdoms[0];
        Assert.Null(k.Origin);
        Assert.Null(k.Game(k.Layers[0].Spots[0]));
        Assert.StartsWith("숲의 나라 1\n감자 4개", GatherViews.Spot(k, new GatherHit(k.Layers[0], k.Layers[0].Spots[0])).Text);
    }

    [Theory]
    [InlineData(100, 100, 118, 60)]      // 오른쪽
    [InlineData(450, 100, 232, 60)]      // 왼쪽
    [InlineData(100, 2, 118, 8)]         // 위로 안 나가게
    public void 설명_상자는_지도_안에(double x, double y, double left, double top) => Assert.Equal((left, top), GatherViews.TipAt(x, y, 200, 80, 500, 600));

    [Fact]
    public void 좁으면_설명_상자를_아래나_위로_보내_가리킨_자리를_안_덮는다()
    {
        Assert.Equal((58, 118), GatherViews.TipAt(170, 100, 224, 80, 350, 450));
        Assert.Equal((58, 302), GatherViews.TipAt(170, 400, 224, 80, 350, 450));
    }

    [Fact]
    public void 끈_재료는_설정에_적고_다시_읽는다()
    {
        Assert.Equal("gem,refined", GatherViews.SaveOff([GatherKind.Refined, GatherKind.Gem]));
        Assert.Equal([GatherKind.Gem, GatherKind.Refined], GatherViews.ReadOff("gem, refined,mythic,7"));
        Assert.Empty(GatherViews.ReadOff(null));
    }

    [Fact]
    public void 원래_지도는_보던_왕국으로_연다()
    {
        Assert.Equal("https://www.purrwikimania.com/gathering-map#map=14&show=refined", GatherMap.Page(14).AbsoluteUri);
        Assert.Equal("https://www.purrwikimania.com/gathering-map", GatherMap.Page(null).AbsoluteUri);
    }
}
