using Sxs.Core.Emulators;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>실제 에뮬레이터로 돌리기의 시작 부분 (잠금 · 점검 · 보기만 하기). 에뮬레이터는 가짜다.</summary>
public class LiveSessionTests
{
    private static readonly GameData Data = GameData.Load(Paint.DataDir);
    private static readonly ScreenTable Table = Data.Table("haesingung");
    private static readonly Box Card = new(160, 690, 740, 930);

    private static Picture Screen(params string[] refs)
    {
        var frame = Paint.Blank();
        foreach (var name in refs) frame = frame.With(Table.Templates[name], Table.Pos[name].X, Table.Pos[name].Y);
        return frame;
    }

    /// <summary>던전 목록 화면: 매크로가 던전 카드를 누르려 한다.</summary>
    private static readonly Picture List = Screen("title", "list_card");

    private sealed class Held : IDisposable
    {
        public bool Released { get; private set; }

        public void Dispose() => Released = true;
    }

    private sealed class Rig
    {
        public ScriptEmulator Emulator { get; init; } = new() { Now = List };
        public VirtualClock Clock { get; } = new(new DateTime(2026, 1, 1, 9, 0, 0));
        public ListRunLog Log { get; } = new();
        public Held Lock { get; } = new();
        public int LockAsked { get; private set; }
        public bool Busy { get; init; }
        public IPeopleBook? People { get; init; }
        public IUnknownScreens? Unknown { get; init; }
        public Atlas? Atlas { get; init; }
        public RunOptions Options { get; init; } = new();
        public Func<bool>? Stop { get; init; }

        public Task<LiveOutcome> Run(bool press = false, string dungeon = "haesingung") => LiveSession.RunAsync(new LiveRequest
        {
            Data = Data,
            DungeonId = dungeon,
            Emulator = Emulator,
            TakeLock = () =>
            {
                LockAsked++;
                return Busy ? null : Lock;
            },
            Clock = Clock,
            Random = new SystemRandom(1),
            Log = Log,
            StopRequested = Stop ?? (() => Emulator.Captures >= 8),
            People = People,
            Unknown = Unknown,
            Atlas = Atlas,
            Options = Options,
            Press = press,
        });

        public List<string> Said => Log.Lines.Select(l => l[16..]).ToList();
    }

