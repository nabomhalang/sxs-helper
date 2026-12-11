using Sxs.Core.Emulators;
using Sxs.Core.Run;
using Sxs.Core.Screens;

namespace Sxs.Tests;

/// <summary>화면 지도 화면에 보일 말 (PowerShell 판 gui.ps1 Set-MapScreen · Show-ProbeOnMap 과 같게).</summary>
public class MapViewTests
{
    private static readonly Atlas Map = Atlas.Load(Path.Combine(Paint.DataDir, "atlas"));
    private static readonly DateTime T = new(2026, 12, 11, 9, 0, 0);

    private static RunStatus Status(string state, string screen = "") => new(state, screen, 3, 8, true, null, T, T);

    private static ScreenCheckResult Checked(string title = "", string sub = "") => new(ProbeResult.Ok, title, sub, []);

    [Fact]
    public void 도는_중엔_매크로가_본_화면을_보여_준다()
    {
        var notice = Map.Get("notice")!;
        Assert.Equal(new MapCard(notice.Name, MapViews.ZoneText(notice), "notice"), MapViews.Running(Status("unknown", "notice"), Map));
        Assert.Equal(new MapCard("저택", MapViews.DungeonScreen, "home"), MapViews.Running(Status("home"), Map));
        Assert.Equal(new MapCard("던전 목록", MapViews.DungeonScreen, ""), MapViews.Running(Status("list"), Map));
        Assert.Equal("지도에 없는 화면이에요", MapViews.Running(Status("unknown"), Map).Title);
        Assert.Equal("지도에 없는 화면이에요", MapViews.Running(Status("unknown", "gone"), Map).Title);
        Assert.Equal("시작하는 중이에요", MapViews.Running(null, Map).Title);
        Assert.Equal("", MapViews.Running(Status("home"), null).ScreenId);    // 지도를 못 읽었으면 칠할 곳이 없다
    }

    [Fact]
    public void 구역_설명은_화면과_창이_다르다()
    {
        var screen = Map.Screens.First(s => !s.IsPopup);
        var popup = Map.Screens.First(s => s.IsPopup);
        Assert.Equal($"{screen.ZoneName} 구역 화면이에요", MapViews.ZoneText(screen));
        Assert.Equal("화면 위에 뜨는 창이에요 · 닫으면 밑에 있던 화면으로 돌아가요", MapViews.ZoneText(popup));
    }

    [Fact]
    public void 화면_확인_답을_지도_말로_바꾼다()
    {
        Assert.Equal(new MapCard("노트 메뉴", MapViews.DungeonScreen, "note"), MapViews.Checked(Checked("지금 화면: 노트 메뉴") with { State = "note" }, Map));
        var quest = Map.Get("quest_daily")!;
        Assert.Equal(new MapCard(quest.Name, MapViews.ZoneText(quest), "quest_daily"), MapViews.Checked(Checked() with { ScreenId = "quest_daily" }, Map));
        Assert.Equal(new MapCard("지도에 없는 화면이에요", "전투 · 불러오기 화면이거나 아직 이름을 안 붙인 화면이에요"), MapViews.Checked(Checked() with { Unknown = true }, Map));
        // 연결 · 찍기 · 화면 크기 문제는 던전 화면과 같은 말
        var size = new ScreenCheckResult(ProbeResult.Ok, "화면 크기가 1600 x 900 이에요", "게임 화면이 …", []);
        Assert.Equal(new MapCard(size.Title, size.Sub), MapViews.Checked(size, Map));
        var busy = new ScreenCheckResult(ProbeResult.Busy, "다른 매크로가 돌고 있어요", "그게 멈춘 뒤에 다시 확인해 주세요", []);
        Assert.Equal(new MapCard(busy.Title, busy.Sub), MapViews.Checked(busy, Map));
    }

    [Fact]
    public void 아는_화면은_구역마다_많은_구역부터()
    {
        var zones = MapViews.Zones(Map);
        Assert.Equal(Map.Screens.Count, zones.Sum(z => z.Screens.Count));
        Assert.Equal(zones.Select(z => z.Screens.Count).OrderDescending(), zones.Select(z => z.Screens.Count));
        Assert.Equal(zones.Count, zones.Select(z => z.Name).Distinct().Count());
        foreach (var z in zones)
        {
            Assert.All(z.Screens, s => Assert.Equal(z.Name, s.ZoneName));
            // 화면 먼저 · 창은 뒤
            Assert.Equal(z.Screens.OrderBy(s => s.IsPopup).Select(s => s.Id), z.Screens.Select(s => s.Id));
        }
    }
}
