using Sxs.Core;
using Sxs.Core.Gather;
using Sxs.Core.Maps;
using Xunit;

namespace Sxs.Tests;

/// <summary>여러 나라 이어서 채집: 고른 것 적고 읽기 · 들를 나라 · 차례.</summary>
public sealed class GatherRouteTests
{
    private static readonly GatherAtlas Atlas = GatherAtlas.Parse(DemoGather.Data());

    private static int[] Ids(IEnumerable<GatherStop> stops) => [.. stops.Select(s => s.Kingdom.Id)];
    private static IReadOnlyList<GatherStop> Stops(string text) => GatherRoutes.Stops(Atlas, GatherRoutes.Read(text));

    [Theory]
    [InlineData("13:legendary; 11:legendary,epic;99:rare;12:;11:없는것", "11:epic,legendary;13:legendary")]
    [InlineData("11:refined,gem,rare", "11:rare")]          // 광석 · 보석은 대신 안 캔다
    [InlineData("11:Legendary;11:rare", "11:rare,legendary")]
    [InlineData("헛글;:;11;;12:2", "")]                      // 등급은 이름으로만 (숫자는 아니다)
    [InlineData("", "")]                                    // 다 끔은 처음 값과 다르다
    [InlineData(null, GatherRoutes.Default)]
    public void 고른_것을_읽고_적는다(string? text, string saved) => Assert.Equal(saved, GatherRoutes.Save(GatherRoutes.Read(text)));

    [Fact]
    public void 처음에는_세_나라의_가장_귀한_것만()
    {
        var stops = Stops(GatherRoutes.Default);
        Assert.Equal([11, 12, 13], Ids(stops));
        Assert.All(stops, s =>
        {
            Assert.NotEmpty(s.Spots);
            Assert.All(s.Spots, t => Assert.Equal(GatherKind.Legendary, t.Kind));
            Assert.Equal([GatherKind.Legendary], s.Room.Keys);
            Assert.True(s.Room[GatherKind.Legendary] > 0);
        });
    }

    [Fact]
    public void 아무것도_안_고른_나라는_안_간다()
    {
        Assert.Equal([11, 13], Ids(Stops("13:epic;11:rare;12:")));
        Assert.Empty(Stops(""));
    }

    [Fact]
    public void 자료에_없는_나라는_건너뛴다() =>
        Assert.Equal([11], Ids(GatherRoutes.Stops(new GatherAtlas([.. Atlas.Kingdoms.Where(k => k.Id == 11)]), GatherRoutes.Read(null))));

    [Fact]
    public void 지금_있는_나라부터_돈다()
    {
        var all = Stops(GatherRoutes.Default);
        Assert.Equal([13, 11, 12], Ids(GatherRoutes.From(all, 13)));
        Assert.Equal([12, 11, 13], Ids(GatherRoutes.From(all, 12)));
        Assert.Equal([11, 12, 13], Ids(GatherRoutes.From(all, 11)));
        Assert.Equal([11, 12, 13], Ids(GatherRoutes.From(all, null)));
        Assert.Equal([11, 13], Ids(GatherRoutes.From(Stops("11:legendary;13:legendary"), 12)));        // 지금 나라를 안 골랐으면 원래 차례
    }

    [Fact]
    public void 걸리는_시간은_자리_하나에_10초_남짓()
    {
        Assert.Equal(10, GatherRoutes.Minutes(51));        // 540.6초 → 올림
        Assert.Equal(1, GatherRoutes.Minutes(1));
        Assert.Equal(0, GatherRoutes.Minutes(0));
    }
}
