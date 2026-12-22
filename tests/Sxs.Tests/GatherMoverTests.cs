using Sxs.Core.Emulators;
using Sxs.Core.Gather;
using Sxs.Core.Maps;
using Sxs.Core.Run;
using Sxs.Core.Vision;
using Xunit;
using static Sxs.Tests.GatherRunnerTests;

namespace Sxs.Tests;

/// <summary>나라 단추 찾기 · 지금 어느 나라인가 (지어낸 게임 · 지어낸 그림).</summary>
public sealed class GatherPlaceTests
{
    [Theory]
    [InlineData(11, "숲의 나라 16 (25, 125)")]
    [InlineData(12, "", "바위의나라 9 (136,101)")]
    [InlineData(14, "비늘의 나라 3 (1, 2)")]
    [InlineData(null, "해변 부락 (102, 192)")]
    [InlineData(null, "숲의 나라 1", "안개의 나라 1")]        // 두 나라가 섞여 읽히면 모르는 것
    [InlineData(null)]
    public void 글에서_나라를_읽는다(int? id, params string[] texts) => Assert.Equal(id, GatherNames.KingdomIn(texts));

    /// <summary>큰 지도 아래 단추 줄만 있는 화면: 초심의 섬 · 숲 · 바위 · 안개 (· 다섯째) — 줄의 자리와 글자 크기를 바꿀 수 있다.</summary>
    private static Picture RowFrame(int left, double scale = 1, params int[] ids)
    {
        var rgb = new byte[900 * 1600 * 3];
        new Random(3).NextBytes(rgb);
        for (int i = 0; i < rgb.Length; i++) rgb[i] = (byte)(40 + rgb[i] / 8);
        for (int n = 0; n < ids.Length; n++)
        {
            var label = FakeGame.Label(ids[n]);
            int w = (int)(100 * scale), h = (int)(24 * scale), x0 = left + n * FakeGame.RowStep - w / 2;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    for (int c = 0; c < 3; c++)
                        rgb[((1503 + y) * 900 + x0 + x) * 3 + c] = label.Rgb[((int)(y / scale) * 100 + (int)(x / scale)) * 3 + c];
        }
        return new Picture(900, 1600, rgb);
    }

    [Fact]
    public void 나라_단추를_글자로_찾는다()
    {
        var frame = RowFrame(414, 1, 0, 11, 12, 13);
        Assert.Equal((543, 1515), NationRow.Find(frame, FakeGame.Labels[11]));
        Assert.Equal((672, 1515), NationRow.Find(frame, FakeGame.Labels[12]));
        Assert.Equal((801, 1515), NationRow.Find(frame, FakeGame.Labels[13]));
    }

    [Fact]
    public void 나라가_늘어_줄이_밀려도_찾는다()
    {
        var frame = RowFrame(414 - FakeGame.RowStep, 1, 0, 11, 12, 13, 14);
        Assert.Equal((414, 1515), NationRow.Find(frame, FakeGame.Labels[11]));
        Assert.Equal((672, 1515), NationRow.Find(frame, FakeGame.Labels[13]));
    }

    [Fact]
    public void 단추가_없거나_크기가_다르면_못_찾는다()
    {
        Assert.Null(NationRow.Find(RowFrame(414, 1, 0, 11, 12), FakeGame.Labels[13]));
        Assert.Null(NationRow.Find(RowFrame(414, 0.9, 0, 11, 12, 13), FakeGame.Labels[12]));
        Assert.Null(NationRow.Find(RowFrame(414, 1, 0, 11, 11, 13), FakeGame.Labels[11]));        // 같은 글자가 둘이면 고르지 않는다
    }

    [Fact]
    public void 저장소의_단추_그림을_읽는다()
    {
        var labels = NationRow.Load(Paint.DataDir);
        Assert.Equal(GatherRoutes.Nations, labels.Keys.Order());
        Assert.All(labels.Values, p => Assert.Equal((100, 24), (p.Width, p.Height)));
        Assert.Empty(NationRow.Load(Path.Combine(Paint.DataDir, "없는-폴더")));
    }

    [Fact]
    public async Task 글에_나라가_있으면_아무것도_안_누른다()
    {
        var game = Journey.Game();
        var place = await Journey.Mover(game).Mover.WhereAsync(default);
        Assert.Equal(11, place.Nation);
        Assert.Empty(game.Presses);
    }

    [Fact]
    public async Task 글에_나라가_없는_곳이면_큰_지도로_본다()
    {
        var game = Journey.Game();
        game.Arrive(game.Row[2], (60, 100));
        game.Place = "해변 부락";
        var place = await Journey.Mover(game).Mover.WhereAsync(default);
        Assert.Equal(13, place.Nation);
        Assert.Equal(["world:tap"], game.Presses.Select(p => p[..p.LastIndexOf(':')]));        // 미니맵 한 번
    }

    [Fact]
    public async Task 다른_나라의_지도를_열어_둔_채면_닫고_본다()
    {
        var game = Journey.Game();
        await game.PressAsync(770, 222, 770, 222, 80);
        await game.PressAsync(414 + 2 * FakeGame.RowStep, 1515, 414 + 2 * FakeGame.RowStep, 1515, 80);        // 바위 지도만 열어 봤다
        game.Presses.Clear();
        var place = await Journey.Mover(game).Mover.WhereAsync(default);
        Assert.Equal(11, place.Nation);
        Assert.Equal("world", game.Screen);
    }

