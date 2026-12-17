using Sxs.Core.Homework;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>구매 · 기부 · 임대 창의 글 → 숫자. 시험 글은 다 지어낸 것 (실제 화면 · 실제 산 횟수는 안 씀).</summary>
public class ShopTextTests
{
    [Theory]
    [InlineData("오늘 한정 구매: 4/20", 4, 20)]
    [InlineData("오 늘 한 정 구 매 . 3 / 8", 3, 8)]
    [InlineData("오늘한정구매;0/2", 0, 2)]
    [InlineData("오늘한정구매7/20", 7, 20)]
    [InlineData("매일 기부 횟수: 0/5", 0, 5)]
    [InlineData("구매：４／２０", 4, 20)]
    [InlineData("오늘 한정 구매: 20/20", 20, 20)]
    public void 한정_구매_줄을_읽는다(string text, int done, int limit) =>
        Assert.Equal(new ShopCount(done, limit), ShopText.Count(text));

    [Theory]
    [InlineData("")]
    [InlineData("4/20")]                       // 이름표가 안 읽힘
    [InlineData("오늘 한정 구매·4/20")]         // 이름표 뒤가 숫자로 헷갈릴 수 있는 글자
    [InlineData("오늘 한정 구매: l4/20")]       // 「1」 이 「l」 로 — 4 로 읽으면 더 사게 됨
    [InlineData("오늘 한정 구매: 4/20 1")]      // 숫자가 더 붙음
    [InlineData("오늘 한정 구매: 21/20")]       // n > N
    [InlineData("오늘 한정 구매: 4/0")]
    [InlineData("오늘 한정 구매: 4|20")]
    [InlineData("오늘 한정 구매: 4/20 오늘 한정 구매: 3/20")]
    [InlineData("오늘 한정 구매: 104/200")]
    public void 이상한_한정_구매_줄은_못_읽음(string text) => Assert.Null(ShopText.Count(text));

    [Theory]
    [InlineData("150", 150)]
    [InlineData(" 1 5 0 ", 150)]
    [InlineData("1,080", 1080)]
    [InlineData("30", 30)]
    [InlineData("99999", 99999)]
    public void 알약_값을_읽는다(string text, int value) => Assert.Equal(value, ShopText.Amount(text));

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("050")]
    [InlineData(">250")]       // 루나 그림 끝이 기호로 읽힘
    [InlineData("(2250")]      // 루나 그림이 「(2」 로 — 이런 일이 있어서 범위에서 그림을 뺀다
    [InlineData("15O")]
    [InlineData("100000")]
    [InlineData("1,08")]
    [InlineData("250 루나")]
    [InlineData("+150")]
    [InlineData("150 150")]
    public void 숫자만이_아니면_못_읽음(string text) => Assert.Null(ShopText.Amount(text));

    [Theory]
    [InlineData("일일 보상 수령 횟수: 2/2", 2)]
    [InlineData("수령횟수:4/2", 4)]
    [InlineData("횟수 0/2", 0)]
    public void 던전_받을_횟수를_읽는다(string text, int value) => Assert.Equal(value, ShopText.Reward(text));

    [Theory]
    [InlineData("")]
    [InlineData("오늘 보상 수령 횟수 사용 완료")]
    [InlineData("4/2")]
    [InlineData("수령 횟수: 4/3")]
    [InlineData("수령 횟수: 14/2")]
    [InlineData("수령 횟수: 4/2 4/2")]
    [InlineData("수령 횟수: 4/21")]
    public void 이상한_받을_횟수는_못_읽음(string text) => Assert.Null(ShopText.Reward(text));

    [Theory]
    [InlineData("무료 기부", true)]
    [InlineData("무료기부", true)]
    [InlineData("기부", false)]
    [InlineData("무료 기부 20", false)]
    [InlineData("", false)]
    public void 무료_단추(string text, bool free) => Assert.Equal(free, ShopText.Free(text));

    [Theory]
    [InlineData("20루나", 20)]
    [InlineData("50 루나", 50)]
    [InlineData("100루나(으)로", 100)]
    public void 확인_창의_루나를_읽는다(string text, int value) => Assert.Equal(value, ShopText.Luna(text));

    [Theory]
    [InlineData("")]
    [InlineData("루나")]
    [InlineData("20루나로 추가로 기부 1회")]    // 다른 숫자가 같이 읽힘
    [InlineData("20루나 30루나")]
    [InlineData("020루나")]
    public void 이상한_확인_창_글은_못_읽음(string text) => Assert.Null(ShopText.Luna(text));

    [Theory]
    [InlineData("추가로 1일 22시간 57분 57초 사용 가능", 1, 22, 57, 57)]
    [InlineData("2일 01시간 31분", 2, 1, 31, 0)]
    [InlineData("22시간", 0, 22, 0, 0)]
    [InlineData("1일22시간57분57초", 1, 22, 57, 57)]
    public void 남은_시간을_읽는다(string text, int d, int h, int m, int s) =>
        Assert.Equal(new TimeSpan(d, h, m, s), ShopText.Left(text));

    [Theory]
    [InlineData("57분 57초")]          // 「시간」 이 없음
    [InlineData("1일 25시간")]
    [InlineData("1일 22시간 61분")]
    [InlineData("1일 22시간 57분 57초 3")]
    [InlineData("")]
    public void 이상한_남은_시간은_못_읽음(string text) => Assert.Null(ShopText.Left(text));

    [Fact]
    public void 둘_이상_같게_읽혀야_그_값()
    {
        Assert.Equal(150, ShopText.Agree<int>([150, 150, null]));
        Assert.Equal(150, ShopText.Agree<int>([150, 150, 150]));
        Assert.Null(ShopText.Agree<int>([150, null, null]));     // 하나만 읽힘
        Assert.Null(ShopText.Agree<int>([150, 160, 150]));       // 서로 다름
        Assert.Null(ShopText.Agree<int>([]));
    }

    [Fact]
    public void 적어도_되는_글자만_남긴다()
    {
        Assert.Equal("오늘한정구매:4/20", ShopText.Safe("오늘 한정 구매: 4/20"));
        Assert.Equal("·····4/20", ShopText.Safe("Alice 4/20"));
        Assert.Equal("··.3/8", ShopText.Safe("김철.3/8"));
    }
}

