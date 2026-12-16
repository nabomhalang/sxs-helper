using Sxs.Core;
using Sxs.Core.Emulators;
using Sxs.Core.Homework;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>숙제 대신 사기 한 번 (HomeworkSession): 자료 · 글자 읽기 · 잠금 · 점검 · 보기만 / 사기. 에뮬레이터 · 게임은 가짜다.</summary>
public class HomeworkSessionTests
{
    private sealed class Held : IDisposable
    {
        public bool Released { get; private set; }

        public void Dispose() => Released = true;
    }

    private sealed class Rig(ShopGame shop)
    {
        public ShopGame Shop { get; } = shop;
        public IEmulator? Emulator { get; init; }
        public Held Lock { get; } = new();
        public bool Busy { get; init; }
        public int LockAsked { get; private set; }
        public int LedgerMade { get; private set; }
        public HomeworkTable Table { get; init; } = ShopGame.Table;
        public MemoryLedger Ledger { get; } = new();
        public List<string> Said { get; } = [];

        public Task<HomeworkRun> Run(IReadOnlyList<BuyRequest> items, bool press = true, bool reader = true, bool atlas = true, bool data = true,
            bool unverified = false) => HomeworkSession.RunAsync(new HomeworkRequest
            {
                Table = Table,
                Atlas = atlas ? AtlasGame.Map : null,
                AtlasProblem = atlas ? "" : "atlas 폴더가 없어요",
                Shop = data ? ShopGame.Shop : null,
                Items = items,
                Emulator = Emulator ?? Shop.Game.Emu,
                TakeLock = () =>
                {
                    LockAsked++;
                    return Busy ? null : Lock;
                },
                Reader = reader ? Shop : null,
                ReaderProblem = reader ? "" : "한국어 글자 읽기 팩이 없어요",
                Ledger = () =>
                {
                    LedgerMade++;
                    return Ledger;
                },
                Clock = new VirtualClock(new DateTime(2026, 12, 12, 9, 0, 0)),
                Random = new SystemRandom(3),
                Say = Said.Add,
                Press = press,
                Mode = BuyMode.Buy,
                AllowUnverified = unverified,
            });
    }

    [Fact]
    public async Task 창과_같은_길로_아레나를_산다()
    {
        var rig = new Rig(new ShopGame("home"));
        var run = await rig.Run([new BuyRequest("arena_ticket", 2)]);
        Assert.Equal(HomeworkResult.Ran, run.Result);
        var item = Assert.Single(run.Outcome!.Items);
        Assert.Equal((ItemState.Done, 2, 25), (item.State, item.Bought, item.Luna));
        Assert.Equal([("arena_ticket", 2, 25)], rig.Shop.Buys);
        Assert.Equal(1, rig.LockAsked);
        Assert.True(rig.Lock.Released);         // 끝나면 잠금을 놓는다
        Assert.Equal(1, rig.LedgerMade);
        Assert.Equal(25, rig.Ledger.Spent(new DateOnly(2026, 12, 12), ["arena_ticket"]));
    }

    [Fact]
    public async Task 창에서는_확인_전_흐름을_사지_않는다()
    {
        var rig = new Rig(new ShopGame("home")) { Table = HomeworkTables.Locked };
        var run = await rig.Run([new BuyRequest("realm_iron", 4), new BuyRequest("arena_ticket", 1)]);
        Assert.Equal(HomeworkResult.Ran, run.Result);
        Assert.Equal([(ItemState.Skipped, 0), (ItemState.Done, 1)], run.Outcome!.Items.Select(i => (i.State, i.Bought)));
        Assert.Equal([("arena_ticket", 1, 10)], rig.Shop.Buys);
    }

    [Fact]
    public async Task 보기만_하면_아무것도_누르지_않고_장부도_안_만든다()
    {
        var rig = new Rig(new ShopGame("home"));
        var run = await rig.Run([new BuyRequest("arena_ticket", 2)], press: false);
        Assert.Equal(HomeworkResult.Looked, run.Result);
        Assert.Empty(rig.Shop.Game.Emu.Presses);
        Assert.Empty(rig.Shop.Game.Emu.Keys);
        Assert.Empty(rig.Shop.Buys);
        Assert.Equal(0, rig.LedgerMade);
        Assert.True(rig.Lock.Released);
        Assert.Equal("보기만 해요 — 아무것도 누르지 않아요", rig.Said[0]);
        Assert.Equal("지금 화면: " + AtlasGame.Map.Get("home")!.Name, rig.Said[1]);
        Assert.All(rig.Said.Skip(2), line => Assert.EndsWith("— 누르지 않음", line));
        Assert.EndsWith($"→ {AtlasGame.Map.Get("arena")!.Name} ", rig.Said[^1][..rig.Said[^1].IndexOf('(')]);
    }

