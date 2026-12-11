using Sxs.Core;
using Sxs.Core.Homework;
using Sxs.Core.Run;

namespace Sxs.Tests;

/// <summary>일일 숙제 할 일 목록: 오늘 한 숙제 체크 · 08시에 비움 · 그 횟수까지 · 대신 사기와 묶음. 시각 · 체크는 다 지어낸 것.</summary>
public sealed class HomeworkTodoTests
{
    private static readonly HomeworkTable T = HomeworkTableTests.Real;
    private static readonly HomeworkSettings Free = HomeworkPlan.Normalize(T, new HomeworkSettings());     // 무과금: 2/2/2/2 · 2 · 2 · 3 · 0
    private static readonly DateTime Now = new(2026, 12, 12, 16, 20, 0);
    private static HomeworkToday Empty => HomeworkTodo.For(null, Now, T.ResetHour);

    [Fact]
    public void 루나_안_드는_숙제도_id_가_있고_루나_숙제와_안_겹친다()
    {
        Assert.Equal(10, T.Free.Count);
        Assert.All(T.Free, f => Assert.Matches("^[a-z_]+$", f.Id));
        var ids = T.Paid.Select(p => p.Id).Concat(T.Free.Select(f => f.Id)).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal("침대 · 수레 받기", T.FreeItem("bed_cart")!.Name);
        Assert.True(T.FreeItem("guild_raid")!.Guild);
    }

    [Fact]
    public void 게임_날짜가_바뀌면_체크를_비운다()
    {
        var saved = HomeworkTodo.Set(T, Free, Empty, "bed_cart", true, Now);
        Assert.Equal(new DateOnly(2026, 12, 12), saved.Day);
        // 다음 날 07:59 까지는 같은 게임 날짜 · 08:00 부터 새 날
        Assert.Same(saved, HomeworkTodo.For(saved, new DateTime(2026, 12, 13, 7, 59, 0), T.ResetHour));
        var next = HomeworkTodo.For(saved, new DateTime(2026, 12, 13, 8, 0, 0), T.ResetHour);
        Assert.Equal(new DateOnly(2026, 12, 13), next.Day);
        Assert.Empty(next.Ticks);
        // 자정을 넘겨도 08시 전이면 어제 숙제
        Assert.Equal(new DateOnly(2026, 12, 12), HomeworkTodo.For(null, new DateTime(2026, 12, 13, 1, 0, 0), T.ResetHour).Day);
    }

    [Fact]
    public void 체크하고_풀기()
    {
        var t = HomeworkTodo.Set(T, Free, Empty, "arena_ticket", true, Now);
        var state = HomeworkTodo.State(T, Free, t, "arena_ticket");
        Assert.True(state.Done);
        Assert.Equal(new HomeworkTick("arena_ticket", Now, 2, Auto: false), state.Tick);
        Assert.Equal("했어요 · 16:20", HomeworkTodo.Text(state));
        t = HomeworkTodo.Set(T, Free, t, "arena_ticket", true, Now.AddMinutes(1));     // 다시 눌러도 하나
        Assert.Single(t.Ticks);
        t = HomeworkTodo.Set(T, Free, t, "arena_ticket", false, Now);
        Assert.Empty(t.Ticks);
        Assert.False(HomeworkTodo.State(T, Free, t, "arena_ticket").Done);
        Assert.Equal("", HomeworkTodo.Text(HomeworkTodo.State(T, Free, t, "arena_ticket")));
    }

    [Fact]
    public void 체크는_그_횟수까지_올리면_다시_할_숙제()
    {
        var t = HomeworkTodo.Set(T, Free, Empty, "arena_ticket", true, Now);     // 2번째까지 했다
        var more = HomeworkPlan.Step(T, Free, "arena_ticket", +1);
        var state = HomeworkTodo.State(T, more, t, "arena_ticket");
        Assert.False(state.Done);
        Assert.True(state.IsTodo);
        Assert.Equal("2번째까지 했어요 · 16:20", HomeworkTodo.Text(state));
        Assert.True(HomeworkTodo.State(T, HomeworkPlan.Step(T, Free, "arena_ticket", -1), t, "arena_ticket").Done);    // 내리면 그대로 다 함
        // 남은 루나: 3번째(20)만
        Assert.Equal(825 + 20 - 25, HomeworkTodo.Progress(T, more, t).LeftLuna);
    }

