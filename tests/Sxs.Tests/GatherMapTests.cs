using Sxs.Core.Maps;
using Xunit;

namespace Sxs.Tests;

public sealed class GatherMapTests
{
    [Theory]
    [InlineData(null, "#map=11&show=refined")]
    [InlineData(14, "#map=14&show=refined")]
    [InlineData(0, "#map=11&show=refined")]
    [InlineData(-3, "#map=11&show=refined")]
    [InlineData(99999, "#map=11&show=refined")]
    public void 마지막에_보던_왕국부터_연다(int? kingdom, string fragment)
    {
        var page = GatherMap.Page(kingdom);
        Assert.Equal(fragment, page.Fragment);
        Assert.True(GatherMap.IsMap(page));
        Assert.Equal(MapLink.Stay, GatherMap.Decide(page));
    }

    [Theory]
    [InlineData("https://www.purrwikimania.com/gathering-map#map=14&show=refined", 14)]
    [InlineData("https://www.purrwikimania.com/gathering-map#show=refined&map=21", 21)]
    [InlineData("https://www.purrwikimania.com/ja/gathering-map#map=12", 12)]
    [InlineData("https://www.purrwikimania.com/gathering-map", null)]
    [InlineData("https://www.purrwikimania.com/gathering-map#minimap=14", null)]
    [InlineData("https://www.purrwikimania.com/gathering-map#map=1234", null)]
    [InlineData("https://www.purrwikimania.com/blog#map=14", null)]
    [InlineData("https://example.com/gathering-map#map=14", null)]
    public void 주소에서_왕국을_읽는다(string at, int? kingdom) => Assert.Equal(kingdom, GatherMap.Kingdom(new Uri(at)));

    [Theory]
    [InlineData("https://www.purrwikimania.com/blog/4v4", MapLink.Stay)]
    [InlineData("https://purrwikimania.com/", MapLink.Stay)]
    [InlineData("about:blank", MapLink.Stay)]
    [InlineData("http://www.purrwikimania.com/", MapLink.Browser)]
    [InlineData("https://purrwikimania.com.evil.example/", MapLink.Browser)]
    [InlineData("https://notpurrwikimania.com/", MapLink.Browser)]
    [InlineData("https://accounts.google.com/o/oauth2", MapLink.Browser)]
    [InlineData("file:///C:/Windows/System32/calc.exe", MapLink.Block)]
    [InlineData("ms-settings:privacy", MapLink.Block)]
    [InlineData("javascript:alert(1)", MapLink.Block)]
    public void 지도_사이트만_앱_안에서_연다(string to, MapLink want) => Assert.Equal(want, GatherMap.Decide(new Uri(to)));

    [Theory]
    [InlineData("7 1 65 756 469", true)]
    [InlineData("7 1 -2788 756 469", false)]     // 지도를 지나 아래 표까지 굴러감
    [InlineData("0 0 0 756 469", false)]
    [InlineData("?", false)]
    public void 점검은_지도_자리가_보일_때만_통과(string answer, bool ok) => Assert.Equal(ok, GatherMap.ProbeOk(answer));

    [Fact]
    public void 웹_화면이_없거나_못_불러오면_할_수_있는_것을_알린다()
    {
        Assert.False(MapWebViews.Note(MapWebState.Ready).Cover);
        Assert.Contains("새로 고침", MapWebViews.Note(MapWebState.Failed).Sub);
        Assert.Contains("브라우저로 열기", MapWebViews.Note(MapWebState.Missing).Sub);
        Assert.True(MapWebViews.Note(MapWebState.Idle).Cover);
    }

    [Theory]
    [InlineData("complete https://www.purrwikimania.com/gathering-map#map=12&show=refined", true)]
    [InlineData("\"interactive https://www.purrwikimania.com/gathering-map\"", true)]
    [InlineData("loading https://www.purrwikimania.com/gathering-map", false)]
    [InlineData("seen https://www.purrwikimania.com/gathering-map", false)]       // 새로 고침 전의 옛 쪽
    [InlineData("complete about:blank", false)]
    [InlineData("complete https://example.com/", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void 글이_왔는지_쪽에_물어본다(string? answer, bool landed) => Assert.Equal(landed, MapWait.Landed(answer) is not null);

    [Fact]
    public void 소식이_없으면_한_번_더_부르고_그래도_없으면_그만둔다()
    {
        var wait = new MapWait();
        var steps = new List<MapWaitStep>();
        for (int ms = 0; ms <= 25_000; ms += 500) steps.Add(wait.Next(TimeSpan.FromMilliseconds(ms), null));
        Assert.Equal(1, steps.Count(s => s == MapWaitStep.Again));
        Assert.Equal(20, steps.IndexOf(MapWaitStep.Again));
        Assert.Equal(MapWaitStep.GiveUp, steps[^1]);
        Assert.Equal(1, steps.Count(s => s == MapWaitStep.GiveUp));
    }

    [Fact]
    public void 다시_부른_뒤에_와도_보여_준다()
    {
        var wait = new MapWait();
        Assert.Equal(MapWaitStep.Again, wait.Next(MapWait.Retry, "complete about:blank"));
        Assert.Equal(MapWaitStep.Arrived, wait.Next(MapWait.Retry + MapWait.Every, "interactive https://www.purrwikimania.com/gathering-map"));
    }
}
