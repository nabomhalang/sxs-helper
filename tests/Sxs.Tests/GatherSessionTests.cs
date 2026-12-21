using Sxs.Core.Emulators;
using Sxs.Core.Gather;
using Sxs.Core.Maps;
using Sxs.Core.Run;
using Xunit;
using FakeGame = Sxs.Tests.GatherRunnerTests.FakeGame;

namespace Sxs.Tests;

/// <summary>자동 채집 한 판(점검 → 지금 화면 확인 → 돌기) · 창의 카드 글 · 손잡이. 게임은 지어낸 것.</summary>
public sealed class GatherSessionTests
{
    private sealed class Held : IDisposable
    {
        public void Dispose()
        {
        }
    }

    private static readonly GatherTarget Potato = new(GatherKind.Rare, "Potato", 60, 100);

    private static (GatherRequest Request, List<string> Log) Request(FakeGame game, IReadOnlyList<GatherTarget> spots, bool press = true)
    {
        var log = new List<string>();
        var request = new GatherRequest
        {
            Kingdom = game.Kingdom,
            Spots = spots,
            Room = new Dictionary<GatherKind, int> { [GatherKind.Rare] = 20, [GatherKind.Epic] = 10 },
            WorldMark = game.Mark,
            WorldMark2 = game.Mark2,
            WorldMark3 = game.Mark3,
            InviteMark = game.InviteMark,
            Sprites = FakeGame.Sprites,
            Emulator = game,
            TakeLock = () => new Held(),
            Reader = game,
            Clock = new VirtualClock(new DateTime(2026, 12, 19, 9, 0, 0)),
            Random = new SystemRandom(1),
            Say = log.Add,
            Press = press,
        };
        return (request, log);
    }

    [Fact]
    public async Task 맵_탐색_화면에서_시작하면_캐릭터에서_가까운_자리부터_돌며_캔다()
    {
        var far = new GatherTarget(GatherKind.Rare, "Potato", 70, 104);
        var game = new FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (72, 106)) { RefuseFirst = false };
        game.Nodes[(60, 100)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        var (request, log) = Request(game, [Potato, far]);
        var run = await GatherSession.RunAsync(request);
        Assert.True(run.Start == GatherStart.Ran && run.Result is { End: GatherEnd.Done, Got.Count: 2 }, string.Join("\n", log));
        Assert.Equal([far, Potato], run.Result!.Got.Select(g => g.Spot));                 // 캐릭터 (72, 106) 에서 가까운 (70, 104) 부터
        Assert.Contains("맵 탐색 화면이에요 · 캐릭터 자리 (72, 106)", log);
        Assert.Contains("숲의 나라 · 감자 2곳을 돌아요", log);
        Assert.Equal("다 돌았어요 — 캔 것: 감자 8개 · 들른 자리 2곳 · 빈 자리 0곳", log[^1]);
    }

    [Fact]
    public async Task 초대_창이_뜬_채로_시작해도_사라진_뒤에_돈다()
    {
        var game = new FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { RefuseFirst = false, InviteAtShot = 1, InviteShots = 4 };
        game.Nodes[(60, 100)] = ("감자", 4);
        var (request, log) = Request(game, [Potato]);
        var run = await GatherSession.RunAsync(request);
        Assert.True(run.Start == GatherStart.Ran && run.Result is { End: GatherEnd.Done, Got.Count: 1 }, string.Join("\n", log));
        Assert.True(game.InviteSeen >= 1);
        Assert.Equal(0, game.InvitePresses);
        Assert.Contains(log, l => l.Contains("초대 창이 사라졌어요", StringComparison.Ordinal));
        Assert.DoesNotContain(log, l => l.Contains("초대 창의 그림을 못 읽어서", StringComparison.Ordinal));

        // 그림을 못 읽은 판은 그 사실을 먼저 말한다 (조용히 꺼지지 않게)
        game = new FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { RefuseFirst = false };
        game.Nodes[(60, 100)] = ("감자", 4);
        (request, log) = Request(game, [Potato]);
        run = await GatherSession.RunAsync(request with { InviteMark = null });
        Assert.True(run.Start == GatherStart.Ran && run.Result is { End: GatherEnd.Done }, string.Join("\n", log));
        Assert.Contains("초대 창의 그림을 못 읽어서, 초대 창이 떠도 못 알아봐요 — 꼭 지켜보면서 써 주세요", log);
    }

