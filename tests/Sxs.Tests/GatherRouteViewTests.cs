using Sxs.Core.Gather;
using Sxs.Core.Maps;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Xunit;
using static Sxs.Tests.GatherRunnerTests;

namespace Sxs.Tests;

/// <summary>「이어서 돌기」 카드의 글 · 작은 창 · 손잡이 (지어낸 지도).</summary>
public sealed class GatherRouteViewTests
{
    private static readonly GatherAtlas Atlas = GatherAtlas.Parse(DemoGather.Data());
    private static readonly DateTime At = new(2026, 12, 23, 9, 0, 0);

    private static IReadOnlyList<GatherStop> Stops(string? picks = null) => GatherRoutes.Stops(Atlas, GatherRoutes.Read(picks));

    private static MacroSnapshot Snap(bool running = false, bool stop = false, MacroKind kind = MacroKind.Gather, GatherTripStep? step = null, params string[] lines) =>
        new(running, stop, null, null, "", lines, lines.Length, 1) { Kind = kind, Step = step };

    private static GatherCard Card(IReadOnlyList<GatherStop>? stops = null, MacroSnapshot? snap = null, bool canRun = true, bool confirming = false, GatherLast? last = null, bool fresh = false) =>
        GatherAutoViews.BuildRoute(stops ?? Stops(), snap ?? Snap(), canRun, confirming, last, fresh, At);

    private static GatherLeg Leg(GatherStop stop, int visited, string note = "", int unread = 0, params (string Item, int Count)[] got) =>
        new(stop.Kingdom, stop.Spots.Count, visited == 0 ? [] : [new GatherRun(GatherStart.Ran, new GatherResult(note.Length > 0 ? GatherEnd.Lost : GatherEnd.Done, "", [.. got.Select(g => new GatherGot(stop.Spots[0], g.Item, g.Count))], visited, 0, unread))], note);

    private static GatherCard Ended(TripEnd end, string why, params GatherLeg[] legs) =>
        Card(last: new GatherLast(null, "", At) { Trip = new GatherTripRun(end, legs, why) }, fresh: true);

    [Fact]
    public void 고른_나라와_걸리는_시간을_보인다()
    {
        var ready = Card();
        Assert.Equal(("ready", "세 나라 · 36곳을 이어서 돌아요", "시작하기", true, false), (ready.State, ready.Title, ready.Primary, ready.PrimaryEnabled, ready.ShowCancel));
        Assert.Equal("7분쯤 걸려요 (나라 옮기는 시간은 빼고) — 새알 12곳 · 오아시스의 별 12곳 · 문어 12곳", ready.Sub);
        Assert.Equal("두 나라 · 24곳을 이어서 돌아요", Card(Stops("11:legendary;13:legendary")).Title);
        Assert.Equal("바위의 나라 · 34곳을 돌아요", Card(Stops("12:epic,legendary")).Title);       // 하나면 「이어서」 가 아니다
        Assert.Equal("off", Card(canRun: false).State);

        var none = Card([]);
        Assert.Equal(("none", "캘 재료를 골라 주세요", "위에서 재료를 하나 이상 켜면 시작할 수 있어요", false), (none.State, none.Title, none.Sub, none.PrimaryEnabled));
        Assert.Equal(("blocked", false, "던전 매크로가 멈춘 뒤에 할 수 있어요"), (Card(snap: Snap(running: true, kind: MacroKind.Dungeon)).State, Card(snap: Snap(running: true, kind: MacroKind.Dungeon)).PrimaryEnabled, Card(snap: Snap(running: true, kind: MacroKind.Dungeon)).Sub));

        var confirm = Card(confirming: true);
        Assert.Equal(("confirm", "채집 시작", true, ViewTone.Warn), (confirm.State, confirm.Primary, confirm.ShowCancel, confirm.Tone));
        Assert.Contains("「맵 탐색」 화면", confirm.Sub, StringComparison.Ordinal);
        Assert.Contains("차원문", confirm.Sub, StringComparison.Ordinal);       // 스스로 옮기며 누르는 것을 미리 말한다
    }