public sealed class ShopLayoutTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sxs-shop-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void 들어_있는_자리_파일을_읽는다()
    {
        var l = ShopLayouts.Load(Paint.DataDir);
        Assert.Equal(["buy", "dungeon_buy", "dungeon_room", "donate", "donate_confirm", "tool"], l.Dialogs.Select(d => d.Id));
        Assert.Equal(["count", "price"], l.Dialog("buy")!.Read.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(ShopInk.Light, l.Dialog("buy")!.Field("price")!.Ink);
        Assert.NotNull(l.Dialog("donate")!.Field("free"));
        Assert.Equal(ShopInk.Gold, l.Dialog("tool")!.Field("left")!.Ink);
        Assert.Equal(ShopInk.Orange, l.Dialog("donate_confirm")!.Field("luna")!.Ink);
        Assert.Null(l.Dialog("없음"));
    }

    private string Write(string toml)
    {
        File.WriteAllText(Path.Combine(_dir, ShopLayouts.FileName), toml);
        return _dir;
    }

    [Theory]
    [InlineData("[[dialog]]\nid = \"a\"\nwhat = { area = [0, 0, 10, 10], ink = \"dark\" }", "모르는 칸")]
    [InlineData("[[dialog]]\nid = \"a\"\ncount = { area = [890, 0, 20, 10], ink = \"dark\" }", "화면 밖")]
    [InlineData("[[dialog]]\nid = \"a\"\ncount = { area = [0, 0, 0, 10], ink = \"dark\" }", "화면 밖")]
    [InlineData("[[dialog]]\nid = \"a\"\ncount = { area = [0, 0, 10, 10], ink = \"red\" }", "ink")]
    [InlineData("[[dialog]]\nid = \"a\"\ncount = { area = [0, 0, 10], ink = \"dark\" }", "area")]
    [InlineData("[[dialog]]\nid = \"a\"\ncount = { area = [0, 0, 10, 10], ink = \"dark\" }\n[[dialog]]\nid = \"a\"\nprice = { area = [0, 0, 10, 10], ink = \"light\" }", "두 번")]
    [InlineData("[[dialog]]\nid = \"a\"", "하나도")]
    [InlineData("", "창이 하나도")]
    public void 틀린_칸은_어디가_틀렸는지_알린다(string toml, string says)
    {
        var e = Assert.Throws<GameDataException>(() => ShopLayouts.Load(Write(toml)));
        Assert.Contains(says, e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void 글자_색마다_검은_글자_흰_바탕으로()
    {
        // 한 줄 여덟 점: 진한 글자 · 밝은 회색 바탕 · 노란 단추 · 흰 숫자 · 어두운 알약 · 금색 글자 · 중간 회색 · 주황 글자
        // (노란 단추는 금색도 주황도 아님 · 금색과 주황은 서로 안 겹침)
        byte[] rgb = [40, 40, 40, 232, 232, 232, 230, 230, 90, 250, 250, 250, 30, 30, 30, 158, 162, 38, 120, 120, 120, 226, 127, 63];
        var frame = new Picture(8, 1, rgb);
        var all = new Area(0, 0, 8, 1);
        Assert.Equal(new byte[] { 0, 255, 255, 255, 0, 255, 127, 255 }, ShopLayouts.Gray(frame, all, ShopInk.Dark));
        Assert.Equal(new byte[] { 255, 9, 255, 0, 255, 255, 255, 255 }, ShopLayouts.Gray(frame, all, ShopInk.Light));
        Assert.Equal(new byte[] { 255, 255, 255, 255, 255, 0, 255, 255 }, ShopLayouts.Gray(frame, all, ShopInk.Gold));
        Assert.Equal(new byte[] { 255, 255, 255, 255, 255, 255, 255, 0 }, ShopLayouts.Gray(frame, all, ShopInk.Orange));
    }

    [Fact]
    public void 화면_밖은_흰색()
    {
        var frame = new Picture(1, 1, [0, 0, 0]);
        Assert.Equal(new byte[] { 0, 255, 255, 255 }, ShopLayouts.Gray(frame, new Area(0, 0, 2, 2), ShopInk.Dark));
    }
}

public class ShopReadingTests
{
    /// <summary>칸(범위)마다 정해 둔 글을 돌려주는 가짜 글자 읽기.</summary>
    private sealed class Fake(Dictionary<Area, string[]> texts) : IShopTextReader
    {
        public string Problem => "";

        public IReadOnlyList<string> Read(Picture frame, ShopField field) => texts.GetValueOrDefault(field.Area) ?? ["", "", ""];
    }

    private static readonly Picture Frame = new(1, 1, [0, 0, 0]);
    private static readonly ShopLayouts L = ShopLayouts.Load(Paint.DataDir);

    private static ShopRead Read(string dialog, Dictionary<string, string[]> byField)
    {
        var d = L.Dialog(dialog)!;
        return ShopReading.Read(Frame, d, new Fake(byField.ToDictionary(kv => d.Field(kv.Key)!.Area, kv => kv.Value)));
    }

    [Fact]
    public void 구매_창()
    {
        var r = Read("buy", new() { ["count"] = ["오늘한정구매.4/20", "오늘한정구매:4/20", "오늘한정구매:4/20"], ["price"] = ["150", "150", "150"] });
        Assert.Equal(new ShopCount(4, 20), r.Count);
        Assert.Equal(150, r.Price);
        Assert.Equal("count=4/20 price=150", r.Describe(L.Dialog("buy")!));
    }

    [Fact]
    public void 배율마다_다르게_읽히면_못_읽음()
    {
        var r = Read("buy", new() { ["count"] = ["오늘한정구매:4/20", "오늘한정구매:14/20", ""], ["price"] = ["150", "", ""] });
        Assert.Null(r.Count);
        Assert.Null(r.Price);
        Assert.Equal("count=? price=?", r.Describe(L.Dialog("buy")!));
    }

    [Fact]
    public void 첫_기부는_무료()
    {
        var r = Read("donate", new() { ["count"] = ["매일기부횟수:0/5", "매일기부횟수:0/5", ""], ["free"] = ["무료기부", "무료 기부", ""] });
        Assert.Equal(new ShopCount(0, 5), r.Count);
        Assert.Equal(0, r.Price);
    }

    [Fact]
    public void 기부_알약_값()
    {
        var r = Read("donate", new() { ["count"] = ["매일기부횟수:3/5", "매일기부횟수:3/5", ""], ["price"] = ["100", "100", "100"], ["free"] = ["기부", "기부", ""] });
        Assert.Equal(100, r.Price);
    }

    [Fact]
    public void 무료와_알약이_둘_다_읽히면_못_읽음()
    {
        var r = Read("donate", new() { ["price"] = ["20", "20", "20"], ["free"] = ["무료기부", "무료기부", ""] });
        Assert.Null(r.Price);
    }

    [Fact]
    public void 확인_창과_도구()
    {
        Assert.Equal(50, Read("donate_confirm", new() { ["luna"] = ["50루나", "50루나", "50루나"] }).Luna);
        var tool = Read("tool", new() { ["left"] = ["1일22시간57분57초", "1일22시간57분57초", ""], ["price"] = ["450", "450", "450"] });
        Assert.Equal(new TimeSpan(1, 22, 57, 57), tool.Left);
        Assert.Equal(450, tool.Price);
        Assert.Equal("price=450 left=1d22:57:57", tool.Describe(L.Dialog("tool")!));
    }

    [Fact]
    public void 다른_창_자리를_읽으면_못_읽음()
    {
        // 구매 창 자리에 아무것도 없을 때 (다른 창이 떠 있음)
        var r = Read("buy", new() { ["count"] = ["·40·", "·40·", "·40·"] });
        Assert.Null(r.Count);
        Assert.Null(r.Price);
    }
}
