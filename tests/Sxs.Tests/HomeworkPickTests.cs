using Sxs.Core.Homework;
using Sxs.Core.Run;
using Xunit;

namespace Sxs.Tests;

/// <summary>「대신 하기」 카드의 고르기 · 전체 선택: 확인한 숙제만 · 고른 것과 사는 목록이 같음 · 전체 선택이 사는 것을 넓히지 않음.</summary>
public sealed class HomeworkPickTests
{
    private static readonly HomeworkTable T = HomeworkTables.Locked;     // 결투장만 고를 수 있는 표
    private static readonly DateTime Now = new(2026, 12, 12, 16, 20, 0);
    private static HomeworkToday Empty => HomeworkTodo.For(null, Now, T.ResetHour);
    private static readonly HomeworkSettings Heavy = HomeworkPlan.ChooseTier(T, new HomeworkSettings(), "heavy");

    private static HomeworkTable AllVerified() => HomeworkTables.AllVerified;

    private static string[] Ids(IEnumerable<BuyRequest> requests) => requests.Select(r => r.Item).ToArray();

    [Fact]
    public void 줄은_대신_하는_흐름이_있는_숙제만_표_순서대로_확인_전은_못_고른다()
    {
        var picks = HomeworkAutoViews.Picks(T, Heavy, Empty);
        Assert.Equal(["realm_iron", "realm_gold", "realm_monster", "realm_sand", "dungeon_extra", "arena_ticket", "guild_donate"], picks.Rows.Select(r => r.Id));
        Assert.Equal(["arena_ticket"], picks.Rows.Where(r => r.CanPick).Select(r => r.Id));
        Assert.All(picks.Rows.Where(r => !r.CanPick), r => Assert.Equal(("확인 전", false, false), (r.Detail, r.Picked, r.Runs)));
        var arena = picks.Rows.Single(r => r.Id == "arena_ticket");
        Assert.Equal(("결투장 입장권 구매", "115 루나", "5번째까지 · 최대 115 루나 · 이미 산 만큼은 빼고 사요"), (arena.Name, arena.Detail, arena.Tip));
        Assert.Equal((PickAllState.None, 0, 1), (picks.All, picks.Picked, picks.Pickable));
    }

    [Fact]
    public void 전체_선택은_확인한_숙제만_고르고_사는_목록을_넓히지_않는다()
    {
        var all = HomeworkPlan.PickAll(T, Heavy, on: true);
        Assert.Equal(["arena_ticket"], all.AutoBuy!);
        var verified = T.Paid.Where(HomeworkPlan.CanAutoBuy).Select(i => i.Id).ToHashSet();
        Assert.All(HomeworkPlan.AutoRequests(T, all, Empty), r => Assert.Contains(r.Item, verified));
        Assert.Equal([new BuyRequest("arena_ticket", 5)], HomeworkPlan.AutoRequests(T, all, Empty));
        var picks = HomeworkAutoViews.Picks(T, all, Empty);
        Assert.Equal((PickAllState.All, 1, 1), (picks.All, picks.Picked, picks.Pickable));

        // 확인 전 숙제는 하나씩 골라도 · 설정 파일에 적혀 있어도 안 들어간다
        Assert.Equal(["arena_ticket"], HomeworkPlan.SetAutoBuy(T, all, "realm_iron", true).AutoBuy!);
        Assert.Equal(["arena_ticket"], HomeworkPlan.Normalize(T, all with { AutoBuy = ["realm_iron", "guild_donate", "arena_ticket", "bed_cart"] }).AutoBuy!);

        var none = HomeworkPlan.PickAll(T, all, on: false);
        Assert.Empty(none.AutoBuy!);
        Assert.Equal(PickAllState.None, HomeworkAutoViews.Picks(T, none, Empty).All);
    }

    [Fact]
    public void 오늘_한_숙제는_고른_채로_두지만_사지_않고_전체_선택_끔이면_풀린다()
    {
        var s = HomeworkPlan.SetAutoBuy(T, Heavy, "arena_ticket", true);
        var today = HomeworkTodo.Set(T, s, Empty, "arena_ticket", done: true, Now);
        var arena = HomeworkAutoViews.Picks(T, s, today).Rows.Single(r => r.Id == "arena_ticket");
        Assert.Equal((true, true, false, false, "했어요"), (arena.Picked, arena.CanPick, arena.Ready, arena.Runs, arena.Detail));
        Assert.Empty(HomeworkPlan.AutoRequests(T, s, today));
        Assert.Equal(PickAllState.All, HomeworkAutoViews.Picks(T, s, today).All);     // 고른 것은 그대로 (다음 날 다시 삼 — 누를 때 확인은 또 함)
        Assert.Empty(HomeworkPlan.PickAll(T, s, on: false).AutoBuy!);
    }