    [Fact]
    public void 도는_중에는_어느_나라인지_보인다()
    {
        var rock = Atlas.Kingdoms.Single(k => k.Id == 12);
        var running = Card(snap: Snap(running: true, step: new GatherTripStep(2, 3, rock), lines: "12-23 09:00:01    재료 누르기 (421,804 · 75ms)"));
        Assert.Equal(("running", ViewTone.Run, "바위의 나라 · 2 / 3", "재료 누르기 (421,804 · 75ms)", "멈추기", true), (running.State, running.Tone, running.Title, running.Sub, running.Primary, running.PrimaryStop));
        Assert.Equal(("stopping", false), (Card(snap: Snap(running: true, stop: true)).State, Card(snap: Snap(running: true, stop: true)).PrimaryEnabled));

        // 작은 창에도 몇 번째 나라인지
        var mini = MiniViews.Of(Snap(running: true, step: new GatherTripStep(2, 3, rock), lines: "12-23 09:00:01    재료 누르기"), new DungeonView(ViewTone.Stop, "멈춰 있어요", DungeonViews.ReadyTitle, "", "0", "0초", "", ""), "", ready: false, At);
        Assert.Equal((ViewTone.Run, "바위의 나라 · 2 / 3", "재료 누르기", true), (mini.Tone, mini.Title, mini.Sub, mini.Stop));

        // 다른 고르기(이 나라만)로 바꿔 봐도 도는 모습은 같다
        Assert.Equal("바위의 나라 · 2 / 3", GatherAutoViews.Build(rock, [], "", Snap(running: true, step: new GatherTripStep(2, 3, rock)), true, false, null, false, At).Title);
    }

    [Theory]
    [InlineData(160, "2분 40초 남음")]
    [InlineData(60, "1분 0초 남음")]
    [InlineData(59.2, "1분 0초 남음")]
    [InlineData(8, "8초 남음")]
    [InlineData(-3, "0초 남음")]
    public void 손으로_옮기기를_기다리면_남은_시간을_보인다(double left, string text)
    {
        var rock = Atlas.Kingdoms.Single(k => k.Id == 12);
        var snap = Snap(running: true, step: new GatherTripStep(2, 3, rock, At.AddSeconds(left)), lines: "12-23 09:00:01  기다려요");
        var card = Card(snap: snap);
        Assert.Equal(("running", ViewTone.Warn, "바위의 나라로 옮겨 주세요", true), (card.State, card.Tone, card.Title, card.PrimaryStop));
        Assert.Equal("옮기면 저절로 이어서 해요 · " + text, card.Sub);
        var mini = MiniViews.Of(snap, new DungeonView(ViewTone.Stop, "멈춰 있어요", DungeonViews.ReadyTitle, "", "0", "0초", "", ""), "", ready: false, At);
        Assert.Equal((ViewTone.Warn, card.Title, card.Sub, true, true), (mini.Tone, mini.Title, mini.Sub, mini.Stop, mini.CanPress));
    }

    [Fact]
    public void 다_돌면_캔_것과_나라마다_들른_자리를_보인다()
    {
        var (forest, rock, mist) = (Stops()[0], Stops()[1], Stops()[2]);
        var done = Ended(TripEnd.Done, "", Leg(forest, 12), Leg(rock, 12, got: ("오아시스의 별", 2)), Leg(mist, 12, got: [("문어", 1), ("문어", 2)]));
        Assert.Equal(("done", ViewTone.Stop, "문어 3개 · 오아시스의 별 2개 캤어요", "숲 12/12곳 · 바위 12/12곳 · 안개 12/12곳", true), (done.State, done.Tone, done.Title, done.Sub, done.PrimaryEnabled));
        Assert.Equal("캔 것이 없어요", Ended(TripEnd.Done, "", Leg(forest, 12)).Title);
        Assert.Equal("캔 것을 읽지 못했어요", Ended(TripEnd.Done, "", Leg(forest, 12, unread: 1)).Title);

        // 다 돌았지만 한 나라를 두고 온 것은 티가 나야 한다
        var partly = Ended(TripEnd.Done, "", Leg(forest, 12), Leg(rock, 5, "중간에 멈췄어요 — 다른 화면이 나왔어요", got: ("오아시스의 별", 1)), Leg(mist, 12));
        Assert.Equal((ViewTone.Warn, "오아시스의 별 1개 캤어요"), (partly.Tone, partly.Title));
        Assert.Equal("숲 12/12곳 · 바위 5/12곳 · 안개 12/12곳 · 바위의 나라: 중간에 멈췄어요 — 다른 화면이 나왔어요", partly.Sub);
        Assert.Equal("done", partly.State);
    }

