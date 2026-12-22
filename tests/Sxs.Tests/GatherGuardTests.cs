using Sxs.Core.Emulators;
using Sxs.Core.Gather;
using Sxs.Core.Maps;
using Sxs.Core.Run;
using Sxs.Core.Vision;
using Xunit;

namespace Sxs.Tests;

/// <summary>
/// 자동 채집이 엉뚱하게 굴지 않는가 — 리뷰에서 나온 것들: 같은 곳을 끝없이 누르기 · 거절당했는데 캔 것으로 세기 · 사라진 재료 자리 누르기 ·
/// 다른 재료를 그 등급으로 세기 · 멈춤을 「다른 화면」 으로 적기 · 그만둔 것을 「다 돌았어요」 로 적기.
/// </summary>
public sealed class GatherGuardTests
{
    /// <summary>지어낸 게임 앞에 서서, 어떤 누르기를 삼키거나(게임에 안 닿게) 찍힌 화면을 늦게 준다.</summary>
    private sealed class Wrap(GatherRunnerTests.FakeGame game) : IEmulator
    {
        public Func<int, int, int, int, bool>? Swallow;
        public int StaleAfterPress;
        public readonly List<string> Sent = [];
        /// <summary>마지막으로 찍은 것이 쓸 수 없는 것(못 찍음 · 크기가 다름)인데 누른 수 — 늘 0 이어야 한다 (낡은 화면을 보고 누른 것).</summary>
        public int PressedBlind;
        private Shot? _last;
        private int _stale;

        public EmulatorKind Kind => game.Kind;
        public string Name => game.Name;
        public string Problem => game.Problem;
        public Task<string?> PrepareAsync(CancellationToken ct = default) => game.PrepareAsync(ct);
        public Task<bool?> IsRunningAsync(CancellationToken ct = default) => game.IsRunningAsync(ct);
        public Task<string?> ShellAsync(string command, int timeoutMs = 20000, CancellationToken ct = default) => game.ShellAsync(command, timeoutMs, ct);
        public Task<bool> KeyAsync(int key, CancellationToken ct = default) => game.KeyAsync(key, ct);
        public Task<ScreenSetting?> ReadScreenAsync(CancellationToken ct = default) => game.ReadScreenAsync(ct);

        public async Task<Shot> CaptureAsync(CancellationToken ct = default)
        {
            if (_stale > 0 && _last is not null)
            {
                _stale--;
                return _last;
            }
            return _last = await game.CaptureAsync(ct);
        }

        public Task<bool> PressAsync(int x, int y, int x2, int y2, int durationMs, CancellationToken ct = default)
        {
            bool drag = Math.Abs(x2 - x) + Math.Abs(y2 - y) > 30;
            if (_last is not { Picture: { Width: 900, Height: 1600 } }) PressedBlind++;
            Sent.Add($"{game.Screen}:{(drag ? "drag" : "tap")}:{x},{y}");
            _stale = StaleAfterPress;
            if (Swallow is not null && Swallow(x, y, x2, y2)) return Task.FromResult(true);
            return game.PressAsync(x, y, x2, y2, durationMs, ct);
        }

        public int MapTaps => Sent.Count(s => s.StartsWith("map:tap", StringComparison.Ordinal) && !IsBack(s));
        /// <summary>월드 화면에서 미니맵 말고 누른 것 (= 재료).</summary>
        public int NodeTaps => Sent.Count(s => s.StartsWith("world:tap", StringComparison.Ordinal) && !IsMinimap(s));

        private static (int X, int Y) At(string sent) => sent.Split(':')[2].Split(',') is [var x, var y] ? (int.Parse(x), int.Parse(y)) : (0, 0);
        private static bool IsBack(string sent) => At(sent) is var (x, y) && Math.Abs(x - GatherRunner.Back.X) < 40 && Math.Abs(y - GatherRunner.Back.Y) < 40;
        private static bool IsMinimap(string sent) => At(sent) is var (x, y) && Math.Abs(x - GatherRunner.Minimap.X) < 60 && Math.Abs(y - GatherRunner.Minimap.Y) < 60;
    }

    private static bool IsMinimapPress(int x, int y) => Math.Abs(x - GatherRunner.Minimap.X) < 60 && Math.Abs(y - GatherRunner.Minimap.Y) < 60;
    private static bool IsBackPress(int x, int y) => Math.Abs(x - GatherRunner.Back.X) < 40 && Math.Abs(y - GatherRunner.Back.Y) < 40;

    private static (GatherRunner Runner, List<string> Log) Runner(GatherRunnerTests.FakeGame game, IEmulator emulator, Func<bool>? stop = null, bool press = true,
        List<string>? kept = null, IReadOnlyDictionary<string, NodeSprite>? sprites = null, bool second = true, bool third = true,
        Func<Picture, GatherKingdom, BigMapFix?, BigMapFix?>? locate = null)
    {
        var log = new List<string>();
        var runner = new GatherRunner(new GatherParts
        {
            Emulator = emulator,
            Clock = new VirtualClock(new DateTime(2026, 12, 19, 9, 0, 0)),
            Random = new SystemRandom(1),
            Say = log.Add,
            Reader = game,
            Kingdom = game.Kingdom,
            WorldMark = game.Mark,
            WorldMark2 = second ? game.Mark2 : null,
            WorldMark3 = third ? game.Mark3 : null,
            InviteMark = game.InviteMark,
            Press = press,
            StopRequested = stop ?? (() => false),
            Keep = kept is null ? null : (tag, _) => kept.Add(tag),
            Sprites = sprites ?? GatherRunnerTests.FakeGame.Sprites,
            Locate = locate ?? BigMap.Locate,
        });
        return (runner, log);
    }

    private static GatherTarget Berry(int x, int y) => new(GatherKind.Epic, "Rounberry", x, y);

    // ───── 12-19 실제 게임에서 나온 것 ─────

    [Fact]
    public async Task 두두베리_자리_옆의_흰_빛은_누르지_않는다()
    {
        // 실제로 두두베리 (88, 87) 자리 옆 칸의 벼를 재료로 보고 캤다 — 두두베리의 빛은 파랗다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104));
        game.Nodes[(61, 100)] = ("어린벼", 2);          // 흰 빛
        game.Nodes[(70, 104)] = ("두두베리", 2);        // 파란 빛
        var wrap = new Wrap(game);
        var kept = new List<string>();
        var (runner, log) = Runner(game, wrap, kept: kept);
        var result = await runner.RunAsync([Berry(60, 100), Berry(70, 104)], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Empty: 1, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal("두두베리", result.Got[0].Item);
        Assert.Equal([(61, 100)], game.Nodes.Keys);                     // 벼는 그대로 있다
        Assert.Contains(log, l => l.Contains("파란 빛", StringComparison.Ordinal));
        Assert.Equal(["empty", "node", "arrived"], kept);               // 빈 자리로 본 화면 · 재료로 본 화면 · 닿은 화면을 남긴다
    }

    [Fact]
    public void 빛의_색이_그_등급의_것이어야_재료로_본다()
    {
        var white = new NodeHit(100, 100, 34, 26, 26, 0, 13);
        var blue = new NodeHit(100, 100, 34, 28, 3, 25, 15, Across: 9);
        var purple = new NodeHit(100, 100, 34, 22, 8, 0, 6, 14, 5);     // 12-20 에 받은 오아시스의 별 화면에서 잰 값
        Assert.Equal((NodeLight.White, NodeLight.Blue, NodeLight.Purple), (white.Light, blue.Light, purple.Light));
        Assert.True(NodeFinder.Sees(GatherKind.Rare, white) && !NodeFinder.Sees(GatherKind.Rare, blue) && !NodeFinder.Sees(GatherKind.Rare, purple));
        Assert.True(NodeFinder.Sees(GatherKind.Epic, blue) && !NodeFinder.Sees(GatherKind.Epic, white) && !NodeFinder.Sees(GatherKind.Epic, purple));
        // 가장 귀한 등급은 보랏빛만
        Assert.True(NodeFinder.Sees(GatherKind.Legendary, purple) && !NodeFinder.Sees(GatherKind.Legendary, white) && !NodeFinder.Sees(GatherKind.Legendary, blue));
        // 보랏빛이 모자라거나 이어지지 않으면 보랏빛이 아니다
        Assert.NotEqual(NodeLight.Purple, (purple with { Purple = NodeFinder.MinPurple - 1 }).Light);
        Assert.NotEqual(NodeLight.Purple, (purple with { Longest = NodeFinder.MinBlueLongest - 1 }).Light);
        // 한쪽에만 걸린 파란 빛 · 보랏빛은 재료가 아니다 (12-20 안개의 나라: 해초 잎의 가장자리 — 파랑 14칸 · 이어진 14칸 · 맞은편 0칸)
        Assert.Equal(NodeLight.None, new NodeHit(100, 100, 31, 14, 0, 14, 14).Light);
        Assert.Equal(NodeLight.None, new NodeHit(100, 100, 31, 16, 1, 15, 14, Across: 1).Light);
        Assert.NotEqual(NodeLight.Purple, (purple with { Across = NodeFinder.MinAcross - 1 }).Light);
        Assert.Equal(NodeLight.Blue, new NodeHit(100, 100, 34, 20, 3, 17, 10, Across: 4).Light);     // 꽃잎어: 몸이 한 줄을 반쯤 가린 순간
        // 빛을 본 적 없는 등급은 무엇이 보여도 재료로 안 친다
        Assert.False(NodeFinder.Sees(GatherKind.Refined, white) || NodeFinder.Sees(GatherKind.Refined, blue) || NodeFinder.Sees(GatherKind.Refined, purple) || NodeFinder.Sees(GatherKind.Gem, purple));
        // 창은 파란 빛 · 보랏빛이 도는 등급과 그림을 실제 화면에 대 본 재료(감자 · 선인장 열매 · 아쿠아 댄서)만 돈다
        Assert.True(GatherAutoViews.Can(GatherKind.Epic, "Rounberry") && GatherAutoViews.Can(GatherKind.Rare, "Potato") && GatherAutoViews.Can(GatherKind.Rare, "Prickle Pear")
            && GatherAutoViews.Can(GatherKind.Rare, "Aqua Dancer"));
        Assert.True(GatherAutoViews.Can(GatherKind.Epic, "Chestnut") && GatherAutoViews.Can(GatherKind.Legendary, "Bird Egg") && GatherAutoViews.Can(GatherKind.Legendary, "Oasis Star"));
        Assert.False(GatherAutoViews.Can(GatherKind.Rare, "Beans") || GatherAutoViews.Can(GatherKind.Refined, "Refined Ore") || GatherAutoViews.Can(GatherKind.Gem, "Mine"));
    }

    [Theory]
    [InlineData(62, false)]     // 광석 자리 그 칸 — 광석의 빛
    [InlineData(61, true)]      // 두 자리의 한가운데 — 재료 쪽으로 친다
    public async Task 정제_광석_자리의_파란_빛은_누르지_않는다(int nodeX, bool gathered)
    {
        // 12-20 바위의 나라: 정제 광석(붉은 수정) 둘레에도 파란 빛이 돈다. 영웅 재료 자리 (60, 100) 에서 두 칸 옆 (62, 100) 이 광석 자리다
        var bare = GatherRunnerTests.Kingdom((60, 100), (70, 104));
        var ore = bare.Cell((62, 100))!.Value;
        var kingdom = bare with { Layers = [new GatherLayer(GatherKind.Refined, "Refined Ore", null, 240, 420, 4, [], [], []) { Spots = [new GatherSpot(ore.X, ore.Y, 0)] }] };
        var game = new GatherRunnerTests.FakeGame(kingdom, hero: (57, 104));
        game.Nodes[(nodeX, 100)] = ("두두베리", 2);     // 파란 빛
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Berry(60, 100)], Room);
        Assert.True(result.End == GatherEnd.Done && result.Got.Count == (gathered ? 1 : 0) && result.Empty == (gathered ? 0 : 1), $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(gathered, wrap.NodeTaps > 0);
        Assert.Equal(gathered ? 0 : 1, game.Nodes.Count);
    }