    [Fact]
    public async Task 기본은_누르지_않고_보기만_한다()
    {
        var rig = new Rig();
        var outcome = await rig.Run();
        Assert.Equal(LiveResult.Ran, outcome.Result);
        Assert.Empty(rig.Emulator.Presses);
        Assert.Empty(rig.Emulator.Keys);
        Assert.Empty(rig.Emulator.Shells);
        Assert.True(rig.Emulator.Captures > 1);     // 찍기는 진짜로 한다
        Assert.Equal("보기만 해요 — 누르기는 보내지 않고 기록에 「(누르지 않음)」 으로만 남겨요", rig.Said[0]);
        Assert.StartsWith("시작해요 (LD플레이어 · 해신궁 유적 · 어려움", rig.Said[1]);
        // 누르려던 것은 기록에 남는다 (던전 카드 안)
        var held = rig.Said.Where(s => s.StartsWith("  (누르지 않음) input swipe ", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(held);
        Assert.All(held, line =>
        {
            var numbers = line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^5..].Select(int.Parse).ToArray();
            Assert.InRange(numbers[0], Card.X0, Card.X1);
            Assert.InRange(numbers[1], Card.Y0, Card.Y1);
        });
    }

    [Fact]
    public async Task 누르라고_하면_실제로_누른다()
    {
        var rig = new Rig();
        var outcome = await rig.Run(press: true);
        Assert.Equal(LiveResult.Ran, outcome.Result);
        Assert.NotEmpty(rig.Emulator.Presses);
        Assert.All(rig.Emulator.Presses, p =>
        {
            Assert.InRange(p.X, Card.X0, Card.X1);
            Assert.InRange(p.Y, Card.Y0, Card.Y1);
        });
        Assert.DoesNotContain(rig.Said, s => s.Contains("누르지 않", StringComparison.Ordinal) || s.Contains("보기만", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 다른_매크로가_돌고_있으면_아무것도_하지_않는다()
    {
        var rig = new Rig { Busy = true };
        var outcome = await rig.Run(press: true);
        Assert.Equal(LiveResult.Busy, outcome.Result);
        Assert.Equal(0, rig.Emulator.Captures);
        Assert.Empty(rig.Emulator.Presses);
        Assert.Equal(["다른 매크로가 이미 돌고 있어서 시작하지 않아요"], rig.Said);
    }

    [Fact]
    public async Task 잠금은_끝날_때까지_쥐고_있다가_놓는다()
    {
        var rig = new Rig();
        var seen = new List<bool>();
        rig.Emulator.BeforeCapture = _ => seen.Add(rig.Lock.Released);
        await rig.Run();
        Assert.Equal(1, rig.LockAsked);
        Assert.NotEmpty(seen);
        Assert.DoesNotContain(true, seen);
        Assert.True(rig.Lock.Released);
    }

    [Fact]
    public async Task 에뮬레이터가_꺼져_있으면_시작하지_않는다()
    {
        var rig = new Rig { Emulator = new ScriptEmulator { Now = List, Running = false } };
        var outcome = await rig.Run(press: true);
        Assert.Equal(LiveResult.NotReady, outcome.Result);
        Assert.Equal(0, rig.Emulator.Captures);
        Assert.Equal(["LD플레이어: 꺼져 있어요 — 시작하지 않아요"], rig.Said);
        Assert.True(rig.Lock.Released);
    }

    [Fact]
    public async Task 에뮬레이터를_못_찾으면_까닭을_적고_시작하지_않는다()
    {
        var rig = new Rig { Emulator = new ScriptEmulator { Now = List, PrepareProblem = "LD플레이어를 찾지 못했어요" } };
        var outcome = await rig.Run(press: true);
        Assert.Equal(LiveResult.NotReady, outcome.Result);
        Assert.Equal(0, rig.Emulator.Captures);
        Assert.Equal(["LD플레이어를 찾지 못했어요 — 시작하지 않아요"], rig.Said);
    }

    [Fact]
    public async Task 화면을_못_찍으면_시작하지_않는다()
    {
        var rig = new Rig { Emulator = new ScriptEmulator { Now = null } };
        var outcome = await rig.Run(press: true);
        Assert.Equal(LiveResult.NoCapture, outcome.Result);
        Assert.Empty(rig.Emulator.Presses);
        Assert.Equal(["화면 찍기: 실패 — 못 찍음 — 시작하지 않아요"], rig.Said);
    }

    [Fact]
    public async Task 찍힌_화면_크기가_다르면_시작하지_않는다()
    {
        var rig = new Rig { Emulator = new ScriptEmulator { Now = Paint.Blank(1600, 900) } };
        var outcome = await rig.Run(press: true);
        Assert.Equal(LiveResult.WrongSize, outcome.Result);
        Assert.Equal(1, rig.Emulator.Captures);
        Assert.Empty(rig.Emulator.Presses);
        Assert.Equal(["찍힌 화면이 1600 x 900 예요. 900 x 1600 이어야 화면을 알아봐요 — LD플레이어 화면 설정을 맞춘 뒤 다시 시작해 주세요"], rig.Said);
    }

    [Fact]
    public async Task 없는_던전이면_에뮬레이터를_건드리기_전에_끝난다()
    {
        var rig = new Rig();
        await Assert.ThrowsAnyAsync<Exception>(() => rig.Run(press: true, dungeon: "no-such-dungeon"));
        Assert.Equal(0, rig.LockAsked);
        Assert.Equal(0, rig.Emulator.Captures);
    }

    private sealed class CountingBook : IPeopleBook
    {
        public List<bool> Remembered { get; } = [];

        public int BlackCount => 0;

        public string ReaderProblem => "";

        public BlackHit? Check(Picture frame, Sxs.Core.People.MatchNames names, bool remember)
        {
            Remembered.Add(remember);
            return null;
        }
    }

    /// <summary>수락 화면 (내 노란 이름이 1번 칸에 보임).</summary>
    private static readonly Picture Accept = Screen("accept_btn", "decline_btn").WithRect(4 + 225, 1118, 217, 108, 245, 200, 60);

    [Fact]
    public async Task 보기만_할_때는_최근_만난_사람에_남기지_않는다()
    {
        var book = new CountingBook();
        var rig = new Rig { Emulator = new ScriptEmulator { Now = Accept }, People = book };
        await rig.Run();
        Assert.NotEmpty(book.Remembered);
        Assert.DoesNotContain(true, book.Remembered);
    }

    [Fact]
    public async Task 실제로_누를_때는_최근_만난_사람에_남긴다()
    {
        var book = new CountingBook();
        var rig = new Rig { Emulator = new ScriptEmulator { Now = Accept }, People = book };
        await rig.Run(press: true);
        Assert.Contains(true, book.Remembered);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task 보기만_할_때는_모르는_화면을_남기지_않는다(bool press, int saved)
    {
        var unknown = new RecordingUnknown();
        var start = new DateTime(2026, 1, 1, 9, 0, 0);
        VirtualClock? clock = null;
        var rig = new Rig
        {
            Emulator = new ScriptEmulator { Now = Paint.Blank() },
            Unknown = unknown,
            Atlas = Atlas.Load(Path.Combine(Paint.DataDir, "atlas")),
            Options = new RunOptions { CollectAfterSec = 30 },
            Stop = () => clock!.Now - start >= TimeSpan.FromSeconds(45),
        };
        clock = rig.Clock;
        await rig.Run(press);
        Assert.Equal(saved, unknown.Saved.Count);
    }

    [Fact]
    public async Task 점검에서_본_것을_돌려준다()
    {
        var rig = new Rig();
        var outcome = await rig.Run();
        Assert.Contains("LD플레이어: 켜져 있어요", outcome.Checks);
        Assert.Contains("화면 찍기: 900 x 1600", outcome.Checks);
    }
}

public class DryEmulatorTests
{
    [Fact]
    public async Task 누르기_키_셸은_보내지_않고_적기만_한다()
    {
        var real = new ScriptEmulator();
        var said = new List<string>();
        var dry = new DryEmulator(real, said.Add);
        Assert.True(await dry.PressAsync(10, 20, 11, 21, 80));
        Assert.True(await dry.KeyAsync(4));
        Assert.Equal("", await dry.ShellAsync("input tap 1 2"));
        Assert.Empty(real.Presses);
        Assert.Empty(real.Keys);
        Assert.Empty(real.Shells);
        Assert.Equal(3, dry.Held);
        Assert.Equal(["  (누르지 않음) input swipe 10 20 11 21 80", "  (누르지 않음) input keyevent 4", "  (누르지 않음) input tap 1 2"], said);
    }

    [Fact]
    public async Task 찍기와_읽기는_진짜에게_넘긴다()
    {
        var real = new ScriptEmulator { Name = "MuMu 플레이어" };
        var dry = new DryEmulator(real, _ => { });
        Assert.Equal("MuMu 플레이어", dry.Name);
        Assert.Equal(EmulatorKind.Ld, dry.Kind);
        Assert.True((await dry.CaptureAsync()).Ok);
        Assert.Equal(1, real.Captures);
        Assert.Null(await dry.PrepareAsync());
        Assert.True(await dry.IsRunningAsync());
    }
}