    [Fact]
    public async Task 다른_매크로가_돌면_찍지도_않는다()
    {
        var rig = new Rig(new ShopGame("home")) { Busy = true };
        var run = await rig.Run([new BuyRequest("arena_ticket", 2)]);
        Assert.Equal(HomeworkResult.Busy, run.Result);
        Assert.Equal(0, rig.Shop.Game.Emu.Captures);
        Assert.Equal(["다른 매크로가 이미 돌고 있어서 시작하지 않아요"], rig.Said);
        Assert.Equal(0, rig.LedgerMade);
    }

    [Fact]
    public async Task 에뮬레이터가_꺼져_있으면_시작하지_않고_잠금을_놓는다()
    {
        var emulator = new ScriptEmulator { Running = false };
        var rig = new Rig(new ShopGame("home")) { Emulator = emulator };
        var run = await rig.Run([new BuyRequest("arena_ticket", 2)]);
        Assert.Equal(HomeworkResult.NotReady, run.Result);
        Assert.Equal(0, emulator.Captures);
        Assert.Equal(["LD플레이어: 꺼져 있어요 — 시작하지 않아요"], rig.Said);
        Assert.True(rig.Lock.Released);
    }

    [Fact]
    public async Task 화면_크기가_다르면_시작하지_않는다()
    {
        var emulator = new ScriptEmulator { Now = Paint.Blank(720, 1280) };
        var rig = new Rig(new ShopGame("home")) { Emulator = emulator };
        var run = await rig.Run([new BuyRequest("arena_ticket", 2)]);
        Assert.Equal(HomeworkResult.WrongSize, run.Result);
        Assert.Empty(emulator.Presses);
        Assert.StartsWith("찍힌 화면이 720 x 1280 예요", Assert.Single(rig.Said));
    }

    [Fact]
    public async Task 글자_읽기를_못_켜면_잠금도_안_잡는다()
    {
        var rig = new Rig(new ShopGame("home"));
        var run = await rig.Run([new BuyRequest("arena_ticket", 2)], reader: false);
        Assert.Equal(HomeworkResult.NoReader, run.Result);
        Assert.Equal(0, rig.LockAsked);
        Assert.Equal(["Windows 글자 읽기를 못 켜서 구매 창 숫자를 못 읽어요 — 시작하지 않아요 (한국어 글자 읽기 팩이 없어요)"], rig.Said);
    }

    [Theory]
    [InlineData(false, true, "화면 지도를 읽지 못해서 시작하지 않아요 — atlas 폴더가 없어요")]
    [InlineData(true, false, "구매 창 칸 자료를 읽지 못해서 시작하지 않아요")]
    public async Task 자료가_없으면_시작하지_않는다(bool atlas, bool data, string said)
    {
        var rig = new Rig(new ShopGame("home"));
        var run = await rig.Run([new BuyRequest("arena_ticket", 2)], atlas: atlas, data: data);
        Assert.Equal(HomeworkResult.BadData, run.Result);
        Assert.Equal(0, rig.LockAsked);
        Assert.Equal([said], rig.Said);
    }

    [Fact]
    public async Task 살_것이_없으면_아무것도_안_한다()
    {
        var rig = new Rig(new ShopGame("home"));
        var run = await rig.Run([]);
        Assert.Equal(HomeworkResult.Nothing, run.Result);
        Assert.Equal(0, rig.LockAsked);
    }
}

/// <summary>손잡이(MacroHost)로 숙제 사기 켜기: 돌리는 길이 없으면 못 켬 · 던전과 같이 못 돎.</summary>
public class MacroHostHomeworkTests
{
    private static HomeworkRequest Request(MacroHooks hooks) => new()
    {
        Table = ShopGame.Table,
        Items = [new BuyRequest("arena_ticket", 2)],
        Emulator = new ScriptEmulator(),
        TakeLock = () => null,
        Ledger = () => new MemoryLedger(),
        Clock = new VirtualClock(new DateTime(2026, 12, 12, 9, 0, 0)),
        Random = new SystemRandom(1),
        Say = m => hooks.Log.Line(new DateTime(2026, 12, 12, 9, 0, 0), m),
        StopRequested = hooks.StopRequested,
    };