    [Fact]
    public void 고른_줄의_이번에_함은_사는_목록과_같다()
    {
        var t = AllVerified();
        var heavy = HomeworkPlan.ChooseTier(t, new HomeworkSettings(), "heavy");
        // 길드 끔 · 사석 광굴 0번 · 철석 광굴은 오늘 함
        var s = HomeworkPlan.PickAll(t, HomeworkPlan.SetGuild(t, heavy, false), on: true);
        for (int i = 0; i < 6; i++) s = HomeworkPlan.Step(t, s, "realm_sand", -1);
        var today = HomeworkTodo.Set(t, s, HomeworkTodo.For(null, Now, t.ResetHour), "realm_iron", done: true, Now);

        var picks = HomeworkAutoViews.Picks(t, s, today);
        Assert.Equal((PickAllState.All, 7, 7), (picks.All, picks.Picked, picks.Pickable));
        Assert.Equal(Ids(HomeworkPlan.AutoRequests(t, s, today)), picks.Rows.Where(r => r.Runs).Select(r => r.Id));
        Assert.Equal(["realm_gold", "realm_monster", "dungeon_extra", "arena_ticket"], picks.Rows.Where(r => r.Runs).Select(r => r.Id));
        Assert.Equal(["했어요", "620 루나", "620 루나", "횟수 0", "250 루나", "115 루나", "길드 없음"], picks.Rows.Select(r => r.Detail));

        // 하나만 풀면 「일부」
        var some = HomeworkAutoViews.Picks(t, HomeworkPlan.SetAutoBuy(t, s, "realm_gold", false), today);
        Assert.Equal((PickAllState.Some, 6), (some.All, some.Picked));
    }

    [Fact]
    public void 여럿을_골라도_확인_글은_최대_루나가_맨_앞()
    {
        var t = AllVerified();
        var s = HomeworkPlan.PickAll(t, HomeworkPlan.ChooseTier(t, new HomeworkSettings(), "heavy"), on: true);
        var requests = HomeworkPlan.AutoRequests(t, s);
        Assert.Equal(7, requests.Count);
        var snap = new MacroSnapshot(false, false, null, null, "", [], 0, 1) { Kind = MacroKind.Homework };
        var card = HomeworkAutoViews.Build(t, s, snap, canRun: true, requests, last: null, fresh: false);
        Assert.Equal(("confirm", "정말 살까요?"), (card.State, card.Title));
        Assert.StartsWith("최대 3,215 루나 · ", card.Sub);     // 620 × 4 + 250 + 115 + 370
        var ready = HomeworkAutoViews.Build(t, s, snap, canRun: true, null, last: null, fresh: false);
        Assert.Equal("고른 숙제 7개 · 최대 3,215 루나", ready.Title);
    }

    [Fact]
    public void 나중에_확인되는_숙제는_고르지_않은_채로_나온다()
    {
        var picked = HomeworkPlan.PickAll(T, Heavy, on: true);
        var later = HomeworkAutoViews.Picks(AllVerified(), picked, Empty);
        Assert.Equal(["arena_ticket"], later.Rows.Where(r => r.Picked).Select(r => r.Id));
        Assert.Equal((PickAllState.Some, 1, 7), (later.All, later.Picked, later.Pickable));
    }

    /// <summary>지금 앱에 들어 있는 표: 흐름이 있는 숙제는 다 고를 수 있고, 사 본 적 없는 것은 「시험 중」 이라고 말한다.</summary>
    [Fact]
    public void 실제_표는_흐름이_있는_숙제를_다_고를_수_있고_시험_중이라고_알린다()
    {
        var real = HomeworkTableTests.Real;
        var s = HomeworkPlan.PickAll(real, HomeworkPlan.ChooseTier(real, new HomeworkSettings(), "heavy"), on: true);
        var picks = HomeworkAutoViews.Picks(real, s, Empty);
        Assert.Equal((PickAllState.All, 7, 7), (picks.All, picks.Picked, picks.Pickable));
        Assert.Equal(["arena_ticket"], picks.Rows.Where(r => !r.Detail.StartsWith("시험 중 · ", StringComparison.Ordinal)).Select(r => r.Id));
        Assert.Contains("지켜봐 주세요", picks.Rows[0].Tip);

        var snap = new MacroSnapshot(false, false, null, null, "", [], 0, 1) { Kind = MacroKind.Homework };
        AutoCardView Confirm(HomeworkSettings h) => HomeworkAutoViews.Build(real, h, snap, canRun: true, HomeworkPlan.AutoRequests(real, h), last: null, fresh: false);
        Assert.Contains("시험 중인 숙제", Confirm(s).Sub);
        Assert.DoesNotContain("시험 중", Confirm(HomeworkPlan.SetAutoBuy(real, HomeworkPlan.PickAll(real, s, on: false), "arena_ticket", true)).Sub);
    }
}