    [Fact]
    public void 오늘_안_하는_줄은_체크_못_하고_셈에서_빠진다()
    {
        // 무과금 길드 도구 = 0번
        Assert.Equal(0, HomeworkTodo.Target(T, Free, "guild_tool"));
        Assert.Same(Empty.Ticks, HomeworkTodo.Set(T, Free, Empty, "guild_tool", true, Now).Ticks);
        // 길드가 없으면 길드 숙제 (루나 · 안 드는 것 다)
        var noGuild = HomeworkPlan.SetGuild(T, Free, false);
        Assert.Equal(0, HomeworkTodo.Target(T, noGuild, "guild_donate"));
        Assert.Equal(0, HomeworkTodo.Target(T, noGuild, "guild_raid"));
        Assert.Equal(1, HomeworkTodo.Target(T, noGuild, "bed_cart"));
        Assert.Equal(0, HomeworkTodo.Target(T, noGuild, "no_such"));
        // 길드가 있을 때 체크해 둔 것은 길드를 끄면 셈에서 빠지고 다시 켜면 돌아온다
        var t = HomeworkTodo.Set(T, Free, Empty, "guild_raid", true, Now);
        Assert.Equal(new TodoProgress(0, 15, 755), HomeworkTodo.Progress(T, noGuild, t));
        Assert.Equal(new TodoProgress(1, 17, 825), HomeworkTodo.Progress(T, Free, t));
    }

    [Fact]
    public void 진행_셈과_남은_루나()
    {
        // 무과금: 루나 숙제 7개(도구 0번 빼고) + 안 드는 숙제 10개
        Assert.Equal(new TodoProgress(0, 17, 825), HomeworkTodo.Progress(T, Free, Empty));
        var t = HomeworkTodo.Set(T, Free, Empty, "arena_ticket", true, Now);
        t = HomeworkTodo.Set(T, Free, t, "realm_iron", true, Now);
        t = HomeworkTodo.Set(T, Free, t, "bed_cart", true, Now);
        Assert.Equal(new TodoProgress(3, 17, 825 - 25 - 120), HomeworkTodo.Progress(T, Free, t));
        foreach (var id in T.Paid.Select(p => p.Id).Concat(T.Free.Select(f => f.Id))) t = HomeworkTodo.Set(T, Free, t, id, true, Now);
        var all = HomeworkTodo.Progress(T, Free, t);
        Assert.True(all.AllDone);
        Assert.Equal(new TodoProgress(17, 17, 0), all);
    }

    [Fact]
    public void 대신_사기는_끝까지_한_숙제만_체크한다()
    {
        var heavy = HomeworkPlan.ChooseTier(T, Free, "heavy");
        var requests = new[] { new BuyRequest("realm_iron", 6), new BuyRequest("arena_ticket", 5), new BuyRequest("guild_donate", 5), new BuyRequest("realm_gold", 6), new BuyRequest("realm_sand", 6) };
        var outcome = new BuyOutcome(
        [
            new ItemOutcome("realm_iron", ItemState.Skipped, 0, 0, "값이 표와 달라요"),
            new ItemOutcome("arena_ticket", ItemState.Done, 2, 35, ""),
            new ItemOutcome("guild_donate", ItemState.Already, 0, 0, ""),
            new ItemOutcome("realm_gold", ItemState.Stopped, 1, 60, "멈춰요"),
            new ItemOutcome("realm_sand", ItemState.Opened, 0, 0, ""),
        ], 95, "멈춰요");
        var t = HomeworkTodo.FromOutcome(Empty, outcome, requests, Now);
        Assert.Equal(["arena_ticket", "guild_donate"], t.Ticks.Select(x => x.Id));
        Assert.All(t.Ticks, x => Assert.True(x.Auto));
        Assert.Equal(5, t.Tick("arena_ticket")!.UpTo);
        var state = HomeworkTodo.State(T, heavy, t, "arena_ticket");
        Assert.True(state.Done);
        Assert.Equal("대신 샀어요 · 16:20", HomeworkTodo.Text(state));

        // 사람이 이미 더 높게 체크해 둔 것은 그대로 · 낮게 체크해 둔 것은 대신 산 것으로 올림
        var mine = HomeworkTodo.Set(T, HomeworkPlan.Step(T, heavy, "arena_ticket", +1), Empty, "arena_ticket", true, Now.AddHours(-1));
        Assert.Equal(new HomeworkTick("arena_ticket", Now.AddHours(-1), 6, false), HomeworkTodo.FromOutcome(mine, outcome, requests, Now).Tick("arena_ticket"));
        var low = HomeworkTodo.Set(T, HomeworkPlan.Step(T, heavy, "arena_ticket", -2), Empty, "arena_ticket", true, Now.AddHours(-1));
        Assert.Equal(new HomeworkTick("arena_ticket", Now, 5, true), HomeworkTodo.FromOutcome(low, outcome, requests, Now).Tick("arena_ticket"));
    }