    [Fact]
    public void 한_등급을_그만한_까닭과_못_돈_나라를_숨기지_않는다()
    {
        var (forest, rock, mist) = (Stops()[0], Stops()[1], Stops()[2]);
        // 한도가 차서 일찍 끝난 나라: 「끝났어요 · 숲 1/12곳」 만 보이면 까닭을 알 수 없다
        var full = Leg(forest, 1);
        full = full with { Runs = [full.Runs[0] with { Result = full.Runs[0].Result! with { Why = "새알: 오늘은 더 못 캔대요" } }] };
        var done = Ended(TripEnd.Done, "", full, Leg(rock, 12));
        Assert.Equal((ViewTone.Stop, "숲 1/12곳 · 바위 12/12곳 · 숲의 나라: 새알: 오늘은 더 못 캔대요"), (done.Tone, done.Sub));

        // 가기는 했는데 하나도 못 돈 나라도 「못 간 나라」 다 (「못 감」 과 같게)
        var blind = Leg(rock, 0) with { Runs = [new GatherRun(GatherStart.NoCapture, null, "화면을 못 찍어요")] };
        Assert.StartsWith("바위 · 안개는 못 갔어요 — ", Ended(TripEnd.Lost, "화면을 못 찍어요", Leg(forest, 12), blind, Leg(mist, 0)).Sub, StringComparison.Ordinal);

        // 두 번 멈춘 나라가 있으면 기록에 「다 돌았어요」 라고 하지 않는다
        string line = GatherAutoViews.EndLine(new GatherTripRun(TripEnd.Done, [Leg(forest, 12), Leg(rock, 5, "중간에 멈췄어요 — 다른 화면")], ""));
        Assert.DoesNotContain("다 돌았어요", line, StringComparison.Ordinal);
        Assert.Contains("바위의 나라: 중간에 멈췄어요 — 다른 화면", line, StringComparison.Ordinal);
    }

    [Fact]
    public void 중간에_멈추면_못_간_나라와_까닭을_보인다()
    {
        var (forest, rock, mist) = (Stops()[0], Stops()[1], Stops()[2]);
        var lost = Ended(TripEnd.Lost, "3분 동안 바위의 나라로 안 옮겨져서 멈춰요", Leg(forest, 12, got: ("새알", 2)), Leg(rock, 0), Leg(mist, 0));
        Assert.Equal((ViewTone.Warn, "확인이 필요해요", "중간에 멈췄어요 · 새알 2개"), (lost.Tone, lost.Pill, lost.Title));
        Assert.Equal("바위 · 안개는 못 갔어요 — 3분 동안 바위의 나라로 안 옮겨져서 멈춰요", lost.Sub);
        Assert.StartsWith("숲은 못 갔어요 — ", Ended(TripEnd.Lost, "화면", Leg(rock, 12), Leg(forest, 0)).Sub, StringComparison.Ordinal);
        Assert.Equal("까닭", Ended(TripEnd.Lost, "까닭", Leg(forest, 5)).Sub);

        var stopped = Ended(TripEnd.Stopped, "", Leg(forest, 5, got: ("새알", 1)), Leg(rock, 0));
        Assert.Equal((ViewTone.Stop, "멈췄어요 · 새알 1개", "숲 5/12곳 · 바위 못 감"), (stopped.Tone, stopped.Title, stopped.Sub));
        Assert.Equal(("시작하지 못했어요", "까닭"), (Ended(TripEnd.NotStarted, "까닭", Leg(forest, 0)).Title, Ended(TripEnd.NotStarted, "까닭", Leg(forest, 0)).Sub));
        Assert.Equal(("보기만 했어요", "까닭"), (Ended(TripEnd.LookOnly, "까닭", Leg(forest, 0)).Title, Ended(TripEnd.LookOnly, "까닭", Leg(forest, 0)).Sub));
        Assert.Equal(("자동 채집이 멈췄어요", "펑"), (Card(last: new GatherLast(null, "펑", At), fresh: true).Title, Card(last: new GatherLast(null, "펑", At), fresh: true).Sub));
        Assert.Equal("ready", Card(last: new GatherLast(null, "", At) { Trip = new GatherTripRun(TripEnd.Done, [], "") }, fresh: false).State);
    }

