using Sxs.Core.Run;

namespace Sxs.Tests;

public class MiniViewTests
{
    private static MacroSnapshot Snap(bool running, bool stopAsked = false, MacroKind kind = MacroKind.Dungeon, int runs = 1, params string[] lines) =>
        new(running, stopAsked, null, null, "", lines, lines.Length, runs) { Kind = kind };

    private static DungeonView View(ViewTone tone, string title, string sub = "", string breakValue = "-") => new(tone, "", title, sub, "27", "1:23:12", "", breakValue);

    [Fact]
    public void 도는_중() =>
        Assert.Equal(new MiniView(ViewTone.Run, false, "매칭 기다리는 중", "27바퀴 · 1:23:12", Stop: true, CanPress: true),
            MiniViews.Of(Snap(true), View(ViewTone.Run, "매칭 기다리는 중"), "해신궁 유적 · 어려움", ready: false));

    [Fact]
    public void 쉬는_중() =>
        Assert.Equal("03:11 뒤에 이어서 해요 · 27바퀴", MiniViews.Of(Snap(true), View(ViewTone.Break, "쉬는 중", breakValue: "03:11"), "", ready: false).Sub);

    [Fact]
    public void 멈추는_중에는_못_누른다()
    {
        foreach (var kind in new[] { MacroKind.Dungeon, MacroKind.Homework })
        {
            var view = MiniViews.Of(Snap(true, stopAsked: true, kind), View(ViewTone.Run, "매칭 기다리는 중"), "", ready: true);
            Assert.Equal((ViewTone.Warn, true, false), (view.Tone, view.Stop, view.CanPress));
        }
    }

    [Fact]
    public void 숙제_사는_중()
    {
        var view = MiniViews.Of(Snap(true, false, MacroKind.Homework, 1, "12-17 12:15:37  길드 기부 · 길드로 가요"), View(ViewTone.Stop, DungeonViews.ReadyTitle), "", ready: false);
        Assert.Equal((true, "숙제 사는 중이에요", "길드 기부 · 길드로 가요", "멈추기"), (view.Homework, view.Title, view.Sub, view.Action));
    }

    [Fact]
    public void 멈춰_있을_때()
    {
        var ready = View(ViewTone.Stop, DungeonViews.ReadyTitle, DungeonViews.ReadySub);
        Assert.Equal(("멈춰 있어요", "해신궁 유적 · 어려움", "던전 시작하기", true), Show(MiniViews.Of(Snap(false, runs: 0), ready, "해신궁 유적 · 어려움", ready: true)));
        Assert.False(MiniViews.Of(Snap(false, runs: 0), ready, "", ready: false).CanPress);
        Assert.Equal("27바퀴 · 1:23:12", MiniViews.Of(Snap(false), View(ViewTone.Stop, DungeonViews.EndedTitle, "긴 설명"), "", ready: true).Sub);
        // 못 시작한 까닭은 그대로 보인다
        Assert.Equal("LD플레이어: 꺼져 있어요", MiniViews.Of(Snap(false), View(ViewTone.Warn, "시작하지 못했어요", "LD플레이어: 꺼져 있어요"), "", ready: true).Sub);
        Assert.Equal("숙제 사기가 끝났어요", MiniViews.Of(Snap(false, false, MacroKind.Homework, 1, "12-17 12:00:00  다 샀어요"), ready, "", ready: true).Title);

        static (string, string, string, bool) Show(MiniView v) => (v.Title, v.Sub, v.Action, v.CanPress);
    }
}