    [Fact]
    public async Task 보랏빛이_도는_가장_귀한_재료를_캔다()
    {
        // 12-20: 오아시스의 별 · 문어 둘레에는 보랏빛이 돈다 — 가장 귀한 등급의 자리에서는 보랏빛만 누른다 (파란 빛 · 흰 빛은 다른 재료)
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104), (80, 100)), hero: (57, 104));
        game.Nodes[(60, 101)] = ("새알", 1);            // 보랏빛
        game.Nodes[(70, 104)] = ("두두베리", 2);        // 파란 빛
        game.Nodes[(80, 100)] = ("어린벼", 2);          // 흰 빛
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        GatherTarget Egg(int x, int y) => new(GatherKind.Legendary, "Bird Egg", x, y);
        var result = await runner.RunAsync([Egg(60, 100), Egg(70, 104), Egg(80, 100)], new Dictionary<GatherKind, int> { [GatherKind.Legendary] = 5 });
        Assert.True(result is { End: GatherEnd.Done, Visited: 3, Empty: 2, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(("새알", 1), (result.Got[0].Item, result.Got[0].Count));
        Assert.Equal(2, wrap.NodeTaps);                                 // 둘 다 새알 (걸어가는 동안 한 번 더 누른다) — 다른 자리에서는 안 눌렀다
        Assert.Equal(2, game.Nodes.Count);                              // 두두베리 · 벼는 그대로 있다
        Assert.Contains(log, l => l.Contains("보랏빛", StringComparison.Ordinal));
    }

    // ───── 12-21 실제 게임: 「공허의 틈」 을 재료로 보고 눌렀다 · 물 위의 문어를 못 봤다 ─────

    private static readonly IReadOnlyDictionary<GatherKind, int> TopRoom = new Dictionary<GatherKind, int> { [GatherKind.Legendary] = 5 };

    [Fact]
    public async Task 공허의_틈은_보랏빛_고리로_읽혀도_틈으로_알아본다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (60, 100));
        game.Rifts.Add((61, 100));
        game.Nodes[(58, 100)] = ("새알", 1);
        var frame = (await game.CaptureAsync()).Picture!;
        var view = new WorldView(60.5, 100.5);
        var (rift, egg) = (view.PixelOf(61, 100), view.PixelOf(58, 100));
        // 틈의 가장자리는 보랏빛 고리로 읽힌다 — 빛의 색만 보면 가장 귀한 재료다 (12-21 에 그래서 눌렀다)
        var ring = NodeFinder.Probe(frame, rift.X, rift.Y);
        Assert.True(NodeFinder.Sees(GatherKind.Legendary, ring), ring.ToString());
        Assert.True(NodeFinder.NearRift(frame, ring.X, ring.Y), $"{NodeFinder.RiftAround(frame, ring.X, ring.Y):0.00}");
        // 틈에서 옆으로 뻗은 번개 가닥에 걸린 고리는 가운데가 틈의 몸 밖 40 ~ 50점에 잡힌다 — 그것도 틈이다
        // (60점 안만 보던 첫 판은 이런 곳이 1 ~ 6% 로 떨어져 빠져나갔다 — 12-21 화면 한 장의 세 곳)
        var (sideX, sideY) = (rift.X - 55 - 45, rift.Y + 53);
        Assert.True(NodeFinder.NearRift(frame, sideX, sideY), $"{NodeFinder.RiftAround(frame, sideX, sideY):0.00}");
        Assert.True(NodeFinder.RiftAround(frame, sideX, sideY, 60) < NodeFinder.RiftShare);
        // 틈은 세로로 길다 — 뾰족한 끝 옆에 걸린 고리는 둘레 원에 끝만 조금 들어와서 문턱을 못 넘는다 (12-21 실제 화면: 7%) → 위 · 아래로 옮긴 원도 잰다
        var (tipX, tipY) = (rift.X + 36, rift.Y + 53 - 140 - 40);        // 위쪽 끝에서 40점 위 · 36점 옆
        Assert.True(NodeFinder.RiftAround(frame, tipX, tipY) < NodeFinder.RiftShare, $"{NodeFinder.RiftAround(frame, tipX, tipY):0.00}");
        Assert.True(NodeFinder.NearRift(frame, tipX, tipY), $"{NodeFinder.RiftNear(frame, tipX, tipY):0.00}");
        var (footX, footY) = (rift.X - 36, rift.Y + 53 + 140 + 40);       // 아래쪽 끝에서 40점 아래
        Assert.True(NodeFinder.RiftAround(frame, footX, footY) < NodeFinder.RiftShare, $"{NodeFinder.RiftAround(frame, footX, footY):0.00}");
        Assert.True(NodeFinder.NearRift(frame, footX, footY), $"{NodeFinder.RiftNear(frame, footX, footY):0.00}");
        // 옆으로 두 칸 · 끝에서 한 칸 반 위는 틈이 아니다
        Assert.False(NodeFinder.NearRift(frame, rift.X - 256, rift.Y), $"{NodeFinder.RiftNear(frame, rift.X - 256, rift.Y):0.00}");
        Assert.False(NodeFinder.NearRift(frame, rift.X, rift.Y + 53 - 140 - 192), $"{NodeFinder.RiftNear(frame, rift.X, rift.Y + 53 - 140 - 192):0.00}");
        // 진짜 재료의 보랏빛 · 빈 풀밭 · 화면 끝은 틈이 아니다
        var real = NodeFinder.Probe(frame, egg.X, egg.Y);
        Assert.True(NodeFinder.Sees(GatherKind.Legendary, real), real.ToString());
        Assert.Equal(0, NodeFinder.RiftNear(frame, real.X, real.Y));
        Assert.False(NodeFinder.NearRift(frame, 450, 1250));
        Assert.False(NodeFinder.NearRift(frame, 5, 5));

        // 깊은 물 · 소용돌이(초록이 빨강보다 큰 파랑)는 틈의 색이 아니다
        var rgb = new byte[900 * 1600 * 3];
        for (int i = 0; i < rgb.Length; i += 3) (rgb[i], rgb[i + 1], rgb[i + 2]) = (36, 63, 113);
        Assert.Equal(0, NodeFinder.RiftAround(new Picture(900, 1600, rgb), 450, 800));
    }

    [Fact]
    public async Task 공허의_틈에_걸린_보랏빛은_누르지_않는다()
    {
        // 오아시스의 별 자리 옆에 선 틈의 가장자리를 재료로 보고 눌러서 「공허의 틈」 창이 떴고, 한 판이 「다른 화면」 으로 멈췄다 (두 판 내리)
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104));
        game.Rifts.Add((61, 101));                      // 첫 자리 옆 — 틈만 있고 재료는 없다
        game.Rifts.Add((72, 104));                      // 둘째 자리에도 틈이 같은 화면에 있고
        game.Nodes[(70, 105)] = ("새알", 1);            // 두 칸 떨어져 진짜 재료가 있다
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Egg(60, 100), Egg(70, 104)], TopRoom);
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Empty: 1, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal("world", game.Screen);                             // 틈의 창이 안 떴다
        Assert.Equal(2, wrap.NodeTaps);                                 // 둘 다 새알
        Assert.Empty(game.Nodes);
        Assert.Contains(log, l => l.Contains("「공허의 틈」 에 걸린 빛이라 누르지 않았어요", StringComparison.Ordinal));
    }

    private static GatherTarget Egg(int x, int y) => new(GatherKind.Legendary, "Bird Egg", x, y);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task 한_번이라도_공허의_틈으로_읽힌_칸은_누르지_않는다(int blink)
    {
        // 틈의 번개는 움직인다: 실제 화면에서 고리의 가운데가 4점만 달리 잡혀도 틈의 몫이 문턱 아래위로 오갔다.
        // 한 자리를 세 번 보는 동안 한 번은 틈으로 · 두 번은 재료로 읽히면 눌렀을 것이다 → 한 번이라도 틈이면 그 칸은 뺀다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { RiftBlink = blink };
        game.Rifts.Add((60, 101));
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Egg(60, 100)], TopRoom);
        Assert.True(result is { End: GatherEnd.Done, Visited: 1, Empty: 1, Got.Count: 0 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(0, wrap.NodeTaps);
        Assert.Equal("world", game.Screen);
    }

    [Fact]
    public async Task 누른_뒤에_그_자리가_공허의_틈으로_읽히면_다시_누르지_않는다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104));
        game.Nodes[(60, 101)] = ("새알", 1);
        var wrap = new Wrap(game);
        // 지어낸 일: 재료를 처음 누른 순간(그 누르기는 게임에 안 닿고) 그 칸에 틈이 선다 — 걸어가길 기다리다 다시 누를 때는 틈으로 읽혀야 한다
        wrap.Swallow = (x, y, x2, y2) =>
        {
            if (game.Screen != "world" || IsMinimapPress(x, y) || game.Rifts.Count > 0) return false;
            game.Rifts.Add((60, 101));
            return true;
        };
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Egg(60, 100)], TopRoom);
        Assert.True(result is { End: GatherEnd.Done, Visited: 1, Empty: 1, Got.Count: 0 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(1, wrap.NodeTaps);                                 // 처음 한 번뿐 — 틈은 안 눌렀다
        Assert.Equal("world", game.Screen);
    }

    [Fact]
    public async Task 얕은_물_위의_문어를_그림으로_찾아_캔다()
    {
        // 안개의 나라의 문어 자리는 전부 얕은 물이다. 풀밭 칸만 살펴서, 자리 옆에 떠 있는 문어를 「재료가 안 보여요」 로 지나쳤다 (19곳 내리 빈 자리).
        // 문어 둘레의 보랏빛은 흐려서 빛으로는 못 본다 → 그림으로 찾는다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom('s', (60, 100)), hero: (57, 104));
        game.Nodes[(61, 100)] = ("문어", 1);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Legendary, "Octopus", 60, 100)], TopRoom);
        Assert.True(result is { End: GatherEnd.Done, Visited: 1, Empty: 0, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(("문어", 1), (result.Got[0].Item, result.Got[0].Count));
        Assert.Empty(game.Nodes);
        Assert.Contains(log, l => l.Contains("그림이", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 그림으로_찾는_재료가_안_보이면_가장_비슷했던_몫을_기록에_적는다()
    {
        // 12-21 실제 게임: 문어 19곳이 내리 「재료가 안 보여요」 였는데, 그 판의 장면이 뒤 판에 밀려 지워져서 정말 없었는지 있는데 못 알아봤는지 가를 수 없었다
        // → 기록만 봐도 알 수 있게, 둘레에서 그림이 가장 잘 맞은 몫을 적는다 (없으면 낮다 · 기준 바로 밑이면 못 알아본 것이다)
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom('s', (60, 100)), hero: (57, 104));
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Legendary, "Octopus", 60, 100)], TopRoom);
        Assert.True(result is { End: GatherEnd.Done, Visited: 1, Empty: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        var line = log.Single(l => l.Contains("재료가 안 보여요", StringComparison.Ordinal));
        var match = System.Text.RegularExpressions.Regex.Match(line, FormattableString.Invariant($@"그림과 가장 비슷한 곳 (\d+)% · 기준 {NodeSprite.MinShareOf("octopus") * 100:0}%\) — 다음 자리로"));
        Assert.True(match.Success, line);
        Assert.InRange(int.Parse(match.Groups[1].Value), 0, 60);        // 문어가 없는 화면이다
    }

    [Fact]
    public async Task 나무와_언덕_칸은_여전히_안_살핀다()
    {
        // 얕은 물까지만 넓혔다 — 걸을 수 없는 칸(나무 · 언덕 · 깊은 물)에 놓인 것은 재료가 아니다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom('t', (60, 100)), hero: (57, 104));
        game.Nodes[(61, 100)] = ("문어", 1);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Legendary, "Octopus", 60, 100)], TopRoom);
        Assert.True(result is { End: GatherEnd.Done, Visited: 1, Empty: 1, Got.Count: 0 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(0, wrap.NodeTaps);
    }

    // ───── 12-22 실제 게임: 새알 · 문어 · 오아시스의 별을 「재료가 안 보여요」 로 지나쳤다 · 나라 끝에서 지도를 못 읽고 멈췄다 ─────

    private static GatherTarget Octopus(int x, int y) => new(GatherKind.Legendary, "Octopus", x, y);

    [Fact]
    public async Task 빛이_고리로_안_잡히는_새알을_둥지_그림으로_찾아_캔다()
    {
        // 새알 둥지의 보랏빛은 네 갈래 반짝임이라 고리로 보면 보라 2 ~ 4칸 (기준 12) — 자리 옆 둥지를 세 번 지나쳤다 → 둥지 그림으로 찾는다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { EggArt = true };
        game.Nodes[(61, 101)] = ("새알", 1);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Egg(60, 100)], TopRoom);
        Assert.True(result is { End: GatherEnd.Done, Visited: 1, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(("새알", 1), (result.Got[0].Item, result.Got[0].Count));
        Assert.Contains(log, l => l.Contains("그림이", StringComparison.Ordinal));

        // 둥지 그림이 없으면(12-22 까지) 빛으로만 봐서 못 찾는다 — 그림이 이 둥지를 찾은 것이다
        var before = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { EggArt = true };
        before.Nodes[(61, 101)] = ("새알", 1);
        var (old, oldLog) = Runner(before, new Wrap(before), sprites: GatherRunnerTests.FakeGame.Sprites.Where(s => s.Key != "bird-egg").ToDictionary());
        var missed = await old.RunAsync([Egg(60, 100)], TopRoom);
        Assert.True(missed is { End: GatherEnd.Done, Visited: 1, Empty: 1, Got.Count: 0 }, $"{missed.End} {missed.Why}\n{string.Join("\n", oldLog)}");
    }

    [Fact]
    public async Task 그림이_안_맞아도_보랏빛이_돌면_가장_귀한_재료를_캔다()
    {
        // 그림이 있는 재료도 가장 귀한 등급은 그림이 안 맞으면 보랏빛으로 한 번 더 본다 (가려지거나 반짝임이 지나가 그림이 흔들릴 때 — 놓치면 큰일이다)
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom('s', (60, 100)), hero: (57, 104)) { OctopusLight = true };
        game.Nodes[(61, 100)] = ("문어", 1);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Octopus(60, 100)], TopRoom);
        Assert.True(result is { End: GatherEnd.Done, Visited: 1, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(("문어", 1), (result.Got[0].Item, result.Got[0].Count));
        Assert.Contains(log, l => l.Contains("보랏빛", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 그림이_가려진_감자는_흰_빛만_보고_누르지_않는다()
    {
        // 빛으로 한 번 더 보는 것은 믿을 수 있는 빛(파랑 · 보라)이 도는 등급뿐 — 흰 빛은 벼 · 석상에도 걸린다 (12-19 실제 게임에서 벼를 캤다)
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { HideBelow = 1 };
        game.Nodes[(61, 100)] = ("감자", 4);           // 그림은 다 가려지고 흰 빛만 돈다
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Rare, "Potato", 60, 100)], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 1, Empty: 1, Got.Count: 0 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(0, wrap.NodeTaps);
    }

    [Fact]
    public async Task 바위_뒤에_반쯤_가려진_문어는_문어의_기준으로_본다()
    {
        // 12-22 실제 게임: 바위 기둥에 다리가 가려진 문어를 「그림과 가장 비슷한 곳 69% · 기준 72%」 로 지나쳤다 → 문어는 60% 면 문어로 본다
        // (머리만 딴 그림으로 그날 두 장면 0.93 · 0.64 · 문어가 없는 안개의 나라 화면 280장(12-20 둘러보기)은 0.49 이하)
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom('s', (60, 100)), hero: (57, 104)) { HideBelow = 0.41 };
        game.Nodes[(61, 100)] = ("문어", 1);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Octopus(60, 100)], TopRoom);
        Assert.True(result is { End: GatherEnd.Done, Visited: 1, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        var seen = System.Text.RegularExpressions.Regex.Match(log.Single(l => l.Contains("칸에 보여요", StringComparison.Ordinal)), @"그림이 (\d+)% 맞아요");
        Assert.True(seen.Success, string.Join("\n", log));
        Assert.InRange(int.Parse(seen.Groups[1].Value), 60, 71);       // 감자라면 못 미치는 몫이다

        // 같은 만큼 가려진 감자는 감자의 기준(72%)에 못 미쳐 지나간다
        var potato = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { HideBelow = 0.41 };
        potato.Nodes[(61, 100)] = ("감자", 4);
        var potatoWrap = new Wrap(potato);
        var (potatoRunner, potatoLog) = Runner(potato, potatoWrap);
        var passed = await potatoRunner.RunAsync([new GatherTarget(GatherKind.Rare, "Potato", 60, 100)], Room);
        Assert.True(passed is { End: GatherEnd.Done, Visited: 1, Empty: 1, Got.Count: 0 }, $"{passed.End} {passed.Why}\n{string.Join("\n", potatoLog)}");
        Assert.Contains(potatoLog, l => l.Contains("기준 72%", StringComparison.Ordinal));
    }

    [Fact]
    public void 재료마다_그림의_기준이_있다()
    {
        Assert.Equal(0.6, NodeSprite.MinShareOf("octopus"));
        Assert.Equal(NodeSprite.MinShare, NodeSprite.MinShareOf("potato"));
        Assert.Equal(NodeSprite.MinShare, NodeSprite.MinShareOf("bird-egg"));
        Assert.Equal(0.6, new NodeSprite("Octopus", GatherRunnerTests.FakeGame.PotatoArt).Need);
    }

    [Fact]
    public async Task 지도는_손을_뗀_뒤_미끄러지는_만큼_덜_끈다()
    {
        // 12-22 실제 게임: 끈 만큼만 간다고 보고 끌었더니 지도가 1.56배를 가서, 자리가 화면 왼쪽 아래 귀퉁이까지 밀려 갔다 (나라 끝이라 화면 대부분이 지도 밖)
        // → 덜 끌어서 한 번에 자리가 화면 가운데쯤 오게 한다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((57, 104), (72, 129)), hero: (57, 104));
        game.Nodes[(72, 129)] = ("두두베리", 2);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Berry(72, 129)], Room);
        Assert.True(result is { End: GatherEnd.Done, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Single(game.Presses, p => p.StartsWith("map:drag", StringComparison.Ordinal));
        var tap = game.Presses.First(p => p.StartsWith("map:tap", StringComparison.Ordinal)).Split(':')[2].Split(',').Select(int.Parse).ToArray();
        Assert.True(Math.Abs(tap[0] - WorldView.MidX) <= 30 && Math.Abs(tap[1] - WorldView.MidY) <= 30, $"누른 점 ({tap[0]}, {tap[1]})\n{string.Join("\n", game.Presses)}");
    }

    [Fact]
    public async Task 누른_뒤_지도를_못_읽어도_지도가_그대로고_네모만_옮겨졌으면_이어_간다()
    {
        // 12-22 실제 게임: 나라 끝이라 화면 대부분이 지도 밖 — 누르기 전에는 읽혔는데, 옮겨진 네모가 몇 칸을 덮자 「거의 한 색뿐인 화면」 으로 못 읽고 멈췄다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104));
        game.Nodes[(61, 100)] = ("두두베리", 2);
        var wrap = new Wrap(game);
        bool tapped() => game.Presses.Any(p => p.StartsWith("map:tap", StringComparison.Ordinal));
        var (runner, log) = Runner(game, wrap, locate: (frame, k, near) => tapped() ? null : BigMap.Locate(frame, k, near));
        var result = await runner.RunAsync([Berry(60, 100)], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 1, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Contains(log, l => l.Contains("누르기 전에 읽은 지도로 이어 가요", StringComparison.Ordinal));
        // 큰 지도에서 누른 것은 자리 한 번과 「<」 한 번뿐이다 (자리를 다시 누르거나 지도를 끌지 않았다)
        Assert.Equal(2, game.Presses.Count(p => p.StartsWith("map:", StringComparison.Ordinal)));
        Assert.True(int.Parse(game.Presses.Last(p => p.StartsWith("map:", StringComparison.Ordinal)).Split(',')[1]) >= 1480, string.Join("\n", game.Presses));     // 마지막은 「<」
    }

    [Fact]
    public async Task 누른_뒤_지도_위에_창이_뜨면_읽은_지도로_잇지_않는다()
    {
        // 지도가 그대로인지는 칸의 색으로 본다 — 지도 위에 창이 뜨면(네모도 안 옮겨진다) 이어 가지 않고 멈춘다 (창 안은 하나도 안 누른다)
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { PanelOnMapTap = true };
        game.Nodes[(61, 100)] = ("두두베리", 2);
        var wrap = new Wrap(game);
        bool tapped() => game.Presses.Any(p => p.StartsWith("map:tap", StringComparison.Ordinal));
        var (runner, log) = Runner(game, wrap, locate: (frame, k, near) => tapped() ? null : BigMap.Locate(frame, k, near));
        var result = await runner.RunAsync([Berry(60, 100)], Room);
        Assert.Equal(GatherEnd.Lost, result.End);
        Assert.Contains("지도를 눌렀더니 다른 화면이 나와서 멈춰요", result.Why, StringComparison.Ordinal);
        Assert.DoesNotContain(log, l => l.Contains("누르기 전에 읽은 지도로", StringComparison.Ordinal));
        Assert.Equal(0, game.PanelPresses);
    }

    [Fact]
    public async Task 누른_뒤_지도를_못_읽고_어두운_띠가_걸렸으면_지도가_대체로_그대로여도_잇지_않는다()
    {
        // 네모는 누른 자리로 옮겨졌고 지도도 90% 넘게 그대로지만, 밝던 칸 서른 넘게를 어두운 띠가 덮었다 (그림으로 못 알아본 초대 띠 같은 것)
        // → 띠의 단추가 지도 · 재료를 누르는 곳 안에 있을 수 있으니 아무것도 안 누르고 멈춘다 (지도를 읽었을 때와 같은 문턱)
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { StripOnMapTap = true };
        game.Nodes[(61, 100)] = ("두두베리", 2);
        var wrap = new Wrap(game);
        bool tapped() => game.Presses.Any(p => p.StartsWith("map:tap", StringComparison.Ordinal));
        var (runner, log) = Runner(game, wrap, locate: (frame, k, near) => tapped() ? null : BigMap.Locate(frame, k, near));
        var result = await runner.RunAsync([Berry(60, 100)], Room);
        Assert.True(result.End == GatherEnd.Lost && result.Why.Contains("지도를 눌렀더니 다른 화면이 나와서 멈춰요", StringComparison.Ordinal), $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.DoesNotContain(log, l => l.Contains("누르기 전에 읽은 지도로", StringComparison.Ordinal));
        Assert.Single(game.Presses, p => p.StartsWith("map:", StringComparison.Ordinal));          // 자리 한 번 — 「<」 도 안 눌렀다
        Assert.True(game.StripOpen);

        // 지도는 읽히는데 띠가 덮은 경우(12-21 실제 게임의 초대 띠)도 「지도를 못 읽은 것」 이 아니므로 잇지 않는다
        game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { StripOnMapTap = true };
        game.Nodes[(61, 100)] = ("두두베리", 2);
        wrap = new Wrap(game);
        (runner, log) = Runner(game, wrap);
        result = await runner.RunAsync([Berry(60, 100)], Room);
        Assert.True(result.End == GatherEnd.Lost && result.Why.Contains("지도를 눌렀더니 다른 화면이 나와서 멈춰요", StringComparison.Ordinal), $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.DoesNotContain(log, l => l.Contains("누르기 전에 읽은 지도로", StringComparison.Ordinal));
        Assert.Single(game.Presses, p => p.StartsWith("map:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 누른_뒤_초대_창을_기다리다_그만두면_지도가_그대로여도_잇지_않고_그_까닭으로_멈춘다()
    {
        // 지도를 누른 뒤 초대 띠가 떠서 60초가 지나도 안 사라졌다 — 그 장면도 「지도가 아닌 화면」 이지만 지도를 못 읽은 것이 아니다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { InviteShots = int.MaxValue };
        game.Nodes[(61, 100)] = ("두두베리", 2);
        var wrap = new Wrap(game);
        bool tapped() => game.Presses.Any(p => p.StartsWith("map:tap", StringComparison.Ordinal));
        var (runner, log) = Runner(game, wrap, locate: (frame, k, near) =>
        {
            if (!tapped()) return BigMap.Locate(frame, k, near);
            if (game.InviteAtShot < 0) game.InviteAtShot = game.Shots;          // 누른 뒤 첫 장면 다음부터 띠가 뜬다
            return null;
        });
        var result = await runner.RunAsync([Berry(60, 100)], Room);
        Assert.True(result.End == GatherEnd.Lost, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal($"초대 창이 {GatherRunner.InviteWaitMs / 1000}초 넘게 떠 있어서 멈춰요 — 받거나 거절한 뒤 다시 시작해 주세요 (그동안 아무것도 누르지 않았어요)", result.Why);
        Assert.DoesNotContain(log, l => l.Contains("누르기 전에 읽은 지도로", StringComparison.Ordinal));
        Assert.Single(game.Presses, p => p.StartsWith("map:", StringComparison.Ordinal));          // 자리 한 번 — 띠가 떠 있는데 「<」 를 누르지 않았다
        Assert.Equal(0, game.InvitePresses);
        Assert.True(game.InviteSeen > 0, string.Join("\n", log));
    }

    // ───── 12-20 시험판 4: 캐릭터를 가리키는 얼굴 말풍선이 탐색 단추를 덮는다 ─────

    [Theory]
    [InlineData("left")]
    [InlineData("right")]
    public async Task 얼굴_말풍선이_탐색_단추_하나를_덮어도_이어서_캔다(string bubble)
    {
        // 실제로: 감자를 캔 뒤 다음 자리로 화면을 옮기자 캐릭터가 화면 밖이 되어 말풍선이 왼쪽 단추를 덮었고,
        // 그 단추의 그림 하나로만 월드 화면을 알아보던 시험판 4 는 「지도를 닫았더니 월드 화면이 아닌 화면」 으로 멈췄다 (감자가 눈앞에 있었다)
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104)) { Bubble = bubble };
        game.Nodes[(60, 101)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Potato(60, 100), Potato(70, 104)], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Got.Count: 2 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Empty(game.Nodes);
    }

    // ───── 12-21 시험판 9: 탐색 횟수(사과)가 1개라 「탐색 N회」 단추가 없고 「탐색」 단추 하나가 오른쪽으로 옮겨 앉았다 ─────

    [Fact]
    public async Task 탐색_단추가_하나만_남아도_맵_탐색_화면으로_알아보고_캔다()
    {
        // 실제로: 「게임에서 안개의 나라의 「맵 탐색」 화면을 띄운 뒤 다시 해 주세요」 라며 시작도 못 했고, 큰 지도에서 시작하니
        // 「지도를 닫았더니 월드 화면이 아닌 화면이 나와서 멈춰요」 로 멈췄다 — 단추 둘이 있던 자리만 봤기 때문이다. 셋째 조각(얼굴 단추) 없이도 돼야 한다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104)) { Lone = true };
        game.Nodes[(60, 101)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap, third: false);
        var result = await runner.RunAsync([Potato(60, 100), Potato(70, 104)], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Got.Count: 2 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Empty(game.Nodes);
    }

    [Fact]
    public async Task 하나_남은_탐색_단추를_말풍선이_덮어도_얼굴_단추로_알아보고_캔다()
    {
        // 단추가 하나뿐이면 말풍선이 그것을 덮는 순간 탐색 단추로는 알 길이 없다 (말풍선은 화면 아래 · 오른쪽 가장자리를 따라 뜨고, 한 구석에 여러 자리 동안 머문다)
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104)) { Lone = true, Bubble = "lone" };
        game.Nodes[(60, 101)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        var wrap = new Wrap(game);
        var kept = new List<string>();
        var (runner, log) = Runner(game, wrap, kept: kept);
        var result = await runner.RunAsync([Potato(60, 100), Potato(70, 104)], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Got.Count: 2 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Empty(game.Nodes);
        // 얼굴 단추로만 알아본 첫 장면 한 장을 남기고 기록에 한 번 적는다 (실제 게임에서 그 판단이 맞았는지 나중에 본다)
        Assert.Single(kept, tag => tag == "emote");
        Assert.Single(log, l => l.Contains("얼굴 단추로 맵 탐색 화면을 알아봤어요", StringComparison.Ordinal));

        // 얼굴 단추까지 안 보이면 (다른 창이 아래쪽을 다 가렸다) 아무것도 안 누르고 멈춘다
        game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { Lone = true, Bubble = "lone", HideEmote = true };
        game.Nodes[(60, 101)] = ("감자", 4);
        wrap = new Wrap(game);
        (runner, log) = Runner(game, wrap);
        result = await runner.RunAsync([Potato(60, 100)], Room);
        Assert.True(result.End == GatherEnd.Lost, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Empty(wrap.Sent);
        Assert.Single(game.Nodes);
    }

    // ───── 12-21 시험판 10: 미니맵을 누른 순간 큰 지도 위에 「파티 초대 … [X] / [✓]」 띠가 떴다 ─────

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(12)]
    [InlineData(14)]
    public async Task 초대_창이_어느_순간에_떠도_떠_있는_동안에는_아무것도_안_누르고_사라진_뒤에_이어서_캔다(int atShot)
    {
        // 띠의 [X] · [✓] 는 큰 지도를 누르는 곳 · 재료를 누르는 범위 안이다 — 모르고 누르면 초대를 받아 버린다.
        // 실제로는 어두운 머리띠가 「밝던 칸 31개」 (문턱 30) 로 겨우 걸려서 멈췄다 (그 판의 첫 지도였다면 못 알아챘다 — 그 장면만 따로 읽히면 가려진 칸 0).
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104)) { RefuseFirst = false, InviteAtShot = atShot, InviteShots = 5 };
        game.Nodes[(60, 101)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        var wrap = new Wrap(game);
        var kept = new List<string>();
        var (runner, log) = Runner(game, wrap, kept: kept);
        var result = await runner.RunAsync([Potato(60, 100), Potato(70, 104)], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Got.Count: 2 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.True(game.InviteSeen >= 1, "띠가 뜨기 전에 판이 끝났다");
        Assert.True(game.InvitePresses == 0, $"띠가 떠 있는데 {game.InvitePresses}번 눌렀다\n{string.Join("\n", log)}");
        Assert.Contains(log, l => l.Contains("초대 창이 떠 있어요", StringComparison.Ordinal));
        Assert.Single(kept, tag => tag == "invite");
        // 사라진 것을 봤으면 그 말을 남기고, 보이다가 처음 안 보인 장면도 한 장 남긴다 (띠가 어떻게 나가는지 볼 거리).
        // 14 = 마지막 재료를 캐는 중에 떠서 띠가 뜬 채로 판이 끝난다 (그동안 다시 누르지 않았다)
        bool gone = log.Any(l => l.Contains("초대 창이 사라졌어요", StringComparison.Ordinal));
        Assert.True(gone == atShot <= 12, string.Join("\n", log));
        Assert.Equal(gone ? 1 : 0, kept.Count(tag => tag == "inviteout"));
        Assert.Empty(game.Nodes);
    }

    [Theory]
    [InlineData(2, 1, -1)]
    [InlineData(4, 1, -1)]
    [InlineData(6, 1, -1)]
    [InlineData(8, 1, -1)]
    [InlineData(10, 1, -1)]
    [InlineData(3, 0, 2)]
    [InlineData(5, 0, 2)]
    [InlineData(7, 0, 2)]
    [InlineData(9, 1, 3)]
    public async Task 초대_창이_나가는_중이거나_한_장_안_보여도_다_사라진_것을_확인한_뒤에_누른다(int atShot, int tail, int blink)
    {
        // 띠가 미끄러지거나 흐려지며 나가는 중의 장면은 그림으로 못 알아본다 (tail — 안 그려지지만 아직 눌린다). 한 장만 「없다」 고 바로 누르면 그 띠를 누를 수 있다
        // → 안 보이는 장면이 두 장 이어져야 사라진 것으로 본다. 중간에 한 장 안 보였다가 다시 보이는 것(blink)도 같다.
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104))
        {
            RefuseFirst = false, InviteAtShot = atShot, InviteShots = 5, InviteTail = tail, InviteBlink = blink,
        };
        game.Nodes[(60, 101)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Potato(60, 100), Potato(70, 104)], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Got.Count: 2 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.True(game.InviteSeen >= 1, "띠가 뜨기 전에 판이 끝났다");
        Assert.True(game.InvitePresses == 0, $"띠가 떠 있는데 {game.InvitePresses}번 눌렀다\n{string.Join("\n", log)}");
        Assert.Empty(game.Nodes);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    public async Task 재료를_다시_눌러야_할_때_초대_창이_떠_있으면_사라진_뒤에_누른다(int atShot)
    {
        // 첫 누름이 거절당해서(걷는 중 · 「현재 상태에서 할 수 없어요.」) 다시 눌러야 하는 판 — 캐는 고리는 띠가 떠도 기다리지 않고 읽기를 이어 가므로(캔 것을 놓치지 않게),
        // 다시 누르는 것만 띠가 사라질 때까지 미룬다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { RefuseFirst = true, InviteAtShot = atShot, InviteShots = 6 };
        game.Nodes[(60, 101)] = ("감자", 4);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Potato(60, 100)], Room);
        Assert.True(result is { End: GatherEnd.Done, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.True(game.InviteSeen >= 1, "띠가 뜨기 전에 판이 끝났다");
        Assert.True(game.InvitePresses == 0, $"띠가 떠 있는데 {game.InvitePresses}번 눌렀다\n{string.Join("\n", log)}");
        Assert.Empty(game.Nodes);
    }

    [Fact]
    public async Task 초대_창이_끝까지_안_사라지면_아무것도_안_누르고_그_까닭으로_멈춘다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { RefuseFirst = false, InviteAtShot = 2, InviteShots = int.MaxValue };
        game.Nodes[(60, 101)] = ("감자", 4);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Potato(60, 100)], Room);
        Assert.True(result.End == GatherEnd.Lost, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal($"초대 창이 {GatherRunner.InviteWaitMs / 1000}초 넘게 떠 있어서 멈춰요 — 받거나 거절한 뒤 다시 시작해 주세요 (그동안 아무것도 누르지 않았어요)", result.Why);
        Assert.Equal(0, game.InvitePresses);
        Assert.Single(wrap.Sent);                       // 띠가 뜨기 전에 누른 미니맵 하나뿐
        Assert.Single(game.Nodes);

        // 기다리는 중에 멈춰 달라고 하면 「멈춤」 으로 끝난다 (「다른 화면」 이 아니다)
        game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { RefuseFirst = false, InviteAtShot = 2, InviteShots = int.MaxValue };
        game.Nodes[(60, 101)] = ("감자", 4);
        wrap = new Wrap(game);
        var stopGame = game;
        (runner, log) = Runner(game, wrap, stop: () => stopGame.InviteSeen >= 3);
        result = await runner.RunAsync([Potato(60, 100)], Room);
        Assert.True(result.End == GatherEnd.Stopped, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(0, game.InvitePresses);
    }

    // ───── 12-22 시험판 11: 「<」 를 누른 뒤 화면을 한 번 못 찍었더니 판이 끝났다 (같은 날 수천 장은 잘 찍혔다) ─────

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(12)]
    [InlineData(14)]
    public async Task 화면을_두_번까지_못_찍어도_다시_찍어서_끝까지_캔다(int atShot)
    {
        async Task<(GatherResult Result, List<string> Log, GatherRunnerTests.FakeGame Game, Wrap Wrap)> Run(HashSet<int> fail)
        {
            var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104)) { RefuseFirst = false, FailShots = fail };
            game.Nodes[(60, 101)] = ("감자", 4);
            game.Nodes[(70, 104)] = ("감자", 4);
            var wrap = new Wrap(game);
            var (runner, log) = Runner(game, wrap);
            return (await runner.RunAsync([Potato(60, 100), Potato(70, 104)], Room), log, game, wrap);
        }
        var (result, log, game, wrap) = await Run([atShot, atShot + 1]);
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Got.Count: 2 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.True(game.Shots > atShot + 1, "못 찍는 장면 전에 판이 끝났다");
        Assert.Contains(log, l => l.Contains("화면을 못 찍었어요 (에뮬레이터가 화면을 주지 않았어요) — 잠깐 뒤 다시 찍어요", StringComparison.Ordinal));
        Assert.Contains(log, l => l.Contains("다시 찍었어요 — 이어서 해요", StringComparison.Ordinal));
        Assert.Empty(game.Nodes);
        // 못 찍은 뒤 다시 찍기 전에는 누르지 않고 (낡은 화면을 보고 누르지 않는다), 누른 것도 못 찍은 일이 없던 판과 같다
        Assert.True(wrap.PressedBlind == 0, $"못 찍은 뒤 다시 찍지 않고 {wrap.PressedBlind}번 눌렀다\n{string.Join("\n", wrap.Sent)}");
        var clean = await Run([]);
        Assert.True(wrap.Sent.Count == clean.Wrap.Sent.Count, $"누른 수 {wrap.Sent.Count} · 못 찍은 일이 없던 판 {clean.Wrap.Sent.Count}\n{string.Join("\n", wrap.Sent)}");
    }

    [Fact]
    public async Task 화면을_세_번_이어서_못_찍으면_더_안_누르고_까닭을_적고_멈춘다()
    {
        foreach (bool odd in new[] { false, true })
        {
            var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { RefuseFirst = false };
            if (odd) game.OddShots = [3, 4, 5];
            else game.FailShots = [3, 4, 5];
            game.Nodes[(60, 101)] = ("감자", 4);
            var wrap = new Wrap(game);
            var (runner, log) = Runner(game, wrap);
            var result = await runner.RunAsync([Potato(60, 100)], Room);
            Assert.True(result.End == GatherEnd.NoShot, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
            Assert.Equal(odd
                ? $"화면을 {GatherRunner.MaxShotTries}번 이어서 못 찍어서 멈춰요 (화면 크기가 900x1500 이에요) — 지어낸 게임 화면 설정을 1600 x 900 · 240 dpi 로 맞춰 주세요"
                : $"화면을 {GatherRunner.MaxShotTries}번 이어서 못 찍어서 멈춰요 (에뮬레이터가 화면을 주지 않았어요) — 지어낸 게임이 켜져 있는지 봐 주세요", result.Why);
            Assert.Equal(0, wrap.PressedBlind);
            Assert.Equal(GatherRunner.MaxShotTries - 1, log.Count(l => l.Contains("잠깐 뒤 다시 찍어요", StringComparison.Ordinal)));
            Assert.Equal(5, game.Shots);                // 못 찍은 셋째 장면 뒤로는 더 찍지도 누르지도 않는다
            Assert.Single(game.Nodes);
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(8)]
    public async Task 초대_창을_기다리는_동안에_못_찍어도_다시_찍고_띠가_떠_있는_동안에는_안_누른다(int atShot)
    {
        // 띠를 기다리는 고리 안의 찍기도 같은 다시 찍기를 쓴다 — 띠가 뜬 다음 두 장을 못 찍게 한다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104))
        {
            RefuseFirst = false, InviteAtShot = atShot, InviteShots = 5, FailShots = [atShot + 1, atShot + 2],
        };
        game.Nodes[(60, 101)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Potato(60, 100), Potato(70, 104)], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Got.Count: 2 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.True(game.InviteSeen >= 1, "띠가 뜨기 전에 판이 끝났다");
        Assert.Equal(0, game.InvitePresses);
        Assert.Equal(0, wrap.PressedBlind);
        int wait = log.FindIndex(l => l.Contains("사라지기를 기다려요", StringComparison.Ordinal));
        Assert.True(wait >= 0 && log.Skip(wait).Any(l => l.Contains("다시 찍었어요", StringComparison.Ordinal)), string.Join("\n", log));

        // 기다리는 중에 세 번 이어서 못 찍으면 눌러 보지 않고 못 찍은 것으로 멈춘다
        game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104))
        {
            RefuseFirst = false, InviteAtShot = atShot, InviteShots = 5, FailShots = [atShot + 1, atShot + 2, atShot + 3],
        };
        game.Nodes[(60, 101)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        wrap = new Wrap(game);
        (runner, log) = Runner(game, wrap);
        result = await runner.RunAsync([Potato(60, 100), Potato(70, 104)], Room);
        Assert.True(result.End == GatherEnd.NoShot, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Contains(log, l => l.Contains("사라지기를 기다려요", StringComparison.Ordinal));
        Assert.Equal(0, game.InvitePresses);
        Assert.Equal(0, wrap.PressedBlind);
    }

    [Fact]
    public async Task 다시_찍는_사이에_멈춰_달라고_하면_더_찍지_않고_멈춘_것으로_끝낸다()
    {
        // 못 찍은 것으로 적지 않는다 · 미니맵도 안 누른다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { RefuseFirst = false, FailShots = [1, 2, 3] };
        game.Nodes[(60, 101)] = ("감자", 4);
        var wrap = new Wrap(game);
        var stopGame = game;
        var (runner, log) = Runner(game, wrap, stop: () => stopGame.Shots >= 1);
        var result = await runner.RunAsync([Potato(60, 100)], Room);
        Assert.True(result.End == GatherEnd.Stopped, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal("멈춰 달라는 요청이 와서 멈춰요", result.Why);
        Assert.Equal(1, game.Shots);
        Assert.Empty(wrap.Sent);

        // 다시 찍어서 얻은 화면을 본 뒤에 멈춰 달라고 했어도 미니맵을 누르지 않는다
        game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { RefuseFirst = false, FailShots = [1] };
        game.Nodes[(60, 101)] = ("감자", 4);
        wrap = new Wrap(game);
        var stopGame2 = game;
        (runner, log) = Runner(game, wrap, stop: () => stopGame2.Shots >= 2);
        result = await runner.RunAsync([Potato(60, 100)], Room);
        Assert.True(result.End == GatherEnd.Stopped, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Empty(wrap.Sent);
    }

    [Fact]
    public void 해가_바뀌어도_오래된_장면부터_지운다()
    {
        // 이름에 해가 없으면 1월 1일부터 「0101-…」 이 「1231-…」 앞에 서서 새 장면부터 지워진다
        string dir = Path.Combine(Path.GetTempPath(), "sxs-gather-shots-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "1222-023600-001-unread.png"), [1]);         // 해가 없던 옛 이름 — 가장 먼저 지운다
            var at = new DateTime(2026, 12, 31, 23, 59, 58);
            var shots = new GatherShots(dir, () => at, max: 3);
            var frame = new Picture(4, 2, new byte[4 * 2 * 3]);
            for (int i = 0; i < 5; i++)
            {
                shots.Keep("unread", frame);
                at = at.AddSeconds(1);
            }
            Assert.Equal(["20270101-000000-003-unread.png", "20270101-000001-004-unread.png", "20270101-000002-005-unread.png"],
                Directory.GetFiles(dir).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 초대_창은_수락_단추의_그림으로_알아본다_어느_높이에_떠도()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { InviteAtShot = 0, InviteShots = int.MaxValue };
        Picture Shot(string screen, int y)
        {
            (game.Screen, game.InviteY) = (screen, y);
            return game.CaptureAsync().Result.Picture!;
        }
        foreach (string screen in new[] { "world", "map" })
            foreach (int y in new[] { 1128, 700, 300, 1400 })
                Assert.True(InviteBanner.Shown(Shot(screen, y), game.InviteMark), $"{screen} {y}");
        // 가로로 한두 점 밀려 그려져도 (다른 에뮬레이터 · 들어오는 끝자락)
        foreach (int dx in new[] { -2, -1, 1, 2 })
        {
            game.InviteDx = dx;
            Assert.True(InviteBanner.Shown(Shot("map", 1128), game.InviteMark), $"가로 {dx}");
        }
        game.InviteDx = 0;
        Assert.False(InviteBanner.Shown(Shot("world", 1128), null));                   // 그림을 못 읽었으면 못 알아본다 (전처럼 돈다)
        game.InviteShots = 0;
        Assert.False(InviteBanner.Shown(Shot("world", 1128), game.InviteMark));
        Assert.False(InviteBanner.Shown(Shot("map", 1128), game.InviteMark));

        // 자료 폴더의 그림: 60 × 60
        string data = Path.Combine(AppContext.BaseDirectory, "data");
        Assert.True(WorldReader.LoadInvite(data) is { Width: 60, Height: 60 });
        Assert.Null(WorldReader.LoadInvite(Path.Combine(AppContext.BaseDirectory, "no-such-data")));
    }

    [Fact]
    public void 실제_수락_단추_그림은_한두_점_밀리거나_조금_비쳐도_알아보고_단추_없는_밝은_띠는_초대가_아니다()
    {
        // 자료 폴더의 진짜 그림으로: 지어낸 바탕(잡음) 위에 띠의 밝은 몸통을 깔고 그 그림을 얹는다
        var mark = WorldReader.LoadInvite(Path.Combine(AppContext.BaseDirectory, "data"))!;
        var noise = new byte[900 * 1600 * 3];
        new Random(21).NextBytes(noise);
        Picture Frame(int dx, int y, double alpha, bool button = true)
        {
            var top = (byte[])noise.Clone();
            for (int py = y - 20; py < y + 72; py++)
                for (int px = 0; px < 531; px++)
                    (top[(py * 900 + px) * 3], top[(py * 900 + px) * 3 + 1], top[(py * 900 + px) * 3 + 2]) = (226, 226, 225);
            if (button)
                for (int j = 0; j < 60; j++)
                    Array.Copy(mark.Rgb, j * 180, top, ((y + j) * 900 + InviteBanner.MarkX + dx) * 3, 180);
            var rgb = new byte[noise.Length];
            for (int i = 0; i < rgb.Length; i++) rgb[i] = (byte)Math.Round(alpha * top[i] + (1 - alpha) * noise[i]);
            return new Picture(900, 1600, rgb);
        }
        foreach (int y in new[] { 1128, 640 })
            foreach (int dx in new[] { -2, -1, 0, 1, 2 })
                Assert.True(InviteBanner.Shown(Frame(dx, y, 1), mark), $"가로 {dx} · 높이 {y}");
        Assert.True(InviteBanner.Shown(Frame(0, 1128, 0.92), mark), "조금 비침 (92%)");
        Assert.False(InviteBanner.Shown(Frame(0, 1128, 1, button: false), mark), "단추 없는 밝은 띠");
        Assert.False(InviteBanner.Shown(new Picture(900, 1600, noise), mark), "띠 없음");
    }

    [Fact]
    public async Task 탐색_단추가_둘_다_가려지면_아무것도_안_누르고_멈춘다()
    {
        // 다른 창이 아래쪽을 다 가렸다 (탐색 단추 둘 · 얼굴 단추가 다 안 보인다) = 맵 탐색 화면이라고 할 수 없다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104)) { Bubble = "both", HideEmote = true };
        game.Nodes[(60, 101)] = ("감자", 4);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Potato(60, 100)], Room);
        Assert.True(result.End == GatherEnd.Lost, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Empty(wrap.Sent);
        Assert.Single(game.Nodes);
    }

    [Fact]
    public void 월드_화면은_탐색_단추_둘_중_하나만_보여도_알아본다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104));
        Picture Shot(string bubble)
        {
            game.Bubble = bubble;
            return game.CaptureAsync().Result.Picture!;
        }
        Assert.True(WorldReader.IsWorld(Shot(""), game.Mark) && WorldReader.IsWorld(Shot(""), game.Mark, game.Mark2));
        Assert.False(WorldReader.IsWorld(Shot("left"), game.Mark));                         // 첫째만 보던 때 (시험판 4 까지)
        Assert.True(WorldReader.IsWorld(Shot("left"), game.Mark, game.Mark2));
        Assert.True(WorldReader.IsWorld(Shot("right"), game.Mark, game.Mark2));
        Assert.False(WorldReader.IsWorld(Shot("both"), game.Mark, game.Mark2));
        Assert.True(WorldReader.IsWorld(Shot("both"), game.Mark, game.Mark2, game.Mark3));       // 얼굴 단추가 보이면 맵 탐색 화면이다
        Assert.Equal("얼굴 단추", WorldReader.WorldBy(Shot("both"), game.Mark, game.Mark2, game.Mark3));
        Assert.Equal("탐색 · 탐색 N회 · 얼굴 단추", WorldReader.WorldBy(Shot(""), game.Mark, game.Mark2, game.Mark3));

        // 탐색 단추가 하나만 있는 화면 (탐색 횟수가 모자랄 때): 둘의 자리에는 아무것도 없고 오른쪽 자리에 첫째 조각과 같은 그림이 있다
        game.Lone = true;
        Assert.True(WorldReader.IsWorld(Shot(""), game.Mark));
        Assert.Equal("탐색(하나)", WorldReader.WorldBy(Shot(""), game.Mark, game.Mark2));
        Assert.False(WorldReader.IsWorld(Shot("lone"), game.Mark, game.Mark2));
        Assert.True(WorldReader.IsWorld(Shot("lone"), game.Mark, game.Mark2, game.Mark3));
        game.HideEmote = true;
        Assert.False(WorldReader.IsWorld(Shot("lone"), game.Mark, game.Mark2, game.Mark3));
        Assert.Equal("", WorldReader.WorldBy(Shot("lone"), game.Mark, game.Mark2, game.Mark3));
        game.Lone = game.HideEmote = false;

        game.Screen = "map";
        Assert.False(WorldReader.IsWorld(Shot(""), game.Mark, game.Mark2, game.Mark3));

        // 자료 폴더의 두 조각: 크기가 같고, 놓이는 자리가 말풍선(70점쯤)보다 넓게 떨어져 있다
        string data = Path.Combine(AppContext.BaseDirectory, "data");
        var (first, problem) = WorldReader.LoadMark(data);
        var second = WorldReader.LoadMark2(data);
        Assert.True(first is { Width: 60, Height: 45 } && second is { Width: 60, Height: 45 }, problem);
        Assert.True(WorldReader.Mark2X - (WorldReader.MarkX + first!.Width) >= 80);
        Assert.Null(WorldReader.LoadMark2(Path.Combine(AppContext.BaseDirectory, "no-such-data")));

        // 셋째 조각(얼굴 단추): 하나 남은 탐색 단추에서 말풍선보다 넓게 떨어져 있다 (위로 190점 · 그림끼리는 옆으로도 49점)
        var third = WorldReader.LoadMark3(data);
        Assert.True(third is { Width: 48, Height: 48 });
        Assert.True(WorldReader.LoneY - (WorldReader.Mark3Y + third!.Height) >= 180);
        Assert.Null(WorldReader.LoadMark3(Path.Combine(AppContext.BaseDirectory, "no-such-data")));
    }

    // ───── 12-20 감자: 흰 빛이 아니라 그림으로 ─────

    [Fact]
    public async Task 감자_자리_옆의_벼는_흰_빛이_돌아도_누르지_않는다()
    {
        // 감자와 벼는 둘 다 흰 빛이 돈다 — 감자의 그림이 맞는 칸만 누른다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104));
        game.Nodes[(61, 100)] = ("어린벼", 2);          // 흰 빛만
        game.Nodes[(70, 105)] = ("감자", 4);            // 흰 빛 + 감자 그림
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Potato(60, 100), Potato(70, 104)], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Empty: 1, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(("감자", 4), (result.Got[0].Item, result.Got[0].Count));
        Assert.Equal([(61, 100)], game.Nodes.Keys);                     // 벼는 그대로 있다
        Assert.Contains(log, l => l.Contains("그림이 100% 맞아요", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 그림이_없는_재료는_흰_빛이_보여도_누르지_않는다()
    {
        // 감자 그림을 못 읽었거나(빈 목록) 그림이 없는 재료(새알)면 그 자리는 그냥 지나간다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104));
        game.Nodes[(60, 101)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap, sprites: NodeSprite.None);
        var result = await runner.RunAsync([Potato(60, 100), new GatherTarget(GatherKind.Legendary, "Bird Egg", 70, 104)], new Dictionary<GatherKind, int> { [GatherKind.Rare] = 20, [GatherKind.Legendary] = 5 });
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Empty: 2, Got.Count: 0 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(0, wrap.NodeTaps);
        Assert.Equal(2, game.Nodes.Count);
        Assert.Contains(log, l => l.Contains("알아보는 그림이 아직 없어서", StringComparison.Ordinal));
    }

    [Fact]
    public void 재료_그림은_제_그림에만_맞고_조금_가려도_알아본다()
    {
        var art = GatherRunnerTests.FakeGame.PotatoArt;
        var sprite = new NodeSprite("potato", art);
        Assert.Equal((88, 88), (sprite.Width, sprite.Height));
        Assert.InRange(sprite.Points, 2700, 2900);                      // 반지름 30 의 동그라미 (자홍색으로 비운 곳은 안 센다)

        var rgb = new byte[900 * 1600 * 3];
        for (int i = 0; i < rgb.Length; i += 3) (rgb[i], rgb[i + 1], rgb[i + 2]) = (104, 166, 104);
        void Stamp(int cx, int cy, int shade = 0, int coverRows = 0)
        {
            for (int y = 0; y < 88; y++)
                for (int x = 0; x < 88; x++)
                {
                    int o = (y * 88 + x) * 3, to = ((cy - 44 + y) * 900 + cx - 44 + x) * 3;
                    if (art.Rgb[o] == 255 && art.Rgb[o + 1] == 0 && art.Rgb[o + 2] == 255) continue;
                    bool covered = y - 14 < coverRows;                  // 위에서부터 그만큼을 다른 것(흰색)이 가린다
                    for (int c = 0; c < 3; c++) rgb[to + c] = covered ? (byte)250 : (byte)Math.Clamp(art.Rgb[o + c] + shade, 0, 255);
                }
        }
        Stamp(300, 700);                    // 그대로
        Stamp(500, 700, shade: 25);         // 조금 밝게 (누른 칸의 덮개)
        Stamp(700, 700, coverRows: 12);     // 위 5분의 1쯤 가림
        Stamp(300, 1000, coverRows: 40);    // 3분의 2쯤 가림
        var frame = new Picture(900, 1600, rgb);

        var exact = sprite.Probe(frame, 300 + 17, 700 - 23);            // 칸 가운데를 17 · 23점 잘못 짚어도
        Assert.Equal((300, 700, 1.0), (exact.X, exact.Y, exact.Share));
        Assert.True(sprite.Probe(frame, 500, 700) is { IsMatch: true, Share: 1.0 });
        var partly = sprite.Probe(frame, 700, 700);
        Assert.True(partly.IsMatch && partly.Share is > 0.75 and < 0.95, $"{partly.Share}");
        var mostly = sprite.Probe(frame, 300, 1000);
        Assert.True(!mostly.IsMatch && mostly.Share < NodeSprite.StillShare, $"{mostly.Share}");
        Assert.True(sprite.Probe(frame, 600, 1100).Share < 0.2);        // 빈 풀밭
        Assert.Equal(default, sprite.Probe(frame, 40, 700));            // 화면 끝에 걸리면 안 본다
        Assert.Equal("bird-egg", NodeSprite.FileName(" Bird Egg "));
    }

    [Fact]
    public void 바닥과_색이_비슷한_재료는_색을_더_좁게_본다()
    {
        // 12-20 안개의 나라: 초록 풀(아쿠아 댄서)의 그림이 풀밭 · 덤불에도 0.85 까지 맞았다 — 그 그림만 색 차이를 22 로 좁힌다
        Assert.Equal((22, NodeSprite.Tolerance, NodeSprite.Tolerance), (NodeSprite.ToleranceOf("aqua-dancer"), NodeSprite.ToleranceOf("potato"), NodeSprite.ToleranceOf("prickle-pear")));
        var art = new byte[88 * 88 * 3];
        for (int i = 0; i < art.Length; i += 3) (art[i], art[i + 1], art[i + 2]) = (255, 0, 255);
        for (int y = 20; y < 70; y++)
            for (int x = 30; x < 60; x++)
                (art[(y * 88 + x) * 3], art[(y * 88 + x) * 3 + 1], art[(y * 88 + x) * 3 + 2]) = (70, 150, 80);
        var picture = new Picture(88, 88, art);
        // 화면: 풀밭 (104, 166, 104) 위에 같은 풀 하나(300, 300) · 30씩 다른 초록 덩어리 하나(600, 300)
        var rgb = new byte[900 * 600 * 3];
        for (int i = 0; i < rgb.Length; i += 3) (rgb[i], rgb[i + 1], rgb[i + 2]) = (150, 200, 150);
        void Stamp(int cx, int cy, int shade)
        {
            for (int y = 20; y < 70; y++)
                for (int x = 30; x < 60; x++)
                {
                    int o = ((cy - 44 + y) * 900 + cx - 44 + x) * 3;
                    (rgb[o], rgb[o + 1], rgb[o + 2]) = ((byte)(70 + shade), (byte)(150 + shade), (byte)(80 + shade));
                }
        }
        Stamp(300, 300, 0);
        Stamp(600, 300, 30);
        var frame = new Picture(900, 600, rgb);
        var (narrow, wide) = (new NodeSprite("aqua-dancer", picture), new NodeSprite("potato", picture));
        Assert.True(narrow.Probe(frame, 300, 300) is { IsMatch: true, Share: 1.0 } && wide.Probe(frame, 300, 300) is { IsMatch: true, Share: 1.0 });
        Assert.True(wide.Probe(frame, 600, 300).IsMatch);                   // 보통 그림은 30 다른 색도 같은 것으로 친다
        Assert.True(narrow.Probe(frame, 600, 300).Share < 0.1);             // 좁게 보는 그림은 아니다
    }

    [Fact]
    public void 그림을_대_본_재료마다_자료_폴더에_그림이_있다()
    {
        var (sprites, problem) = NodeSprite.Load(Path.Combine(AppContext.BaseDirectory, "data"));
        Assert.Equal("", problem);
        foreach (string item in NodeSprite.Verified)
        {
            var sprite = NodeSprite.Of(sprites, item);
            Assert.True(sprite is { Width: 88, Height: 88, Points: > 1000 }, $"{item}: {sprite?.Points}");
        }
        // 빛을 맞춰 보는 그림(갑각밤)도 자료 폴더에 있고, 그 그림은 빛을 맞춰 보는 데만 쓴다
        foreach (string item in NodeSprite.LightCheck)
            Assert.True(NodeSprite.Of(sprites, item) is { Width: 88, Height: 88, Points: > 1000, ChecksLight: true } && !NodeSprite.Verified.Contains(item), item);
        Assert.False(NodeSprite.Of(sprites, "Potato")!.ChecksLight);
        // 가장 귀한 등급(세 나라)은 다 그림이 있다 — 빛만으로는 새알 · 문어를 못 알아본다 (12-21 · 12-22 실제 게임)
        foreach (string item in new[] { "Bird Egg", "Oasis Star", "Octopus" })
            Assert.True(NodeSprite.Verified.Contains(item) && NodeSprite.Of(sprites, item) is not null, item);
        // 폴더가 없으면 빈 목록 (까닭 없이) — 그림이 필요한 재료는 한 판이 시작을 거절한다
        Assert.Equal((0, ""), (NodeSprite.Load(Path.Combine(AppContext.BaseDirectory, "no-such-data")) is var (none, why) ? (none.Count, why) : default));
    }

    [Fact]
    public async Task 닫기가_한_번_안_먹어도_다시_눌러서_이어_간다()
    {
        // 실제로 「<」 를 일곱 번은 잘 닫다가 여덟 번째에 안 닫혀서 통째로 멈췄다
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104));
        game.Nodes[(60, 101)] = ("두두베리", 2);
        var wrap = new Wrap(game);
        int backs = 0;
        wrap.Swallow = (x, y, x2, y2) => game.Screen == "map" && IsBackPress(x, y) && ++backs == 1;
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Berry(60, 100)], Room);
        Assert.True(result is { End: GatherEnd.Done, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(2, backs);
        Assert.Contains(log, l => l.Contains("「<」 를 다시 눌러요", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 닫기가_끝내_안_먹으면_세_번만_누르고_멈추고_그_화면을_남긴다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104));
        game.Nodes[(60, 101)] = ("두두베리", 2);
        var wrap = new Wrap(game);
        int backs = 0;
        wrap.Swallow = (x, y, x2, y2) => game.Screen == "map" && IsBackPress(x, y) && ++backs > 0;
        var kept = new List<string>();
        var (runner, log) = Runner(game, wrap, kept: kept);
        var result = await runner.RunAsync([Berry(60, 100)], Room);
        Assert.True(result.End == GatherEnd.Lost, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Contains("「<」 를 3번 눌렀는데 큰 지도가 안 닫혀서 멈춰요", result.Why, StringComparison.Ordinal);
        Assert.Equal(GatherRunner.MaxDoorTaps, backs);
        Assert.Equal(0, wrap.NodeTaps);
        Assert.Equal(["lost"], kept);
    }

    [Fact]
    public async Task 미니맵이_한_번_안_먹어도_다시_눌러서_이어_간다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104));
        game.Nodes[(60, 101)] = ("두두베리", 2);
        var wrap = new Wrap(game);
        int minis = 0;
        wrap.Swallow = (x, y, x2, y2) => game.Screen == "world" && IsMinimapPress(x, y) && ++minis == 1;
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Berry(60, 100)], Room);
        Assert.True(result is { End: GatherEnd.Done, Got.Count: 1 }, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Equal(2, minis);
    }

    [Fact]
    public void 헷갈린_장면은_가장_새것_몇_장만_남긴다()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sxs-gather-shots-" + Guid.NewGuid().ToString("N"));
        try
        {
            var at = new DateTime(2026, 12, 19, 19, 15, 0);
            var shots = new GatherShots(dir, () => at, max: 3);
            var frame = new Picture(4, 2, new byte[4 * 2 * 3]);
            foreach (string tag in new[] { "empty", "node", "arrived", "lost/../x", "empty" })
            {
                shots.Keep(tag, frame);
                at = at.AddSeconds(7);
            }
            Assert.Equal(5, shots.Saved);
            // 빈 자리 장면과 그 밖은 따로 센다 — 빈 자리 둘 · 그 밖 셋이라 아직 하나도 안 지운다 (지우는 것은 아래 시험)
            Assert.Equal(["20261219-191500-001-empty.png", "20261219-191507-002-node.png", "20261219-191514-003-arrived.png", "20261219-191521-004-lostx.png", "20261219-191528-005-empty.png"],
                Directory.GetFiles(dir).Select(Path.GetFileName).Order(StringComparer.Ordinal));
            var back = Picture.Load(Path.Combine(dir, "20261219-191528-005-empty.png"));
            Assert.Equal((4, 2), (back.Width, back.Height));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 빈_자리_장면이_아무리_쌓여도_드문_장면은_밀려나지_않는다()
    {
        // 12-22: 문어 · 오아시스의 별을 처음 눌러 「캔 것을 못 읽음」 이 났는데, 그 장면이 뒤 판들의 빈 자리 장면 수십 장에 밀려 지워졌다
        string dir = Path.Combine(Path.GetTempPath(), "sxs-gather-shots-" + Guid.NewGuid().ToString("N"));
        try
        {
            var at = new DateTime(2026, 12, 22, 2, 36, 0);
            var shots = new GatherShots(dir, () => at, max: 3);
            var frame = new Picture(4, 2, new byte[4 * 2 * 3]);
            void Keep(string tag)
            {
                shots.Keep(tag, frame);
                at = at.AddSeconds(1);
            }
            Keep("before");
            Keep("unread");
            for (int i = 0; i < 50; i++) Keep("empty");
            var names = Directory.GetFiles(dir).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal).ToList();
            Assert.Equal(["20261222-023600-001-before.png", "20261222-023601-002-unread.png", "20261222-023649-050-empty.png", "20261222-023650-051-empty.png", "20261222-023651-052-empty.png"], names);
            // 드문 장면끼리는 그대로 가장 새것 몇 장만
            for (int i = 0; i < 3; i++) Keep("lost");
            names = Directory.GetFiles(dir).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal).ToList();
            Assert.Equal(3, names.Count(n => !n.EndsWith("-empty.png", StringComparison.Ordinal)));
            Assert.Equal(3, names.Count(n => n.EndsWith("-empty.png", StringComparison.Ordinal)));
            Assert.DoesNotContain("20261222-023600-001-before.png", names);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static readonly IReadOnlyDictionary<GatherKind, int> Room = new Dictionary<GatherKind, int> { [GatherKind.Rare] = 20, [GatherKind.Epic] = 10 };

    private static GatherTarget Potato(int x, int y) => new(GatherKind.Rare, "Potato", x, y);

    [Fact]
    public async Task 미니맵을_누른_뒤_기다리는_중에_멈추면_멈춘_것으로_적는다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104));
        game.Nodes[(60, 101)] = ("감자", 4);
        var wrap = new Wrap(game) { StaleAfterPress = 1 };
        var (runner, log) = Runner(game, wrap, stop: () => wrap.Sent.Count >= 1);
        var result = await runner.RunAsync([Potato(60, 100)], Room);
        Assert.True(result.End == GatherEnd.Stopped, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Single(wrap.Sent);
    }

    [Fact]
    public async Task 지도를_눌러도_네모가_안_오면_자리마다_세_번까지만_누르고_세_자리째에_멈춘다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((70, 104), (75, 112), (66, 92), (82, 100)), hero: (60, 100));
        var wrap = new Wrap(game);
        wrap.Swallow = (x, y, x2, y2) => game.Screen == "map" && Math.Abs(x2 - x) + Math.Abs(y2 - y) <= 30 && !IsBackPress(x, y);       // 지도 누르기가 안 먹는다
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Potato(70, 104), Potato(75, 112), Potato(66, 92), Potato(82, 100)], Room);
        Assert.True(result is { End: GatherEnd.Lost, Visited: GatherRunner.MaxSkipped }, $"{result.End} {result.Visited} {result.Why}\n{string.Join("\n", log)}");
        Assert.Contains("못 맞춰서 멈춰요", result.Why, StringComparison.Ordinal);
        Assert.True(wrap.MapTaps <= GatherRunner.MaxSkipped * GatherRunner.MaxMapTaps, $"지도 누르기 {wrap.MapTaps}번");
        Assert.Equal(0, wrap.NodeTaps);
    }

    [Fact]
    public async Task 재료_옆에_서_있다가_거절당하면_캔_것으로_치지_않고_다시_누른다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (61, 101));         // RefuseFirst: 첫 누르기는 거절
        game.Nodes[(60, 101)] = ("감자", 4);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Potato(60, 100)], Room);
        Assert.True(result is { End: GatherEnd.Done, Unread: 0, Got.Count: 1 }, $"{result.End} got={result.Got.Count} unread={result.Unread}\n{string.Join("\n", log)}");
        Assert.Empty(game.Nodes);
        Assert.Equal(2, wrap.NodeTaps);
    }

    [Fact]
    public async Task 다시_누르려는데_재료가_사라졌으면_그_자리를_더_누르지_않는다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (57, 104));
        game.Nodes[(60, 101)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        var wrap = new Wrap(game);
        bool taken = false;
        wrap.Swallow = (x, y, x2, y2) =>
        {
            // 첫 재료를 누르는 순간 다른 사람이 캐 갔다 (누르기도 안 먹는다)
            if (taken || game.Screen != "world" || IsMinimapPress(x, y)) return false;
            taken = true;
            game.Nodes.Remove((60, 101));
            return true;
        };
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Potato(60, 100), Potato(70, 104)], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Empty: 1, Got.Count: 1 }, $"{result.End} v={result.Visited} e={result.Empty} got={result.Got.Count}\n{string.Join("\n", log)}");
        Assert.Contains(log, l => l.Contains("재료가 사라졌어요", StringComparison.Ordinal));
        Assert.Empty(game.Nodes);
    }

    [Fact]
    public async Task 자리_옆의_다른_재료를_캐면_그_등급의_수에는_넣지_않는다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (60, 104)) { RefuseFirst = false };
        // 같은 파란 빛이 도는 다른 것(지어낸 이름)을 캤을 때 — 두두베리는 게임에서 확인한 이름이라, 다른 이름이 캐지면 다른 것을 캔 것이다 → 한도에서 빼지 않는다
        // (표에도 지도 자료에도 없는 것이어도 그렇다 — 안개의 나라의 조개)
        game.Nodes[(61, 100)] = ("블루베리", 3);
        game.Nodes[(70, 104)] = ("두두베리", 2);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Berry(60, 100), Berry(70, 104)], new Dictionary<GatherKind, int> { [GatherKind.Epic] = 1 });
        Assert.True(result is { End: GatherEnd.Done, Visited: 2 }, string.Join("\n", log));
        Assert.Equal(["블루베리x3", "두두베리x2"], result.Got.Select(g => $"{g.Item}x{g.Count}"));
        Assert.Contains(log, l => l.Contains("이름이 달라서 이 등급의 수에는 안 넣어요", StringComparison.Ordinal));
        Assert.True(GatherRunner.SameItem("두두베리", "두두베리") && GatherRunner.SameItem("통통한두두베리", "통통한 두두베리") && !GatherRunner.SameItem("벼", "감자") && !GatherRunner.SameItem("", "감자"));
    }

    [Fact]
    public async Task 띠의_받침만_잘못_읽은_이름은_그_자리의_재료로_센다()
    {
        // 12-22 실제 게임 (바위의 나라): 갑각밤을 캤는데 띠를 「가가밤」 으로 읽어서, 다른 재료로 치고 남은 수를 안 줄였다 · 끝 글에도 「가가밤 2개」.
        // 옆에서 캔 다른 재료(그날은 사막 장미 「로즈로즈」 · 여기선 파란 빛이 돌게 지어낸 「로즈베리」)는 그대로 다른 재료다.
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (60, 104)) { RefuseFirst = false };
        game.Nodes[(61, 100)] = ("로즈베리", 4);
        game.Nodes[(70, 104)] = ("둗두베리", 2);         // 두두베리를 받침이 붙게 읽음
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Berry(60, 100), Berry(70, 104)], new Dictionary<GatherKind, int> { [GatherKind.Epic] = 1 });
        Assert.True(result is { End: GatherEnd.Done, Visited: 2 }, string.Join("\n", log));
        Assert.True(result.Got.Select(g => $"{g.Item}x{g.Count}").SequenceEqual(["로즈베리x4", "두두베리x2"]), string.Join("\n", log));
        Assert.Contains(log, l => l.Contains("캤어요: 두두베리 x2 (이 등급 남은 수 0 · 띠는 「둗두베리」 로 읽힘)", StringComparison.Ordinal));
        Assert.Contains(log, l => l.Contains("캤어요: 로즈베리 x4 — 이 자리의 재료(두두베리)와 이름이 달라서", StringComparison.Ordinal));

        Assert.True(GatherRunner.SameItem("가가밤", "갑각밤"));
        Assert.True(GatherRunner.Misread("가 가밤", "갑각밤"));
        Assert.False(GatherRunner.SameItem("로즈로즈", "갑각밤"));
        Assert.False(GatherRunner.SameItem("가지밤", "갑각밤"));        // 가운뎃소리가 다르면 다른 것
        Assert.False(GatherRunner.SameItem("가시열매", "선인장 열매"));
        Assert.False(GatherRunner.SameItem("꽃잎어", "꽃잎 물고기"));
        Assert.False(GatherRunner.Misread("갑각밤", "갑각밤"));         // 똑같으면 잘못 읽은 것이 아니다
        Assert.False(GatherRunner.Misread("가", "각"));                  // 한 글자는 안 본다
        Assert.False(GatherRunner.Misread("AB", "AC"));                 // 한글이 없으면 안 본다
    }

    private static GatherTarget Nut(int x, int y) => new(GatherKind.Epic, "Chestnut", x, y);

    [Fact]
    public async Task 갑각밤은_파란_빛_아래가_갑각밤_그림일_때만_누른다()
    {
        // 12-22 실제 게임 (바위의 나라): 갑각밤 자리 옆에 같은 파란 빛이 도는 사막 장미(「로즈로즈」 · 지도 자료에 없다)가 있어서 그것을 캤다.
        // 갑각밤의 그림은 빛을 맞춰 보는 데만 쓴다 — 빛이 없는 곳에서 그림만으로는 찾지 않는다 (갈색 바위에도 걸린다).
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (60, 104)) { RefuseFirst = false };
        game.Nodes[(61, 100)] = ("로즈로즈", 4);
        game.Nodes[(70, 104)] = ("갑각밤", 2);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Nut(60, 100), Nut(70, 104)], new Dictionary<GatherKind, int> { [GatherKind.Epic] = 2 });
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Empty: 1 }, string.Join("\n", log));
        Assert.True(result.Got.Select(g => $"{g.Item}x{g.Count}").SequenceEqual(["갑각밤x2"]), string.Join("\n", log));
        Assert.Contains(log, l => l.Contains("빛은 보였는데 갑각밤 그림과", StringComparison.Ordinal));
        Assert.Contains(log, l => l.Contains("그림 100%", StringComparison.Ordinal));
        Assert.Equal(("로즈로즈", 4), game.Nodes[(61, 100)]);         // 장미는 그대로
        Assert.True(NodeSprite.LightCheck.Contains("Chestnut") && !NodeSprite.Verified.Contains("Chestnut"));
    }

    private static GatherTarget Solberry(int x, int y) => new(GatherKind.Epic, "Solberry", x, y);

    /// <summary>자리 둘을 비우고, 다른 재료 층 둘(감자 · 지어낸 「달베리」)을 둔 나라.</summary>
    private static GatherKingdom WithOthers() => GatherRunnerTests.Kingdom((60, 100), (70, 104)) with
    {
        Layers = [new GatherLayer(GatherKind.Rare, "Potato", null, 240, 420, 20, [], [], []), new GatherLayer(GatherKind.Epic, "달베리", null, 240, 420, 20, [], [], [])],
    };

    [Fact]
    public async Task 이름을_짐작한_재료는_캔_이름이_달라도_다른_재료가_아니면_그_등급의_수에_넣는다()
    {
        // 12-21 실제 게임: 안개의 나라에서 「꽃잎어x2」 를 세 번 캤는데, 우리 표에는 그 재료가 「꽃잎 물고기」 로 적혀 있어서
        // 「이름이 달라서 이 등급의 수에는 안 넣어요」 라며 남은 수를 하나도 안 줄였다 (하루 한도를 넘겨 돌게 된다).
        // 우리 이름이 짐작인 재료(솔베리 — 게임에서 본 적 없다)의 자리에서, 이 나라의 어느 재료 이름도 아닌 것이 캐지면 표가 틀린 것으로 보고 그 자리의 재료로 센다.
        Assert.False(GatherNames.Confirmed("Solberry"));
        var game = new GatherRunnerTests.FakeGame(WithOthers(), hero: (60, 104)) { RefuseFirst = false };
        game.Nodes[(61, 100)] = ("햇살베리", 3);        // 표에 없는 이름 (지어낸 것)
        game.Nodes[(70, 104)] = ("햇살베리", 2);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Solberry(60, 100), Solberry(70, 104)], new Dictionary<GatherKind, int> { [GatherKind.Epic] = 1 });
        Assert.True(result is { End: GatherEnd.Done, Visited: 1 }, string.Join("\n", log));
        Assert.Equal(["햇살베리x3"], result.Got.Select(g => $"{g.Item}x{g.Count}"));
        Assert.Contains(log, l => l.Contains("이 등급 남은 수 0 · 우리 표의 이름은 「솔베리」", StringComparison.Ordinal));
        Assert.Equal(("햇살베리", 2), game.Nodes[(70, 104)]);        // 한도가 찼으니 둘째 자리는 안 캔다
    }

    [Fact]
    public async Task 이름을_짐작한_재료의_자리에서도_이_나라의_다른_재료를_캐면_수에_넣지_않는다()
    {
        var game = new GatherRunnerTests.FakeGame(WithOthers(), hero: (60, 104)) { RefuseFirst = false };
        game.Nodes[(61, 100)] = ("달베리", 3);          // 이 나라의 다른 재료 (층에 있다)
        game.Nodes[(70, 104)] = ("솔베리", 2);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Solberry(60, 100), Solberry(70, 104)], new Dictionary<GatherKind, int> { [GatherKind.Epic] = 1 });
        Assert.True(result is { End: GatherEnd.Done, Visited: 2 }, string.Join("\n", log));
        Assert.Equal(["달베리x3", "솔베리x2"], result.Got.Select(g => $"{g.Item}x{g.Count}"));
        Assert.Contains(log, l => l.Contains("이름이 달라서 이 등급의 수에는 안 넣어요", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 큰_지도_위에_어두운_창이_뜨면_지도로_보지_않고_멈춘다()
    {
        // 지도 점수는 어두운 칸을 안 본다 (안 가 본 구역이 어둡게 덮여서) → 어두운 창이 지도를 덮어도 점수로는 지도다.
        // 그대로 두면 네모가 안 옮겨졌다고 보고 창 위를 지도인 줄 알고 또 누른다. 방금 밝던 칸이 어두워진 것으로 알아채고 아무것도 누르지 않는다.
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (68, 104)), hero: (60, 104)) { RefuseFirst = false, PanelOnMapTap = true };
        game.Nodes[(68, 104)] = ("감자", 4);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Potato(68, 104)], Room);
        Assert.True(game.PanelOpen, string.Join("\n", log));
        Assert.True(result.End == GatherEnd.Lost, $"{result.End} {result.Why}\n{string.Join("\n", log)}");
        Assert.Matches(@"지도를 눌렀더니 다른 화면이 나와서 멈춰요 \(큰 지도 위에 다른 창이 뜬 것 같아요 — 밝던 칸 \d+개가 어둡게 가려졌어요\)", result.Why);
        Assert.Equal(0, game.PanelPresses);
        Assert.Equal(("감자", 4), game.Nodes[(68, 104)]);
    }

    [Fact]
    public async Task 재료가_눌러도_안_캐져서_그만두면_다_돌았다고_하지_않는다()
    {
        var at = new[] { (60, 100), (70, 104), (80, 100), (90, 104), (100, 100) };
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom(at), hero: (60, 104)) { RefuseFirst = false };
        foreach (var a in at) game.Nodes[a] = ("감자", 4);
        var wrap = new Wrap(game);
        wrap.Swallow = (x, y, x2, y2) => game.Screen == "world" && !IsMinimapPress(x, y);         // 재료 누르기가 안 먹는다
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([.. at.Select(a => Potato(a.Item1, a.Item2))], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 2, Got.Count: 0 }, $"{result.End} {result.Visited}\n{string.Join("\n", log)}");
        Assert.True(result.Why.Contains("감자: 두 번 이어서 못 캐서 그만했어요", StringComparison.Ordinal), $"why=[{result.Why}] taps={wrap.NodeTaps}\n{string.Join("\n", log)}");
        Assert.True(wrap.NodeTaps <= 2 * GatherRunner.MaxNodeTaps, $"재료 누르기 {wrap.NodeTaps}번");
        Assert.StartsWith("끝났어요 — 캔 것이 없어요", GatherAutoViews.EndLine(result), StringComparison.Ordinal);
        var card = GatherAutoViews.Build(game.Kingdom, [Potato(60, 100)], "", new MacroSnapshot(false, false, null, null, "", [], 0, 1) { Kind = MacroKind.Gather }, true, false,
            new GatherLast(new GatherRun(GatherStart.Ran, result), "", DateTime.Now), true);
        Assert.True(card is { State: "done", Pill: "끝났어요", Title: "캔 것이 없어요" } && card.Sub.Contains("감자: 두 번 이어서 못 캐서 그만했어요", StringComparison.Ordinal), $"{card.State} | {card.Pill} | {card.Title} | {card.Sub}");
    }

    [Fact]
    public async Task 보기만_하는_판은_감싸지_않은_에뮬레이터를_받아도_아무것도_보내지_않는다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100)), hero: (57, 104));
        game.Nodes[(60, 101)] = ("감자", 4);
        var wrap = new Wrap(game);
        var (runner, _) = Runner(game, wrap, press: false);
        var result = await runner.RunAsync([Potato(60, 100)], Room);
        Assert.Equal(GatherEnd.LookOnly, result.End);
        Assert.Empty(wrap.Sent);
    }

    [Fact]
    public void 누를_점이_눌러도_되는_곳을_벗어나는_재료는_누르지_않는다()
    {
        Assert.True(GatherRunner.WorldTappable(450, 1205) && !GatherRunner.NodeTappable(450, 1221));      // 칸 가운데는 안쪽이어도 빛은 아래 단추 쪽
        Assert.True(GatherRunner.WorldTappable(739, 570) && !GatherRunner.NodeTappable(755, 554));        // 미니맵 쪽
        Assert.True(GatherRunner.NodeTappable(450, 800));
        // 큰 지도: 가운데 쪽에서만 누른다 (네모가 통째로 보이게)
        Assert.True(GatherRunner.MapTappable(600, 400) && !GatherRunner.MapCentral(600, 400) && GatherRunner.MapCentral(450, 800));
    }
}