    [Fact]
    public async Task 손잡이는_이어서_돌고_걸음과_결과를_들고_있는다()
    {
        using var go = new ManualResetEventSlim();
        var stops = Stops();
        var host = new MacroHost(trip: (r, s, ct) => Task.FromResult(DemoGather.Travel(r, s, () => go.Wait(ct))));
        Assert.True(host.CanRunTrip);
        (GatherRequest, IReadOnlyList<GatherStop>) Build(MacroHooks hooks) => (new GatherRequest
        {
            Kingdom = stops[0].Kingdom,
            Spots = [],
            Room = stops[0].Room,
            Emulator = new FakeGame(GatherRunnerTests.Kingdom(), (1, 1)),
            TakeLock = () => null,
            Clock = new SystemClock(),
            Random = new SystemRandom(1),
            Say = message => hooks.Log.Line(At, message),
            StopRequested = hooks.StopRequested,
        }, stops);
        Assert.True(host.StartGatherTrip(Build));
        Assert.False(host.StartGatherTrip(Build));
        SpinWait.SpinUntil(() => host.Snapshot().Lines.Count >= 3, TimeSpan.FromSeconds(5));
        var during = host.Snapshot();
        Assert.Equal((true, MacroKind.Gather, 2, 3), (during.Running, during.Kind, during.Step!.Index, during.Step.Count));
        go.Set();
        await host.Idle;
        var after = host.Snapshot();
        Assert.Equal((false, TripEnd.Done, 3), (after.Running, after.Trip!.End, after.Trip.Legs.Count));
        Assert.Null(after.Step);
        Assert.StartsWith("고른 나라를 다 돌았어요", after.Lines[^1][(after.Lines[^1].IndexOf("  ", StringComparison.Ordinal) + 2)..], StringComparison.Ordinal);

        Assert.False(new MacroHost().CanRunTrip);
        Assert.False(new MacroHost().StartGatherTrip(Build));
        var broken = new MacroHost(trip: (_, _, _) => throw new InvalidOperationException("뜻밖의 일"));
        Assert.True(broken.StartGatherTrip(Build));
        await broken.Idle;
        Assert.Equal(("InvalidOperationException: 뜻밖의 일", false), (broken.Snapshot().Problem, broken.Snapshot().Running));
        Assert.Null(broken.Snapshot().Trip);
    }

    [Fact]
    public void 재료를_켜고_끄면_적을_글이_바뀐다()
    {
        Assert.Equal("11:legendary;12:epic,legendary;13:legendary", GatherRoutes.Turn(GatherRoutes.Default, 12, GatherKind.Epic, true));
        Assert.Equal("11:legendary;13:legendary", GatherRoutes.Turn(GatherRoutes.Default, 12, GatherKind.Legendary, false));
        Assert.Equal("", GatherRoutes.Turn("13:rare", 13, GatherKind.Rare, false));
        Assert.Equal("13:rare", GatherRoutes.Turn("13:rare", 13, GatherKind.Rare, true));
    }

    [Fact]
    public void 재료_이름은_게임에_뜨는_그대로()
    {
        Assert.Equal(("가시열매", "뾰족가시열매", "오아시스의 별"), (GatherNames.Item("Prickle Pear"), GatherNames.Item("Thorn Pear"), GatherNames.Item("Oasis Star")));
        Assert.True(GatherRunner.SameItem("오아시스의별", "오아시스의 별"));
        Assert.True(GatherNames.Confirmed("Prickle Pear") && GatherNames.Confirmed("Oasis Star"));
    }
}