    [Fact]
    public async Task 보기만_하는_판은_아무것도_안_누른다()
    {
        var game = new FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104));
        game.Nodes[(60, 101)] = ("감자", 4);
        var (request, log) = Request(game, [Potato], press: false);
        var run = await GatherSession.RunAsync(request);
        Assert.Equal(GatherStart.Looked, run.Start);
        Assert.Empty(game.Presses);
        Assert.Contains(log, l => l.Contains("(누르지 않음)", StringComparison.Ordinal));
        Assert.StartsWith("보기만 했어요 — ", log[^1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("lone")]
    public async Task 탐색_단추가_하나만_남은_맵_탐색_화면에서도_시작한다(string bubble)
    {
        // 12-21 실제 게임: 탐색 횟수(사과)가 1개라 「탐색 N회」 단추가 없었고, 「맵 탐색 화면을 띄운 뒤 다시 해 주세요」 라며 시작하지 못했다.
        // 말풍선이 그 하나를 덮고 있어도 (얼굴 단추로) 시작한다
        var game = new FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { RefuseFirst = false, Lone = true, Bubble = bubble };
        game.Nodes[(60, 101)] = ("감자", 4);
        var (request, log) = Request(game, [Potato]);
        var run = await GatherSession.RunAsync(request);
        Assert.True(run is { Start: GatherStart.Ran, Result.End: GatherEnd.Done }, $"{run.Start} {run.Why}\n{string.Join("\n", log)}");
        Assert.Contains(log, l => l.StartsWith("맵 탐색 화면이에요", StringComparison.Ordinal));
        Assert.Empty(game.Nodes);
    }

    [Fact]
    public async Task 다른_화면이면_아무것도_안_누르고_시작하지_않는다()
    {
        var game = new FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { Screen = "shop" };
        var (request, log) = Request(game, [Potato]);
        var run = await GatherSession.RunAsync(request);
        Assert.Equal(GatherStart.WrongScreen, run.Start);
        Assert.Null(run.Result);
        Assert.Empty(game.Presses);
        Assert.Equal("게임에서 숲의 나라의 「맵 탐색」 화면을 띄운 뒤 다시 해 주세요 — 지금은 다른 화면이라 아무것도 누르지 않았어요", Assert.Single(log));
        Assert.Equal(log[0], run.Why);

        // 장면 보관함이 있으면 그 화면을 남긴다 (맵 탐색 화면인데 못 알아본 것이면 그 화면이 있어야 까닭을 찾는다) — 카드에 뜨는 글(Why)은 그대로
        string dir = Path.Combine(Path.GetTempPath(), "sxs-gather-start-" + Guid.NewGuid().ToString("N"));
        try
        {
            game = new FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { Screen = "shop" };
            (request, log) = Request(game, [Potato]);
            run = await GatherSession.RunAsync(request with { Shots = new GatherShots(dir, () => new DateTime(2026, 12, 19, 9, 0, 0)) });
            Assert.Equal(GatherStart.WrongScreen, run.Start);
            Assert.Empty(game.Presses);
            Assert.Equal(2, log.Count);
            Assert.Equal(log[0], run.Why);
            Assert.StartsWith("그 화면 1장을 남겼어요 — ", log[1], StringComparison.Ordinal);
            Assert.Equal("20261219-090000-001-start.png", Path.GetFileName(Assert.Single(Directory.GetFiles(dir))));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task 게임이_다른_나라에_있으면_시작하지_않는다()
    {
        var game = new FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { Place = "바위의 나라 3" };
        game.Nodes[(60, 101)] = ("감자", 4);
        var (request, log) = Request(game, [Potato]);
        var run = await GatherSession.RunAsync(request);
        Assert.Equal(GatherStart.WrongKingdom, run.Start);
        Assert.Empty(game.Presses);
        Assert.Contains("게임은 지금 바위의 나라에 있는 것 같아요. 지도에서 고른 나라는 숲의 나라예요", log[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task 나라_이름을_못_읽었으면_그대로_간다()
    {
        // 큰 지도가 그 나라와 맞는지는 도는 몸통이 다시 본다
        var game = new FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { Place = "", RefuseFirst = false };
        game.Nodes[(60, 101)] = ("감자", 4);
        var (request, log) = Request(game, [Potato]);
        var run = await GatherSession.RunAsync(request);
        Assert.True(run is { Start: GatherStart.Ran, Result.Got.Count: 1 }, string.Join("\n", log));
    }

    [Fact]
    public async Task 큰_지도를_띄워_둔_채로도_시작한다()
    {
        var game = new FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { Screen = "map", RefuseFirst = false };
        var cell = game.Kingdom.Cell((57, 104))!.Value;
        game.MapOffset = (cell.X - 22, cell.Y - 39);
        game.Nodes[(60, 101)] = ("감자", 4);
        var (request, log) = Request(game, [Potato]);
        var run = await GatherSession.RunAsync(request);
        Assert.True(run is { Start: GatherStart.Ran, Result.Got.Count: 1 }, string.Join("\n", log));
        Assert.Contains("숲의 나라의 큰 지도예요", log);
        Assert.DoesNotContain(game.Presses, p => p.StartsWith("world:tap:7", StringComparison.Ordinal));        // 미니맵은 안 눌렀다
    }

    [Fact]
    public async Task 시작_전_확인에서_걸리면_에뮬레이터에_아무것도_안_보낸다()
    {
        var kingdom = GatherRunnerTests.Kingdom((60, 100));
        async Task<(GatherRun Run, FakeGame Game, List<string> Log)> Run(Func<GatherRequest, GatherRequest> change, Action<FakeGame>? set = null)
        {
            var game = new FakeGame(kingdom, hero: (57, 104));
            set?.Invoke(game);
            var (request, log) = Request(game, [Potato]);
            return (await GatherSession.RunAsync(change(request)), game, log);
        }

        var none = await Run(r => r with { Spots = [] });
        Assert.Equal((GatherStart.Nothing, 0), (none.Run.Start, none.Game.Shots));
        var noMark = await Run(r => r with { WorldMark = null, MarkProblem = "파일이 없어요" });
        Assert.Equal((GatherStart.BadData, 0), (noMark.Run.Start, noMark.Game.Shots));
        Assert.EndsWith("— 파일이 없어요", noMark.Log[0], StringComparison.Ordinal);
        // 감자 그림을 못 읽었으면 (흰 빛만 보고 누르게 되므로) 시작하지 않는다 — 파란 빛을 보는 두두베리만이면 그림 없이도 돈다
        var noSprite = await Run(r => r with { Sprites = NodeSprite.None, SpriteProblem = "폴더를 못 읽어요" });
        Assert.Equal((GatherStart.BadData, 0), (noSprite.Run.Start, noSprite.Game.Shots));
        Assert.Equal("감자을(를) 알아보는 그림이 없어서 시작하지 않아요 — 폴더를 못 읽어요", noSprite.Log[0]);
        var berryOnly = await Run(r => r with { Sprites = NodeSprite.None, Spots = [new GatherTarget(GatherKind.Epic, "Rounberry", 60, 100)] });
        Assert.Equal(GatherStart.Ran, berryOnly.Run.Start);
        var noOrigin = await Run(r => r with { Kingdom = r.Kingdom with { Origin = null } });
        Assert.Equal((GatherStart.BadData, 0), (noOrigin.Run.Start, noOrigin.Game.Shots));
        var noReader = await Run(r => r with { Reader = null, ReaderProblem = "한국어 글자 읽기가 없어요" });
        Assert.Equal((GatherStart.NoReader, 0), (noReader.Run.Start, noReader.Game.Shots));
        Assert.EndsWith("(한국어 글자 읽기가 없어요)", noReader.Log[0], StringComparison.Ordinal);
        var busy = await Run(r => r with { TakeLock = () => null });
        Assert.Equal((GatherStart.Busy, 0), (busy.Run.Start, busy.Game.Shots));
        var off = await Run(r => r, game => game.Off = true);
        Assert.Equal((GatherStart.NotReady, 0), (off.Run.Start, off.Game.Shots));
        Assert.All(new[] { none, noMark, noOrigin, noReader, busy, off }, x => Assert.Empty(x.Game.Presses));
    }

    [Fact]
    public void 화면의_글에서_다른_나라를_알아본다()
    {
        var forest = GatherRunnerTests.Kingdom();
        Assert.Null(GatherNames.OtherKingdom(["숲의 나라 16 (25, 125)", "숲의나라16(25,12기"], forest));
        Assert.Null(GatherNames.OtherKingdom(["", "16 (25, 125)"], forest));                                   // 못 읽음 → 모름
        Assert.Null(GatherNames.OtherKingdom(["바위의 나라 3 (1, 2)", "숲의 나라 3 (1, 2)"], forest));          // 한 번이라도 이 나라로 읽혔으면 이 나라
        Assert.Equal("바위의 나라", GatherNames.OtherKingdom(["바위의 나라 3 (1, 2)", "바위의나라3"], forest));
        Assert.Equal("하파디", GatherNames.OtherKingdom(["하파디 7 (40, 2)"], forest));
        Assert.Null(GatherNames.OtherKingdom(["하파디 7 (40, 2)"], forest with { Id = 19 }));
    }

    // ───── 창의 카드 ─────

    private static GatherKingdom Shown()
    {
        var layer = new GatherLayer(GatherKind.Rare, "Potato", null, 240, 420, 20, [], [], []);
        return new GatherKingdom(11, "Verdantglade", 100, 100, new char[100 * 100], new short[100 * 100], ["Verdantglade I", "Verdantglade II"],
            [layer with { Spots = [new GatherSpot(10, 10, 0), new GatherSpot(20, 10, 0), new GatherSpot(50, 50, 1)] },
             layer with { Kind = GatherKind.Epic, Name = "Rounberry", Daily = 10, Spots = [new GatherSpot(14, 12, 1), new GatherSpot(40, 40, 0)] },
             layer with { Kind = GatherKind.Legendary, Name = "Bird Egg", Daily = 5, Spots = [new GatherSpot(60, 60, 0)] },
             layer with { Kind = GatherKind.Refined, Name = "Refined Ore", Daily = 4, Spots = [new GatherSpot(30, 30, 0)] },
             layer with { Kind = GatherKind.Gem, Name = "Mine", Daily = 5, Spots = [new GatherSpot(13, 12, 0)] }]) { Origin = (0, 0) };
    }

    private static MacroSnapshot Snap(bool running = false, MacroKind kind = MacroKind.Gather, bool stop = false, params string[] lines) =>
        new(running, stop, null, null, "", lines, lines.Length, 1) { Kind = kind };

    [Fact]
    public void 지도에_켜_둔_식재료만_캘_자리로_센다()
    {
        var kingdom = Shown();
        var all = GatherAutoViews.Spots(kingdom, _ => true, -1);
        // 알아볼 수 있는 것만 캔다: 감자(그림) · 두두베리(파란 빛) · 새알(보랏빛) — 광석 · 보석은 화면에서 본 적이 없어서 안 캔다
        Assert.Equal(["Potato (10, 89)", "Potato (20, 89)", "Potato (50, 49)", "Rounberry (14, 87)", "Rounberry (40, 59)", "Bird Egg (60, 39)"], all.Select(s => $"{s.Item} ({s.X}, {s.Y})"));
        Assert.Equal(["Potato (50, 49)", "Rounberry (14, 87)"], GatherAutoViews.Spots(kingdom, _ => true, 1).Select(s => $"{s.Item} ({s.X}, {s.Y})"));
        // 켜 둔 것만: 감자만 켜면 감자만 · 두두베리만 켜면 두두베리만 · 새알만 켜면 새알만 · 못 캐는 것만 켜면 없음
        Assert.Equal(["Potato", "Potato", "Potato"], GatherAutoViews.Spots(kingdom, kind => kind == GatherKind.Rare, -1).Select(s => s.Item));
        Assert.Equal(["Rounberry", "Rounberry"], GatherAutoViews.Spots(kingdom, kind => kind == GatherKind.Epic, -1).Select(s => s.Item));
        Assert.Equal(["Bird Egg"], GatherAutoViews.Spots(kingdom, kind => kind == GatherKind.Legendary, -1).Select(s => s.Item));
        Assert.Empty(GatherAutoViews.Spots(kingdom, kind => kind is GatherKind.Refined or GatherKind.Gem, -1));
        Assert.Empty(GatherAutoViews.Spots(kingdom with { Origin = null }, _ => true, -1));
        Assert.Equal("감자 3곳 · 두두베리 2곳 · 새알 1곳", GatherAutoViews.Count(all));
        var room = GatherAutoViews.Room(kingdom, all);
        Assert.Equal((20, 10, 5, 3), (room[GatherKind.Rare], room[GatherKind.Epic], room[GatherKind.Legendary], room.Count));
        Assert.Equal(("감자 · 두두베리 · 새알", ""), (GatherAutoViews.Now(kingdom), GatherAutoViews.Later(kingdom)));
        // 그림이 없는 희귀 재료는 아직이다 (화면에서 아직 못 본 나라의 콩)
        var far = kingdom with { Layers = [.. kingdom.Layers.Select(l => l.Kind == GatherKind.Rare ? l with { Name = "Beans" } : l)] };
        Assert.DoesNotContain(GatherAutoViews.Spots(far, _ => true, -1), s => s.Kind == GatherKind.Rare);
        Assert.Equal(("두두베리 · 새알", "콩"), (GatherAutoViews.Now(far), GatherAutoViews.Later(far)));
        // 바위의 나라의 선인장 열매 · 안개의 나라의 아쿠아 댄서는 그림이 있다
        foreach (string known in new[] { "Prickle Pear", "Aqua Dancer" })
        {
            var other = kingdom with { Layers = [.. kingdom.Layers.Select(l => l.Kind == GatherKind.Rare ? l with { Name = known } : l)] };
            Assert.Equal(3, GatherAutoViews.Spots(other, _ => true, -1).Count(s => s.Item == known));
        }
    }

    [Fact]
    public void 카드는_고른_자리_확인_캐는_중_결과를_차례로_보인다()
    {
        var kingdom = Shown();
        var spots = GatherAutoViews.Spots(kingdom, _ => true, -1);
        GatherCard Card(MacroSnapshot? snap = null, bool canRun = true, bool confirming = false, GatherLast? last = null, bool fresh = false, IReadOnlyList<GatherTarget>? picked = null, string area = "") =>
            GatherAutoViews.Build(kingdom, picked ?? spots, area, snap ?? Snap(), canRun, confirming, last, fresh);

        var ready = Card();
        Assert.Equal(("ready", "숲의 나라 · 6곳을 돌아요", "감자 3곳 · 두두베리 2곳 · 새알 1곳 — 지도에 켜 둔 자리만 돌아요 (아직 안 캐는 것: 광석 · 보석)", "시작하기", true), (ready.State, ready.Title, ready.Sub, ready.Primary, ready.PrimaryEnabled));
        Assert.Equal("숲의 나라 1 · 4곳을 돌아요", Card(picked: GatherAutoViews.Spots(kingdom, _ => true, 0), area: "숲의 나라 1").Title);
        var none = Card(picked: []);
        Assert.Equal(("none", "캘 자리가 없어요", false, "지금은 감자 · 두두베리 · 새알만 캐요 — 아래 재료에서 켜 주세요 (아직 안 캐는 것: 광석 · 보석)"), (none.State, none.Title, none.PrimaryEnabled, none.Sub));
        Assert.Equal("off", Card(canRun: false).State);

        var confirm = Card(confirming: true);
        Assert.Equal(("confirm", "채집 시작", true, true, ViewTone.Warn), (confirm.State, confirm.Primary, confirm.PrimaryEnabled, confirm.ShowCancel, confirm.Tone));
        Assert.Contains("숲의 나라의 「맵 탐색」 화면", confirm.Sub, StringComparison.Ordinal);

        var running = Card(Snap(running: true, lines: "12-19 09:00:01    재료 누르기 (421,804 · 75ms)"), confirming: true);
        Assert.Equal(("running", "멈추기", true, true, "재료 누르기 (421,804 · 75ms)"), (running.State, running.Primary, running.PrimaryStop, running.PrimaryEnabled, running.Sub));
        var stopping = Card(Snap(running: true, stop: true));
        Assert.Equal(("stopping", true, false), (stopping.State, stopping.PrimaryStop, stopping.PrimaryEnabled));
        // 던전 · 숙제가 도는 중이면 못 켠다
        Assert.Equal(("blocked", false, "던전 매크로가 멈춘 뒤에 할 수 있어요"), (Card(Snap(running: true, kind: MacroKind.Dungeon)).State, Card(Snap(running: true, kind: MacroKind.Dungeon)).PrimaryEnabled, Card(Snap(running: true, kind: MacroKind.Dungeon)).Sub));
        Assert.Equal("숙제 사기가 끝난 뒤에 할 수 있어요", Card(Snap(running: true, kind: MacroKind.Homework)).Sub);

        // 결과: 끝난 뒤로 고른 것을 안 바꿨을 때만
        var got = new GatherResult(GatherEnd.Done, "", [new GatherGot(spots[0], "감자", 4), new GatherGot(spots[0], "감자", 4), new GatherGot(spots[1], "두두베리", 2)], 5, 2);
        var at = new DateTime(2026, 12, 19, 9, 30, 0);
        var done = Card(last: new GatherLast(new GatherRun(GatherStart.Ran, got), "", at), fresh: true);
        Assert.Equal(("done", "끝났어요", "감자 8개 · 두두베리 2개 캤어요", "들른 자리 5곳 · 빈 자리 2곳", true), (done.State, done.Pill, done.Title, done.Sub, done.PrimaryEnabled));
        Assert.Equal("ready", Card(last: new GatherLast(new GatherRun(GatherStart.Ran, got), "", at), fresh: false).State);
        Assert.Equal("캔 것이 없어요", Card(last: new GatherLast(new GatherRun(GatherStart.Ran, got with { Got = [] }), "", at), fresh: true).Title);
        var stopped = Card(last: new GatherLast(new GatherRun(GatherStart.Ran, got with { End = GatherEnd.Stopped }), "", at), fresh: true);
        Assert.Equal(("멈췄어요 · 감자 8개 · 두두베리 2개", ViewTone.Stop), (stopped.Title, stopped.Tone));
        var lost = Card(last: new GatherLast(new GatherRun(GatherStart.Ran, got with { End = GatherEnd.Lost, Why = "캐는 중에 다른 화면이 나와서 멈춰요" }), "", at), fresh: true);
        Assert.Equal(("확인이 필요해요", "중간에 멈췄어요 · 감자 8개 · 두두베리 2개", "캐는 중에 다른 화면이 나와서 멈춰요", ViewTone.Warn), (lost.Pill, lost.Title, lost.Sub, lost.Tone));
        var refused = Card(last: new GatherLast(new GatherRun(GatherStart.WrongScreen, null, "게임에서 숲의 나라의 「맵 탐색」 화면을 띄운 뒤 다시 해 주세요"), "", at), fresh: true);
        Assert.Equal(("시작하지 못했어요", "게임에서 숲의 나라의 「맵 탐색」 화면을 띄운 뒤 다시 해 주세요", true), (refused.Title, refused.Sub, refused.PrimaryEnabled));
        var looked = Card(last: new GatherLast(new GatherRun(GatherStart.Looked, got with { End = GatherEnd.LookOnly, Why = "보기만 하는 판이라 여기까지예요 (다음 = 미니맵을 눌러 큰 지도 열기)", Got = [] }, ""), "", at), fresh: true);
        Assert.Equal(("보기만 했어요", "보기만 하는 판이라 여기까지예요 (다음 = 미니맵을 눌러 큰 지도 열기)"), (looked.Title, looked.Sub));
        var crashed = Card(last: new GatherLast(null, "InvalidOperationException: 뜻밖의 일", at), fresh: true);
        Assert.Equal(("자동 채집이 멈췄어요", "InvalidOperationException: 뜻밖의 일", ViewTone.Warn), (crashed.Title, crashed.Sub, crashed.Tone));
        // 확인이 결과보다 먼저
        Assert.Equal("confirm", Card(confirming: true, last: new GatherLast(new GatherRun(GatherStart.Ran, got), "", at), fresh: true).State);
    }

    // ───── 손잡이 ─────

    [Fact]
    public async Task 손잡이는_자동_채집을_돌리고_결과를_들고_있는다()
    {
        var kingdom = Shown();
        var spots = GatherAutoViews.Spots(kingdom, _ => true, -1);
        using var go = new ManualResetEventSlim();
        var host = new MacroHost(gather: (r, ct) => Task.FromResult(DemoGather.Dig(r, () => go.Wait(ct))));
        Assert.True(host.CanRunGather);
        GatherRequest Build(MacroHooks hooks) => new()
        {
            Kingdom = kingdom,
            Spots = spots,
            Room = GatherAutoViews.Room(kingdom, spots),
            Emulator = new FakeGame(GatherRunnerTests.Kingdom(), (1, 1)),
            TakeLock = () => new Held(),
            Clock = new SystemClock(),
            Random = new SystemRandom(1),
            Say = message => hooks.Log.Line(new DateTime(2026, 12, 19, 9, 0, 0), message),
            StopRequested = hooks.StopRequested,
        };
        Assert.True(host.StartGather(Build));
        Assert.False(host.StartGather(Build));                       // 한 번에 하나만
        Assert.False(host.Start(_ => throw new InvalidOperationException("던전은 안 켜져야 해요")));
        SpinWait.SpinUntil(() => host.Snapshot().Lines.Count >= 2, TimeSpan.FromSeconds(5));
        var during = host.Snapshot();
        Assert.Equal((true, MacroKind.Gather), (during.Running, during.Kind));
        Assert.Null(during.Gather);
        Assert.Equal("재료 캐는 중이에요", MiniViews.Of(during, new DungeonView(ViewTone.Stop, "멈춰 있어요", DungeonViews.ReadyTitle, "", "0", "0초", "", ""), "", ready: false).Title);
        go.Set();
        await host.Idle;
        var after = host.Snapshot();
        Assert.Equal((false, MacroKind.Gather, GatherStart.Ran, 2), (after.Running, after.Kind, after.Gather!.Start, after.Gather.Result!.Got.Count));
        Assert.EndsWith("다 돌았어요 — 캔 것: 두두베리 4개 · 들른 자리 3곳 · 빈 자리 1곳", after.Lines[^1], StringComparison.Ordinal);

        // 돌리는 길을 안 넘겨받은 손잡이는 못 켠다 · 뜻밖의 오류는 까닭으로 남는다
        var plain = new MacroHost();
        Assert.False(plain.CanRunGather);
        Assert.False(plain.StartGather(Build));
        var broken = new MacroHost(gather: (_, _) => throw new InvalidOperationException("뜻밖의 일"));
        Assert.True(broken.StartGather(Build));
        await broken.Idle;
        Assert.Equal(("InvalidOperationException: 뜻밖의 일", false), (broken.Snapshot().Problem, broken.Snapshot().Running));
        Assert.Null(broken.Snapshot().Gather);
    }
}
