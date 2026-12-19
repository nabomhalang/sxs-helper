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

    private static (GatherRunner Runner, List<string> Log) Runner(GatherRunnerTests.FakeGame game, IEmulator emulator, Func<bool>? stop = null, bool press = true)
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
            Press = press,
            StopRequested = stop ?? (() => false),
        });
        return (runner, log);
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
    public async Task 다시_누르려는데_재료의_빛이_사라졌으면_그_자리를_더_누르지_않는다()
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
        Assert.Contains(log, l => l.Contains("빛이 사라졌어요", StringComparison.Ordinal));
        Assert.Empty(game.Nodes);
    }

    [Fact]
    public async Task 자리_옆의_다른_재료를_캐면_그_등급의_수에는_넣지_않는다()
    {
        var game = new GatherRunnerTests.FakeGame(GatherRunnerTests.Kingdom((60, 100), (70, 104)), hero: (60, 104)) { RefuseFirst = false };
        game.Nodes[(61, 100)] = ("벼", 3);
        game.Nodes[(70, 104)] = ("감자", 4);
        var wrap = new Wrap(game);
        var (runner, log) = Runner(game, wrap);
        var result = await runner.RunAsync([Potato(60, 100), Potato(70, 104)], new Dictionary<GatherKind, int> { [GatherKind.Rare] = 1 });
        Assert.True(result is { End: GatherEnd.Done, Visited: 2 }, string.Join("\n", log));
        Assert.Equal(["벼x3", "감자x4"], result.Got.Select(g => $"{g.Item}x{g.Count}"));
        Assert.Contains(log, l => l.Contains("이름이 달라서 이 등급의 수에는 안 넣어요", StringComparison.Ordinal));
        Assert.True(GatherRunner.SameItem("두두베리", "두두베리") && GatherRunner.SameItem("통통한두두베리", "통통한 두두베리") && !GatherRunner.SameItem("벼", "감자") && !GatherRunner.SameItem("", "감자"));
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
