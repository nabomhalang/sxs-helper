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

/// <summary>다른 나라로 스스로 옮기기: 큰 지도 → 나라 단추 → 차원문 표시 → 「전송」. 생각과 다르면 더 안 누르고 손으로 옮기기를 기다린다.</summary>
public sealed class GatherMoverTests
{
    /// <summary>GoAsync 를 돌린다. 손으로 옮기기를 기다리기 시작하면 (asked) 그때까지 누른 수를 적어 두고 멈춘다.</summary>
    private static async Task<(MoveEnd End, bool Asked, int After, List<string> Log)> Go(FakeGame game, int to, int? only = null)
    {
        bool asked = false;
        int before = 0;
        var (mover, log, _) = Journey.Mover(game, stop: () => asked, only: only);
        var (end, _) = await mover.GoAsync(game.Row.Single(n => n.Kingdom.Id == to).Kingdom, _ => (asked, before) = (true, game.Presses.Count), default);
        return (end, asked, game.Presses.Count - before, log);
    }

    private static string[] Taps(FakeGame game) => [.. game.Presses.Select(p => p[..p.LastIndexOf(':')])];
    private static (int X, int Y) At(string press) => press[(press.LastIndexOf(':') + 1)..].Split(',') is var p ? (int.Parse(p[0]), int.Parse(p[1])) : default;

    [Fact]
    public async Task 나라_단추_차원문_전송_차례로_눌러_옮긴다()
    {
        var game = Journey.Game();
        var (end, asked, _, log) = await Go(game, 12);
        Assert.True(end == MoveEnd.There && !asked, string.Join("\n", log));
        Assert.Equal((12, "world"), (game.Here.Kingdom.Id, game.Screen));
        Assert.Equal(["world:tap", "map:tap", "map:tap", "gate:tap"], Taps(game));
        var (button, send) = (At(game.Presses[1]), At(game.Presses[3]));
        Assert.True(Math.Abs(button.X - 672) <= 15 && Math.Abs(button.Y - 1515) <= 10, game.Presses[1]);
        Assert.True(Math.Abs(send.X - 450) <= 20 && Math.Abs(send.Y - 1142) <= 20, game.Presses[3]);
    }

    [Fact]
    public async Task 고르지_않은_나라에서도_옮겨_간다()
    {
        var game = Journey.Game();
        var (end, asked, _, log) = await Go(game, 13, only: 13);        // 숲에 서 있는데 숲은 안 골랐다 (숲의 지도는 못 읽는다)
        Assert.True(end == MoveEnd.There && !asked, string.Join("\n", log));
        Assert.Equal(13, game.Here.Kingdom.Id);
    }

    [Fact]
    public async Task 전송이_한_번_안_먹으면_창이_그대로일_때만_다시_누른다()
    {
        var game = Journey.Game();
        game.GateStuck = 1;
        var (end, _, _, log) = await Go(game, 12);
        Assert.True(end == MoveEnd.There, string.Join("\n", log));
        Assert.Equal(2, Taps(game).Count(t => t == "gate:tap"));
    }

    [Fact]
    public async Task 차원문이_화면_밖이면_지도를_끌어서_찾는다()
    {
        var game = Journey.Game();
        game.Row[1].Portals.Clear();
        game.Row[1].Portals.Add((120, 120));        // 나라 가운데 — 지도는 (60, 100) 에서 열린다
        var (end, asked, _, log) = await Go(game, 12);
        Assert.True(end == MoveEnd.There && !asked, string.Join("\n", log));
        Assert.Contains("map:drag", Taps(game));
    }

