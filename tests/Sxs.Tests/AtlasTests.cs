using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>진짜 화면 지도(data/atlas). 화면은 빈 바탕에 그 화면의 조각을 붙여 흉내 낸다.</summary>
public class AtlasTests
{
    private static readonly Atlas Map = Atlas.Load(Path.Combine(Paint.DataDir, "atlas"));

    private static Picture Screen(params string[] ids)
    {
        var frame = Paint.Blank();
        foreach (var id in ids)
            foreach (var piece in Map.Get(id)!.Need) frame = frame.With(piece.Picture, piece.X, piece.Y);
        return frame;
    }

    private static string[] Steps(string from, string to) => Map.Route(from, to)!.Select(s => s.ToString()).ToArray();

    [Fact]
    public void 지도가_PowerShell_판과_글자까지_같다()
    {
        var want = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "atlas.txt"))
            .Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0 && l[0] != '#').ToList();
        Assert.NotEmpty(want);
        Assert.Equal(want, Map.Describe());
    }

    public static TheoryData<string> AllScreens()
    {
        var all = new TheoryData<string>();
        foreach (var screen in Map.Screens) all.Add(screen.Id);
        return all;
    }

    [Theory]
    [MemberData(nameof(AllScreens))]
    public void 조각이_다_보이면_그_화면이다(string id)
    {
        Assert.Equal(id, Map.Find(Screen(id))?.Id);
    }

    [Fact]
    public void 아무것도_없는_화면은_모르는_화면이다()
    {
        Assert.Null(Map.Find(Paint.Blank()));
    }

    [Fact]
    public void 팝업이_떠_있으면_밑_화면보다_팝업이_먼저다()
    {
        Assert.Equal("profile", Map.Find(Screen("home", "profile"))?.Id);
        Assert.Equal("exit_confirm", Map.Find(Screen("menu", "exit_confirm"))?.Id);
        Assert.True(Map.Get("profile")!.IsPopup);
        Assert.False(Map.Get("home")!.IsPopup);
    }

    [Fact]
    public void 조각이_둘인_화면은_하나만_보여서는_아니다()
    {
        var daily = Map.Get("daily_event")!;
        Assert.Equal(2, daily.Need.Count);
        foreach (var piece in daily.Need)
            Assert.NotEqual("daily_event", Map.Find(Paint.Blank().With(piece.Picture, piece.X, piece.Y))?.Id);
    }

    [Fact]
    public void 조각이_자리에서_벗어나_있으면_아니다()
    {
        var piece = Map.Get("quest_daily")!.Need[0];
        Assert.Null(Map.Find(Paint.Blank().With(piece.Picture, piece.X + 40, piece.Y + 25)));
    }

    [Fact]
    public void 같은_화면까지는_갈_것이_없다()
    {
        Assert.Empty(Map.Route("home", "home")!);
    }

    [Fact]
    public void 가장_짧은_길을_준다()
    {
        Assert.Equal(["tap:830,1258>menu"], Steps("home", "menu"));
        Assert.Equal(["tap:830,1258>menu", "tap:250,1030>quest_daily", "tap:400,1522>quest_weekly"], Steps("home", "quest_weekly"));
        // 길드 토벌에서 주간 퀘스트까지: 나가고 나가서 저택 → 메뉴 → 퀘스트
        Assert.Equal(
            ["tap:60,1522>guild_event", "tap:60,1522>guild", "tap:450,1530>home", "tap:830,1258>menu", "tap:250,1030>quest_daily", "tap:400,1522>quest_weekly"],
            Steps("guild_raid", "quest_weekly"));
    }

    [Fact]
    public void 나가는_법이_뒤로_키인_화면은_키로_나간다()
    {
        Assert.Equal(["key:4>menu"], Steps("codex", "menu"));
        var back = Map.Route("codex", "menu")![0];
        Assert.Equal((4, null), (back.Key, back.Tap));
        // 촬영 화면은 뒤로 키를 누르면 종료 확인 창이 뜬다 → 거기서 「취소」
        Assert.Equal(["key:4>exit_confirm", "tap:290,920>home"], Steps("photo", "home"));
    }

    [Fact]
    public void 들어가는_길을_모르는_화면까지는_길이_없다()
    {
        Assert.Null(Map.Route("home", "shop_trade"));
        // 나오는 길은 있다
        Assert.NotNull(Map.Route("shop_trade", "home"));
    }

    [Fact]
    public void 지도에_없는_화면은_길이_없다()
    {
        Assert.Null(Map.Route("home", "nowhere"));
        Assert.Null(Map.Route("nowhere", "home"));
        Assert.Null(Map.Get("nowhere"));
    }

    [Fact]
    public void 길의_걸음은_앞_화면에서_이어진다()
    {
        foreach (var from in Map.Screens)
            foreach (var to in Map.Screens)
            {
                var route = Map.Route(from.Id, to.Id);
                if (route is null || route.Count == 0) continue;
                Assert.Equal(from.Id, route[0].From);
                Assert.Equal(to.Id, route[^1].To);
                for (int i = 1; i < route.Count; i++) Assert.Equal(route[i - 1].To, route[i].From);
            }
    }
}