    private static readonly BuyOutcome Bought = new([new ItemOutcome("arena_ticket", ItemState.Done, 2, 25, "")], 25, "");

    [Fact]
    public void 돌리는_길을_안_넘기면_숙제_사기를_못_켠다()
    {
        var host = new MacroHost();
        Assert.False(host.CanRunHomework);
        Assert.False(host.StartHomework(_ => throw new InvalidOperationException("불리면 안 된다")));
        Assert.False(host.Running);
        Assert.Equal(0, host.Snapshot().Runs);
    }

    [Fact]
    public async Task 숙제_사기가_끝나면_결과와_줄이_남는다()
    {
        var host = new MacroHost(homework: (r, _) =>
        {
            r.Say("결투장 입장권 · 2장 샀어요");
            return Task.FromResult(new HomeworkRun(HomeworkResult.Ran, Bought, []));
        });
        Assert.True(host.CanRunHomework);
        Assert.True(host.StartHomework(Request));
        await host.Idle;
        var s = host.Snapshot();
        Assert.Equal(MacroKind.Homework, s.Kind);
        Assert.False(s.Running);
        Assert.Equal(Bought, s.Homework?.Outcome);
        Assert.Null(s.Outcome);
        Assert.Equal("결투장 입장권 · 2장 샀어요", DungeonViews.Message(Assert.Single(s.Lines)));
    }

    [Fact]
    public async Task 숙제를_사는_동안엔_던전을_못_켜고_멈춰_달라는_말이_닿는다()
    {
        var gate = new TaskCompletionSource();
        bool stopSeen = false;
        var host = new MacroHost(homework: async (r, _) =>
        {
            await gate.Task;
            stopSeen = r.StopRequested();
            return new HomeworkRun(HomeworkResult.Ran, Bought with { Stop = "멈춰 달라고 해서 멈췄어요" }, []);
        });
        Assert.True(host.StartHomework(Request));
        Assert.True(host.Running);
        Assert.False(host.Start(_ => throw new InvalidOperationException("불리면 안 된다")));
        Assert.False(host.StartHomework(_ => throw new InvalidOperationException("불리면 안 된다")));
        host.Stop();
        Assert.True(host.Snapshot().StopAsked);
        gate.SetResult();
        await host.Idle;
        Assert.True(stopSeen);
        Assert.Equal(1, host.Snapshot().Runs);
    }

    [Fact]
    public async Task 준비하다_오류가_나도_죽지_않고_까닭을_남긴다()
    {
        var host = new MacroHost(now: () => new DateTime(2026, 12, 12, 9, 0, 0), homework: (_, _) => Task.FromResult(new HomeworkRun(HomeworkResult.Nothing, null, [])));
        Assert.True(host.StartHomework(_ => throw new GameDataException("숙제 표를 읽지 못했어요")));
        await host.Idle;
        var s = host.Snapshot();
        Assert.Equal(MacroKind.Homework, s.Kind);
        Assert.Equal("숙제 표를 읽지 못했어요", s.Problem);
        Assert.Null(s.Homework);
        Assert.Equal("숙제 사기가 멈췄어요 — 숙제 표를 읽지 못했어요", DungeonViews.Message(Assert.Single(s.Lines)));
    }

    [Fact]
    public async Task 숙제_뒤에_던전을_켜면_숙제_결과는_지워진다()
    {
        var host = new MacroHost(run: (_, _) => Task.FromResult(new LiveOutcome(LiveResult.Busy, 0, [])),
            homework: (_, _) => Task.FromResult(new HomeworkRun(HomeworkResult.Ran, Bought, [])));
        Assert.True(host.StartHomework(Request));
        await host.Idle;
        Assert.True(host.Start(hooks => new LiveRequest
        {
            Data = GameData.Load(Paint.DataDir),
            Emulator = new ScriptEmulator(),
            TakeLock = () => null,
            Clock = new VirtualClock(new DateTime(2026, 12, 12, 9, 0, 0)),
            Random = new SystemRandom(1),
            Log = hooks.Log,
        }));
        await host.Idle;
        var s = host.Snapshot();
        Assert.Equal(MacroKind.Dungeon, s.Kind);
        Assert.Null(s.Homework);
        Assert.Equal(LiveResult.Busy, s.Outcome?.Result);
    }
}