    [Theory]
    [InlineData("단추가 없다")]
    [InlineData("지도가 안 바뀐다")]
    [InlineData("다른 창이 뜬다")]
    [InlineData("단추에 다른 글자가 적혀 있다")]
    [InlineData("차원문이 하나도 없다")]
    [InlineData("불러오기가 안 끝난다")]
    public async Task 생각과_다르면_더_안_누르고_손으로_옮기기를_기다린다(string how)
    {
        var game = Journey.Game();
        var to = game.Row[1];
        if (how == "단추가 없다") game.Row.RemoveAt(1);
        else if (how == "지도가 안 바뀐다") game.RowStuck = true;
        else if (how == "다른 창이 뜬다") game.GateOdd = true;
        else if (how == "단추에 다른 글자가 적혀 있다") game.GateOther = true;
        else if (how == "차원문이 하나도 없다") to.Portals.Clear();
        else game.LoadShots = 100_000;

        bool asked = false;
        int before = 0;
        var (mover, log, _) = Journey.Mover(game, stop: () => asked);
        await mover.GoAsync(to.Kingdom, _ => (asked, before) = (true, game.Presses.Count), default);
        Assert.True(asked, string.Join("\n", log));
        Assert.Equal(before, game.Presses.Count);
        Assert.Equal(how == "불러오기가 안 끝난다" ? 1 : 0, Taps(game).Count(t => t == "gate:tap"));
        Assert.DoesNotContain("portal:tap", Taps(game));        // 모르는 창에서는 하나도 안 누른다
        Assert.InRange(game.Presses.Count, 1, 12);
        Assert.Contains(log, l => l.Contains("스스로 못 옮겼어요", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 전송을_누르기_전에_멈추면_안_누른다()
    {
        var game = Journey.Game();
        bool stop = false;
        game.OnPress = (_, _) => stop |= Taps(game).Length == 3;        // 차원문 표시를 누른 순간
        var (mover, log, _) = Journey.Mover(game, stop: () => stop);
        var (end, _) = await mover.GoAsync(game.Row[1].Kingdom, _ => Assert.Fail("기다리면 안 돼요"), default);
        Assert.True(end == MoveEnd.Stopped, string.Join("\n", log));
        Assert.DoesNotContain("gate:tap", Taps(game));
        Assert.Equal(11, game.Here.Kingdom.Id);
    }

    [Fact]
    public async Task 초대_창이_떠_있으면_사라진_뒤에_누른다()
    {
        var game = Journey.Game();
        (game.InviteAtShot, game.InviteShots) = (3, 6);
        var (end, _, _, log) = await Go(game, 12);
        Assert.True(end == MoveEnd.There && game.InviteSeen > 0, string.Join("\n", log));
        Assert.Equal(0, game.InvitePresses);
    }

    [Fact]
    public async Task 끌어도_새로_보일_것이_없으면_지도를_더_안_만진다()
    {
        var game = Journey.Game();
        game.Row[1].Portals.Clear();
        var (_, asked, _, log) = await Go(game, 12);
        Assert.True(asked, string.Join("\n", log));
        var drags = log.Where(l => l.Contains("지도 끌기", StringComparison.Ordinal)).Select(l => System.Text.RegularExpressions.Regex.Matches(l, @"-?\d+").Select(m => int.Parse(m.Value)).ToArray()).ToList();
        // 거의 제자리인 끌기는 누르기와 같다 — 거기에 무엇이 있는지 안 보고 누르는 셈이 된다
        Assert.All(drags, d => Assert.True(Math.Abs(d[2] - d[0]) + Math.Abs(d[3] - d[1]) >= 60, string.Join("\n", log)));
    }

    [Fact]
    public async Task 화면을_찍는_사이에_멈추면_큰_지도도_안_연다()
    {
        var game = Journey.Game();
        game.Place = "해변 부락";
        await Journey.Mover(game, stop: () => game.Shots >= 1).Mover.WhereAsync(default);
        Assert.Empty(game.Presses);

        // 손으로 옮기기를 기다리며 가만히 서 있는지 보는 여섯째 장에서 멈췄다
        game = Journey.Game();
        game.Place = "해변 부락";
        var (mover, log, _) = Journey.Mover(game, stop: () => game.Shots >= GatherMover.StillLooks + 1, auto: false);
        var (end, _) = await mover.GoAsync(game.Row[1].Kingdom, _ => { }, default);
        Assert.True(end == MoveEnd.Stopped, string.Join("\n", log));
        Assert.Empty(game.Presses);
    }

    [Fact]
    public void 차원문_창은_제목과_단추가_다_있을_때만()
    {
        var mark = GateWindow.Load(Paint.DataDir)!;
        Assert.Equal((100, 55, 100, 40), (mark.Title.Width, mark.Title.Height, mark.Send.Width, mark.Send.Height));
        Picture Window(bool title, bool button, bool text = true)
        {
            var rgb = new byte[900 * 1600 * 3];
            Array.Fill(rgb, (byte)226);
            for (int y = 0; title && y < 55; y++) Array.Copy(mark.Title.Rgb, y * 300, rgb, ((GateWindow.MarkY + y) * 900 + GateWindow.MarkX) * 3, 300);
            for (int y = 1109; button && y <= 1175; y++)
                for (int x = 238; x <= 662; x++) (rgb[(y * 900 + x) * 3], rgb[(y * 900 + x) * 3 + 1], rgb[(y * 900 + x) * 3 + 2]) = (204, 207, 102);
            for (int y = 0; button && text && y < 40; y++) Array.Copy(mark.Send.Rgb, y * 300, rgb, ((GateWindow.SendY + y) * 900 + GateWindow.SendX) * 3, 300);
            return new Picture(900, 1600, rgb);
        }
        Assert.True(GateWindow.Shown(Window(true, true), mark));
        Assert.False(GateWindow.Shown(Window(true, false), mark));        // 활성화하지 않은 차원문이면 단추가 없을 수 있다
        Assert.False(GateWindow.Shown(Window(true, true, text: false), mark));        // 색이 같은 단추라도 「전송」 이라고 안 적혀 있으면
        Assert.False(GateWindow.Shown(Window(false, true), mark));
        Assert.False(GateWindow.Shown(Window(true, true), null));
    }
}

/// <summary>세 나라가 있는 지어낸 게임과 거기서 도는 부품들.</summary>
internal static class Journey
{
    /// <summary>숲(새알) · 바위(오아시스의 별) · 안개(문어) — 재료 자리는 나라마다 (60, 100) 둘레. 캐릭터는 숲에 있다.</summary>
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
            Request = Request with { GateMark = null };
            OnLine += line =>
            {
                if (!line.Contains("옮겨 주세요", StringComparison.Ordinal)) return;
                Game.MoveTo = Game.Row.Single(n => line.Contains(GatherNames.Kingdom(n.Kingdom).Full, StringComparison.Ordinal));
                Game.MoveAtShot = Game.Shots + 2;
            };
            return this;
        }
    }

    public static Trip NewTrip(FakeGame game, bool press = true, bool auto = true)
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
                TakeLock = () => null, NationLabels = FakeGame.Labels, GateMark = auto ? game.GateMark : null,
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
        var (english, korean) = nation switch { 11 => ("Bird Egg", "새알"), 12 => ("Oasis Star", "오아시스의 별"), _ => ("Octopus", "문어") };
        foreach (var spot in at) n.Nodes[spot] = (korean, 1);
        return new GatherStop(n.Kingdom, [.. at.Select(s => new GatherTarget(GatherKind.Legendary, english, s.X, s.Y))], new Dictionary<GatherKind, int> { [GatherKind.Legendary] = 5 });
    }

    /// <param name="auto">스스로 옮길 수 있나 (false = 「차원문」 창의 그림이 없어 손으로만).</param>
    /// <param name="only">이 나라만 안다 (고르지 않은 나라에 서 있을 때).</param>
    public static (GatherMover Mover, List<string> Log, VirtualClock Clock) Mover(FakeGame game, bool press = true, Func<bool>? stop = null, bool auto = true, int? only = null)
    {
        var log = new List<string>();
        var clock = new VirtualClock(new DateTime(2026, 12, 23, 9, 0, 0));
        var parts = new GatherParts
        {
            Emulator = game, Clock = clock, Random = new SystemRandom(1), Say = log.Add, Reader = game, Kingdom = game.Row[0].Kingdom,
            WorldMark = game.Mark, WorldMark2 = game.Mark2, WorldMark3 = game.Mark3, InviteMark = game.InviteMark,
            Press = press, StopRequested = stop ?? (() => false), Sprites = FakeGame.Sprites,
        };
        return (new GatherMover(parts, [.. game.Row.Select(n => n.Kingdom).Where(k => only is null || k.Id == only)], FakeGame.Labels, auto ? game.GateMark : null), log, clock);
    }
}