/// <summary>화면 지도 자료가 잘못됐을 때: 어느 파일의 무엇이 문제인지 사람이 읽을 말로 알려 준다.</summary>
public sealed class AtlasErrorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-atlas-" + Guid.NewGuid().ToString("N"));

    private const string Zone = """
        zone_name = "시험 구역"

        [[screens]]
        id = "a"
        name = "첫 화면"
        need = [{ file = "a.png", at = [10, 20] }]

        [screens.links]
        b = [100, 200]

        [[screens]]
        id = "b"
        name = "둘째 화면"
        layer = "popup"
        need = [{ file = "b.png", at = [30, 40] }]
        back = { key = 4, to = "a" }
        """;

    public AtlasErrorTests()
    {
        Write("one.toml", Zone);
        Picture("a.png");
        Picture("b.png");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private void Write(string name, string text)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, name), text);
    }

    private void Picture(string name)
    {
        Directory.CreateDirectory(Path.Combine(_dir, "ref"));
        File.WriteAllBytes(Path.Combine(_dir, "ref", name), Paint.Png(Paint.Noise(20, 10, seed: name[0])));
    }

    private string Error() => Assert.Throws<GameDataException>(() => Atlas.Load(_dir)).Message;

    [Fact]
    public void 멀쩡한_지도는_읽힌다()
    {
        var atlas = Atlas.Load(_dir);
        // 팝업이 먼저
        Assert.Equal(["b", "a"], atlas.Screens.Select(s => s.Id));
        Assert.Equal(("one", "시험 구역"), (atlas.Get("a")!.Zone, atlas.Get("a")!.ZoneName));
        Assert.Equal(["tap:100,200>b"], atlas.Route("a", "b")!.Select(s => s.ToString()));
        Assert.Equal(["key:4>a"], atlas.Route("b", "a")!.Select(s => s.ToString()));
    }

    [Fact]
    public void 폴더가_없으면_알려_준다()
    {
        Assert.Contains("atlas", Assert.Throws<GameDataException>(() => Atlas.Load(Path.Combine(_dir, "none"))).Message);
    }

    [Fact]
    public void 같은_id_가_두_번_있으면_어느_파일들인지_알려_준다()
    {
        Write("two.toml", Zone.Replace("id = \"b\"", "id = \"c\"").Replace("b = [100, 200]", "c = [100, 200]"));
        string message = Error();
        Assert.Contains("'a'", message);
        Assert.Contains("atlas/one.toml", message);
        Assert.Contains("atlas/two.toml", message);
    }

    [Fact]
    public void 지도에_없는_화면을_가리키면_알려_준다()
    {
        Write("one.toml", Zone.Replace("to = \"a\"", "to = \"z\""));
        string message = Error();
        Assert.Contains("'b'", message);
        Assert.Contains("'z'", message);
    }

    [Fact]
    public void 조각_파일이_없으면_알려_준다()
    {
        File.Delete(Path.Combine(_dir, "ref", "b.png"));
        Assert.Contains("atlas/ref/b.png", Error());
    }

    [Fact]
    public void need_가_없는_화면은_알려_준다()
    {
        Write("one.toml", Zone.Replace("need = [{ file = \"a.png\", at = [10, 20] }]", "need = []"));
        string message = Error();
        Assert.Contains("'a'", message);
        Assert.Contains("need", message);
    }

    [Fact]
    public void 나가는_법에_누를_자리도_키도_없으면_알려_준다()
    {
        Write("one.toml", Zone.Replace("back = { key = 4, to = \"a\" }", "back = { to = \"a\" }"));
        Assert.Contains("tap", Error());
    }

    [Fact]
    public void 모르는_layer_는_되는_것을_알려_준다()
    {
        Write("one.toml", Zone.Replace("layer = \"popup\"", "layer = \"window\""));
        Assert.Contains("popup", Error());
    }
}