    [Fact]
    public async Task 보기만_하는_판이면_미니맵도_안_누른다()
    {
        var game = Journey.Game();
        game.Place = "해변 부락";
        var place = await Journey.Mover(game, press: false).Mover.WhereAsync(default);
        Assert.Null(place.Nation);
        Assert.True(place.LookOnly);
        Assert.Empty(game.Presses);
    }
}

/// <summary>세 나라가 있는 지어낸 게임과 거기서 도는 부품들.</summary>
internal static class Journey
{
    /// <summary>숲(새알) · 바위(오아시스 별) · 안개(문어) — 재료 자리는 나라마다 (60, 100) 둘레. 캐릭터는 숲에 있다.</summary>
    public static FakeGame Game()
    {
        var game = new FakeGame(Kingdom(11, "Verdantglade", 5, '.', (60, 100), (66, 104), (72, 108)), (57, 104)) { RefuseFirst = false };
        game.Row.Add(game.Here);
        game.Row.Add(new FakeGame.Nation(Kingdom(12, "Cinder Ridge", 6, '.', (60, 100), (66, 104), (72, 108)), "바위의 나라 9"));
        game.Row.Add(new FakeGame.Nation(Kingdom(13, "Aqualis", 7, '.', (60, 100), (66, 104), (72, 108)), "안개의 나라 4"));
        foreach (var nation in game.Row) nation.Portals.Add((58, 108));
        return game;
    }

    private sealed class Held(Action released) : IDisposable
    {
        public void Dispose() => released();
    }

    /// <summary>이어서 도는 한 판에 필요한 것들. 잠금은 Locks 에 잡은 수 · 놓은 수를 센다.</summary>
    public sealed class Trip
    {
        public required FakeGame Game;
        public required GatherRequest Request;
        public readonly VirtualClock Clock = new(new DateTime(2026, 12, 23, 9, 0, 0));
        public readonly List<string> Log = [];
        public readonly List<GatherTripStep> Steps = [];
        public int Taken, Released;
        /// <summary>기록이 한 줄 적힐 때마다 (그 순간 게임을 바꾸는 데 쓴다).</summary>
        public Action<string>? OnLine;
        public bool Stop;
        public string Text => string.Join("\n", Log);

        public Task<GatherTripRun> Run(params GatherStop[] stops) => GatherTrip.RunAsync(Request, stops);

        /// <summary>「○○의 나라로 옮겨 주세요」 라고 하면 그 나라로 손으로 옮긴다 (찍는 화면 두 장 뒤).</summary>
        public Trip MovedByHand()
        {
            OnLine += line =>
            {
                if (!line.Contains("옮겨 주세요", StringComparison.Ordinal)) return;
                Game.MoveTo = Game.Row.Single(n => line.Contains(GatherNames.Kingdom(n.Kingdom).Full, StringComparison.Ordinal));
                Game.MoveAtShot = Game.Shots + 2;
            };
            return this;
        }
    }

    public static Trip NewTrip(FakeGame game, bool press = true)
    {
        Trip trip = null!;
        trip = new Trip
        {
            Game = game,
            Request = new GatherRequest
            {
                Kingdom = game.Kingdom, Spots = [], Room = new Dictionary<GatherKind, int>(),
                WorldMark = game.Mark, WorldMark2 = game.Mark2, WorldMark3 = game.Mark3, InviteMark = game.InviteMark, Sprites = FakeGame.Sprites,
                Emulator = game, Reader = game, Clock = new VirtualClock(default), Random = new SystemRandom(1), Say = _ => { }, Press = press,
                TakeLock = () => null, NationLabels = FakeGame.Labels,
            },
        };
        trip.Request = trip.Request with
        {
            Clock = trip.Clock,
            StopRequested = () => trip.Stop,
            Say = line =>
            {
                trip.Log.Add(line);
                trip.OnLine?.Invoke(line);
            },
            TakeLock = () =>
            {
                trip.Taken++;
                return new Held(() => trip.Released++);
            },
            OnStep = trip.Steps.Add,
        };
        return trip;
    }

    /// <summary>그 나라에서 캘 자리들 (재료도 그 칸에 놓는다).</summary>
    public static GatherStop Stop(FakeGame game, int nation, params (int X, int Y)[] at)
    {
        var n = game.Row.Single(r => r.Kingdom.Id == nation);
        var (english, korean) = nation switch { 11 => ("Bird Egg", "새알"), 12 => ("Oasis Star", "오아시스 별"), _ => ("Octopus", "문어") };
        foreach (var spot in at) n.Nodes[spot] = (korean, 1);
        return new GatherStop(n.Kingdom, [.. at.Select(s => new GatherTarget(GatherKind.Legendary, english, s.X, s.Y))], new Dictionary<GatherKind, int> { [GatherKind.Legendary] = 5 });
    }

    public static (GatherMover Mover, List<string> Log, VirtualClock Clock) Mover(FakeGame game, bool press = true, Func<bool>? stop = null)
    {
        var log = new List<string>();
        var clock = new VirtualClock(new DateTime(2026, 12, 23, 9, 0, 0));
        var parts = new GatherParts
        {
            Emulator = game, Clock = clock, Random = new SystemRandom(1), Say = log.Add, Reader = game, Kingdom = game.Row[0].Kingdom,
            WorldMark = game.Mark, WorldMark2 = game.Mark2, WorldMark3 = game.Mark3, InviteMark = game.InviteMark,
            Press = press, StopRequested = stop ?? (() => false), Sprites = FakeGame.Sprites,
        };
        return (new GatherMover(parts, [.. game.Row.Select(n => n.Kingdom)], FakeGame.Labels), log, clock);
    }
}