    [Fact]
    public void 체크한_숙제는_오늘_숙제_하기에서_빠진다()
    {
        var on = HomeworkPlan.SetAutoBuy(T, HomeworkPlan.ChooseTier(T, Free, "heavy"), "arena_ticket", true);
        var t = HomeworkTodo.FromOutcome(Empty, new BuyOutcome([new ItemOutcome("arena_ticket", ItemState.Done, 2, 35, "")], 35, ""), [new BuyRequest("arena_ticket", 5)], Now);
        Assert.Empty(HomeworkPlan.AutoRequests(T, on, t));
        Assert.Equal([new BuyRequest("arena_ticket", 5)], HomeworkPlan.AutoRequests(T, on));     // 기록을 안 주면 그대로

        var snap = new MacroSnapshot(false, false, null, null, "", [], 0, 0) { Kind = MacroKind.Homework };
        var card = HomeworkAutoViews.Build(T, on, snap, true, null, null, false, t);
        Assert.Equal(("none", "켠 숙제를 오늘 다 했어요", false), (card.State, card.Title, card.PrimaryEnabled));
        Assert.Equal("체크를 풀거나 횟수를 올리면 다시 살 수 있어요", card.Sub);

        // 횟수를 올리면 다시 산다 (게임 창의 n 을 보고 남은 것만)
        var more = HomeworkPlan.Step(T, on, "arena_ticket", +1);
        Assert.Equal([new BuyRequest("arena_ticket", 6)], HomeworkPlan.AutoRequests(T, more, t));
        Assert.Equal("ready", HomeworkAutoViews.Build(T, more, snap, true, null, null, false, t).State);
        // 풀어도 다시 산다
        var untick = HomeworkTodo.Set(T, on, t, "arena_ticket", false, Now);
        Assert.Equal("ready", HomeworkAutoViews.Build(T, on, snap, true, null, null, false, untick).State);
    }

    [Fact]
    public void 화면에는_진행과_체크가_보인다()
    {
        var t = HomeworkTodo.Set(T, Free, Empty, "arena_ticket", true, Now);
        t = HomeworkTodo.Set(T, Free, t, "mail_vault", true, Now);
        var v = HomeworkViews.Build(T, Free, t);
        Assert.Equal("오늘 2/17 했어요 · 무과금 · 하루 825 루나", v.HeaderSub);
        Assert.Equal(new TodoProgress(2, 17, 800), v.Progress);
        Assert.Equal("하루 825 루나 · 남은 것 800 루나", v.Left);
        Assert.Equal(["0/4 · 480 루나", "0/1 · 250 루나", "1/1 · 25 루나", "0/1 · 70 루나", "1/10"], v.Breakdown.Select(b => b.Text));
        Assert.Equal(HomeworkViews.FreeGroup, v.Breakdown[^1].Name);
        var arena = v.Groups.SelectMany(g => g.Rows).Single(r => r.Id == "arena_ticket");
        Assert.Equal((true, true, "했어요 · 16:20"), (arena.Todo, arena.Done, arena.DoneText));
        var tool = v.Groups.SelectMany(g => g.Rows).Single(r => r.Id == "guild_tool");
        Assert.False(tool.Todo);
        var mail = v.Free.Single(f => f.Id == "mail_vault");
        Assert.Equal((true, true, "했어요 · 16:20"), (mail.Todo, mail.Done, mail.DoneText));

        foreach (var id in T.Paid.Select(p => p.Id).Concat(T.Free.Select(f => f.Id))) t = HomeworkTodo.Set(T, Free, t, id, true, Now);
        var done = HomeworkViews.Build(T, Free, t);
        Assert.Equal("오늘 숙제를 다 했어요 · 무과금 · 하루 825 루나", done.HeaderSub);
        Assert.Equal("하루 825 루나 · 남은 루나 없음", done.Left);
        // 기록을 안 주면 예전 모습 그대로
        Assert.Equal("무과금 · 하루 825 루나", HomeworkViews.Build(T, Free).HeaderSub);
        Assert.Null(HomeworkViews.Build(T, Free).Progress);
    }

    [Fact]
    public void 파일에_적고_다시_읽는다_깨졌거나_다른_날이면_빈_것()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sxs-todo-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, HomeworkTodo.FileName);
        try
        {
            Assert.Empty(HomeworkTodo.Load(path, Now, T.ResetHour).Ticks);       // 없으면 빈 것
            var t = HomeworkTodo.FromOutcome(HomeworkTodo.Set(T, Free, Empty, "bed_cart", true, Now),
                new BuyOutcome([new ItemOutcome("arena_ticket", ItemState.Done, 2, 25, "")], 25, ""), [new BuyRequest("arena_ticket", 2)], Now);
            HomeworkTodo.Save(path, t);
            Assert.Contains("\"upTo\"", File.ReadAllText(path));
            Assert.Contains("\"2026-12-12\"", File.ReadAllText(path));
            var back = HomeworkTodo.Load(path, Now.AddHours(1), T.ResetHour);
            Assert.Equal(t.Day, back.Day);
            Assert.Equal(t.Ticks, back.Ticks);
            Assert.Empty(HomeworkTodo.Load(path, Now.AddDays(1), T.ResetHour).Ticks);    // 다음 날
            File.WriteAllText(path, "{ 깨짐");
            Assert.Empty(HomeworkTodo.Load(path, Now, T.ResetHour).Ticks);
            File.WriteAllText(path, """{"day":"2026-12-12","ticks":[null]}""");
            Assert.Empty(HomeworkTodo.Load(path, Now, T.ResetHour).Ticks);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
