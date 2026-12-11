using Sxs.Core;
using Sxs.Core.Emulators;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>창이 매크로를 켜고 끄는 손잡이 (MacroHost) · 상태를 창에 보일 말로 바꾸기 (DungeonViews) · 지금 화면 확인 (ScreenCheck).</summary>
public class MacroHostTests
{
    private static readonly GameData Data = GameData.Load(Paint.DataDir);
    private static readonly ScreenTable Table = Data.Table("haesingung");
    private static readonly DateTime Nine = new(2026, 1, 1, 9, 0, 0);

    private static Picture Screen(params string[] refs)
    {
        var frame = Paint.Blank();
        foreach (var name in refs) frame = frame.With(Table.Templates[name], Table.Pos[name].X, Table.Pos[name].Y);
        return frame;
    }

    private static readonly Picture List = Screen("title", "list_card");

    private sealed class Held : IDisposable
    {
        public void Dispose()
        {
        }
    }

    /// <summary>가짜 에뮬레이터로 도는 매크로 요청. stopAfter 번 찍으면 스스로 멈춘다 (멈춰 달라는 요청과 따로).</summary>
    private static LiveRequest Request(MacroHooks hooks, ScriptEmulator emulator, bool press = true, int stopAfter = 8, bool busy = false) => new()
    {
        Data = Data,
        Emulator = emulator,
        TakeLock = () => busy ? null : new Held(),
        Clock = new VirtualClock(Nine),
        Random = new SystemRandom(1),
        Log = hooks.Log,
        StopRequested = () => hooks.StopRequested() || emulator.Captures >= stopAfter,
        Press = press,
    };

    private static DungeonView View(MacroSnapshot s, DateTime? now = null) =>
        DungeonViews.Of(s, now ?? Nine, "LD플레이어", "해신궁 유적", id => id == "quest" ? "퀘스트" : null);

    [Fact]
    public async Task 켜면_뒤에서_돌고_끝나면_결과가_남는다()
    {
        var host = new MacroHost();
        var emulator = new ScriptEmulator { Now = List };
        int changes = 0;
        host.Changed += () => Interlocked.Increment(ref changes);

        Assert.True(host.Start(hooks => Request(hooks, emulator)));
        await host.Idle;

        var s = host.Snapshot();
        Assert.False(s.Running);
        Assert.False(s.StopAsked);
        Assert.Equal(LiveResult.Ran, s.Outcome?.Result);
        Assert.Equal("", s.Problem);
        Assert.Equal(1, s.Runs);
        Assert.NotEmpty(emulator.Presses);
        Assert.Equal(s.Lines.Count, s.TotalLines);
        Assert.StartsWith("시작해요 (LD플레이어 · 해신궁 유적 · 어려움", DungeonViews.Message(s.Lines[0]));
        Assert.Equal("stopped", s.Status?.State);
        Assert.True(changes >= s.Lines.Count);        // 줄 · 상태가 생길 때마다 알린다
    }

    [Fact]
    public async Task 도는_중에_또_켜면_아무_일도_안_한다()
    {
        var host = new MacroHost();
        var gate = new TaskCompletionSource();
        var emulator = new ScriptEmulator { Now = List };
        // 첫 찍기에서 붙잡아 둔다
        emulator.BeforeCapture = n => { if (n == 0) gate.Task.Wait(TimeSpan.FromSeconds(10)); };

        Assert.True(host.Start(hooks => Request(hooks, emulator)));
        Assert.True(host.Running);
        Assert.False(host.Start(_ => throw new InvalidOperationException("불리면 안 된다")));
        Assert.Equal(1, host.Snapshot().Runs);

        gate.SetResult();
        await host.Idle;
        Assert.False(host.Running);
        // 끝난 뒤에는 다시 켤 수 있다
        Assert.True(host.Start(hooks => Request(hooks, new ScriptEmulator { Now = List })));
        await host.Idle;
        Assert.Equal(2, host.Snapshot().Runs);
    }

    [Fact]
    public async Task 멈춰_달라고_하면_하던_것만_끝내고_멈춘다()
    {
        var host = new MacroHost();
        var emulator = new ScriptEmulator { Now = List };
        MacroSnapshot? during = null;
        emulator.BeforeCapture = n =>
        {
            if (n != 3) return;
            host.Stop();
            host.Stop();                    // 두 번 눌러도 같다
            during = host.Snapshot();
        };

        Assert.True(host.Start(hooks => Request(hooks, emulator, stopAfter: 100000)));
        await host.Idle.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.True(during!.Running);
        Assert.True(during.StopAsked);
        Assert.Equal(ViewTone.Warn, View(during).Tone);
        Assert.Equal("멈추는 중이에요", View(during).Pill);
        Assert.Equal("지금 하던 동작만 끝내고 멈춰요", View(during).Sub);

        var s = host.Snapshot();
        Assert.False(s.Running);
        Assert.False(s.StopAsked);
        Assert.Equal(LiveResult.Ran, s.Outcome?.Result);
        Assert.InRange(emulator.Captures, 4, 12);     // 멈춰 달라고 한 뒤 곧 멈춘다 (끝없이 돌지 않는다)
        Assert.Contains(s.Lines, l => DungeonViews.Message(l).Contains("멈춰", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 준비하다_오류가_나도_죽지_않고_까닭을_남긴다()
    {
        var host = new MacroHost(now: () => Nine);
        Assert.True(host.Start(_ => throw new GameDataException("화면 자료를 읽지 못했어요: screens.toml")));
        await host.Idle;

        var s = host.Snapshot();
        Assert.False(s.Running);
        Assert.Null(s.Outcome);
        Assert.Equal("화면 자료를 읽지 못했어요: screens.toml", s.Problem);
        Assert.Equal(["01-01 09:00:00  매크로가 멈췄어요 — 화면 자료를 읽지 못했어요: screens.toml"], s.Lines);

        var v = View(s);
        Assert.Equal(ViewTone.Warn, v.Tone);
        Assert.Equal("매크로가 멈췄어요", v.Title);
        Assert.Equal(s.Problem, v.Sub);
        // 다시 켤 수 있다
        Assert.True(host.Start(hooks => Request(hooks, new ScriptEmulator { Now = List })));
        await host.Idle;
        Assert.Equal("", host.Snapshot().Problem);
    }

    [Fact]
    public async Task 돌다가_뜻밖의_오류가_나도_죽지_않는다()
    {
        var host = new MacroHost((_, _) => throw new InvalidOperationException("펑"), () => Nine);
        Assert.True(host.Start(hooks => Request(hooks, new ScriptEmulator { Now = List })));
        await host.Idle;
        var s = host.Snapshot();
        Assert.False(s.Running);
        Assert.Equal("InvalidOperationException: 펑", s.Problem);
    }

    [Fact]
    public async Task 없는_던전을_고르면_에뮬레이터를_건드리지_않고_까닭을_남긴다()
    {
        var host = new MacroHost();
        var emulator = new ScriptEmulator { Now = List };
        Assert.True(host.Start(hooks => Request(hooks, emulator) with { DungeonId = "없는던전" }));
        await host.Idle;
        var s = host.Snapshot();
        Assert.NotEqual("", s.Problem);
        Assert.Equal(0, emulator.Captures);
        Assert.Empty(emulator.Presses);
    }

    [Fact]
    public async Task 기록은_마지막_300줄만_들고_있고_줄_수는_계속_센다()
    {
        var host = new MacroHost((r, _) =>
        {
            for (int i = 0; i < MacroHost.KeepLines + 50; i++) r.Log.Line(Nine.AddSeconds(i), "줄 " + i);
            return Task.FromResult(new LiveOutcome(LiveResult.Ran, 0, []));
        });
        var written = new List<string>();
        host.OnLine = written.Add;
        host.Start(hooks => Request(hooks, new ScriptEmulator()));
        await host.Idle;

        var s = host.Snapshot();
        Assert.Equal(MacroHost.KeepLines, s.Lines.Count);
        Assert.Equal(MacroHost.KeepLines + 50, s.TotalLines);
        Assert.Equal("줄 50", DungeonViews.Message(s.Lines[0]));
        Assert.Equal("줄 349", DungeonViews.Message(s.Lines[^1]));
        Assert.Equal(MacroHost.KeepLines + 50, written.Count);      // 파일 쪽에는 전부 간다
    }

    [Fact]
    public async Task 기록_파일에_못_적어도_매크로는_돈다()
    {
        var host = new MacroHost { OnLine = _ => throw new IOException("디스크가 꽉 찼어요") };
        var emulator = new ScriptEmulator { Now = List };
        host.Start(hooks => Request(hooks, emulator));
        await host.Idle;
        var s = host.Snapshot();
        Assert.Equal("", s.Problem);
        Assert.Equal(LiveResult.Ran, s.Outcome?.Result);
        Assert.NotEmpty(s.Lines);
    }

    // ───── 창에 보일 말 ─────

    private static MacroSnapshot Snap(bool running = true, RunStatus? status = null, LiveOutcome? outcome = null, string problem = "", int runs = 1,
        bool stopAsked = false, params string[] lines) =>
        new(running, stopAsked, status, outcome, problem, lines, lines.Length, runs);

    private static RunStatus Status(string state, string screen = "", int cycles = 0, int nextBreak = 7, bool breaks = true, DateTime? breakUntil = null) =>
        new(state, screen, cycles, nextBreak, breaks, breakUntil, Nine, Nine);

    [Fact]
    public void 한_번도_안_켰으면_준비됐다고_한다()
    {
        var v = View(Snap(running: false, runs: 0));
        Assert.Equal(new DungeonView(ViewTone.Stop, "멈춰 있어요", "준비됐어요", DungeonViews.ReadySub, "0", "0:00:00", "다음 쉬는 시간", "-"), v);
    }

    [Fact]
    public void 켠_직후에는_시작하는_중이라고_한다()
    {
        var v = View(Snap());
        Assert.Equal((ViewTone.Run, "도는 중이에요", "시작하는 중이에요", "화면을 처음 확인하고 있어요"), (v.Tone, v.Pill, v.Title, v.Sub));
        Assert.Equal(("0", "0:00:00", "-"), (v.Cycles, v.Elapsed, v.BreakValue));
    }

    [Theory]
    [InlineData("matching", "매칭 기다리는 중", "같이 갈 사람을 찾고 있어요")]
    [InlineData("accept_partner", "매칭 성공 (파트너)", "파트너가 낀 매칭이에요 · 수락을 누르는 중이에요")]
    [InlineData("claim_confirm", "보상 수령 확인 창", "확인을 누르는 중이에요")]
    [InlineData("unknown", "전투 중", "전투나 로딩 화면이라 기다리고 있어요")]
    [InlineData("list", "던전 목록", "해신궁 유적을 누르는 중이에요")]
    [InlineData("새화면", "새화면", "")]
    public void 상태마다_제목과_설명이_있다(string state, string title, string sub)
    {
        var v = View(Snap(status: Status(state)));
        Assert.Equal((title, sub), (v.Title, v.Sub));
    }

    [Fact]
    public void 매크로가_알리는_상태_이름은_전부_말이_있다()
    {
        // 화면 표의 줄 이름 + 매크로가 스스로 붙이는 이름들
        var names = Data.Dungeons.SelectMany(d => Data.Table(d.Id, d.Difficulties[0].Id, ["claim"]).Rows.Select(r => r.Name))
            .Concat(["starting", "unknown", "break", "stopped", "claim_confirm", "list_via", "accept_partner"]).Distinct().ToList();
        Assert.All(names, n => Assert.True(DungeonViews.States.ContainsKey(n), n));
    }

    [Fact]
    public void 던전_흐름_밖이어도_지도에_있는_화면이면_그_이름을_보여_준다()
    {
        var v = View(Snap(status: Status("unknown", "quest")));
        Assert.Equal(("지금 화면: 퀘스트", "던전 매크로가 쓰는 화면이 아니라 기다려요"), (v.Title, v.Sub));
        Assert.Equal("전투 중", View(Snap(status: Status("unknown", "모르는곳"))).Title);
    }

    [Fact]
    public void 바퀴_수와_지난_시간과_다음_쉬는_시간()
    {
        var now = Nine.AddHours(1).AddMinutes(2).AddSeconds(3);
        var v = View(Snap(status: Status("matching", cycles: 5, nextBreak: 7)), now);
        Assert.Equal(("5", "1:02:03", "다음 쉬는 시간", "2바퀴 뒤"), (v.Cycles, v.Elapsed, v.BreakLabel, v.BreakValue));
        Assert.Equal("곧", View(Snap(status: Status("matching", cycles: 7, nextBreak: 7))).BreakValue);
        Assert.Equal("안 쉬어요", View(Snap(status: Status("matching", breaks: false))).BreakValue);
    }

    [Fact]
    public void 쉬는_중이면_남은_시간을_보여_준다()
    {
        var v = View(Snap(status: Status("break", breakUntil: Nine.AddMinutes(3).AddSeconds(5))));
        Assert.Equal((ViewTone.Break, "쉬는 중이에요", "쉬는 중", "쉬는 시간 남음", "03:05"), (v.Tone, v.Pill, v.Title, v.BreakLabel, v.BreakValue));
        // 시간이 지났으면 0 에서 멈춘다
        Assert.Equal("00:00", View(Snap(status: Status("break", breakUntil: Nine.AddSeconds(-9)))).BreakValue);
    }

    [Fact]
    public void 멈춘_뒤에는_마지막_기록을_보여_준다()
    {
        var status = new RunStatus("stopped", "", 3, 7, true, null, Nine, Nine.AddMinutes(12));
        var v = View(Snap(running: false, status: status, outcome: new LiveOutcome(LiveResult.Ran, 3, []),
            lines: ["01-01 09:11:58  한 바퀴 끝 · 3번째", "01-01 09:12:00  정한 횟수를 채워서 멈춰요"]));
        Assert.Equal(new DungeonView(ViewTone.Stop, "멈춰 있어요", "멈췄어요", "정한 횟수를 채워서 멈춰요", "3", "0:12:00", "다음 쉬는 시간", "-"), v);
    }

    [Fact]
    public void 시작하지_못했으면_까닭을_말한다()
    {
        var busy = View(Snap(running: false, outcome: new LiveOutcome(LiveResult.Busy, 0, [])));
        Assert.Equal((ViewTone.Warn, "다른 매크로가 돌고 있어요", "그게 멈춘 뒤에 다시 시작해 주세요"), (busy.Tone, busy.Title, busy.Sub));

        var off = View(Snap(running: false, outcome: new LiveOutcome(LiveResult.NotReady, 0, ["LD플레이어: 꺼져 있어요"])));
        Assert.Equal((ViewTone.Warn, "시작하지 못했어요", "LD플레이어: 꺼져 있어요"), (off.Tone, off.Title, off.Sub));

        var shot = View(Snap(running: false, outcome: new LiveOutcome(LiveResult.NoCapture, 0, [])));
        Assert.Equal(("화면을 못 찍었어요", "LD플레이어를 껐다 켜 보세요"), (shot.Title, shot.Sub));

        var size = View(Snap(running: false, outcome: new LiveOutcome(LiveResult.WrongSize, 0, []),
            lines: ["01-01 09:00:00  찍힌 화면이 1600 x 900 예요. 900 x 1600 이어야 화면을 알아봐요 — LD플레이어 화면 설정을 맞춘 뒤 다시 시작해 주세요"]));
        Assert.Equal("화면 크기가 달라요", size.Title);
        Assert.StartsWith("찍힌 화면이 1600 x 900 예요", size.Sub);
    }

    [Fact]
    public void 기록_한_줄을_시각과_말로_나눈다()
    {
        Assert.Equal(("09:12:00", "매칭 성공 → 수락", false),
            (DungeonViews.Time("01-01 09:12:00  매칭 성공 → 수락"), DungeonViews.Message("01-01 09:12:00  매칭 성공 → 수락"), DungeonViews.IsDetail("01-01 09:12:00  매칭 성공 → 수락")));
        Assert.Equal(("09:12:01", "준비 눌렀어요 (525,1200 · 120ms)", true),
            (DungeonViews.Time("01-01 09:12:01    준비 눌렀어요 (525,1200 · 120ms)"), DungeonViews.Message("01-01 09:12:01    준비 눌렀어요 (525,1200 · 120ms)"),
                DungeonViews.IsDetail("01-01 09:12:01    준비 눌렀어요 (525,1200 · 120ms)")));
        Assert.Equal(("", "그냥 글", false), (DungeonViews.Time("그냥 글"), DungeonViews.Message(" 그냥 글 "), DungeonViews.IsDetail("그냥 글")));
        Assert.Equal("", DungeonViews.Message(""));
    }

    [Fact]
    public void 지난_시간은_하루를_넘어도_시간으로_센다()
    {
        Assert.Equal("26:03:04", DungeonViews.Span(new TimeSpan(1, 2, 3, 4)));
        Assert.Equal("0:00:00", DungeonViews.Span(TimeSpan.FromSeconds(-5)));
        Assert.Equal("125:07", DungeonViews.Short(new TimeSpan(2, 5, 7)));
    }

    // ───── 지금 화면 확인 ─────

    [Fact]
    public async Task 화면_확인은_누르지_않고_화면_이름을_알려_준다()
    {
        var emulator = new ScriptEmulator { Now = List };
        var r = await ScreenCheck.RunAsync(emulator, () => new Held(), Table, null);
        Assert.Equal(ProbeResult.Ok, r.Result);
        Assert.Equal(("지금 화면: 던전 목록", "이 화면에서 시작하면 돼요"), (r.Title, r.Sub));
        Assert.Equal(1, emulator.Captures);
        Assert.Empty(emulator.Presses);
        Assert.Empty(emulator.Keys);
        Assert.Empty(emulator.Shells);
    }

    [Fact]
    public async Task 화면_확인이_안_될_때마다_까닭을_말한다()
    {
        var busy = await ScreenCheck.RunAsync(new ScriptEmulator { Now = List }, () => null, Table, null);
        Assert.Equal((ProbeResult.Busy, "다른 매크로가 돌고 있어요"), (busy.Result, busy.Title));

        var off = await ScreenCheck.RunAsync(new ScriptEmulator { Running = false }, () => new Held(), Table, null);
        Assert.Equal((ProbeResult.NotReady, "에뮬레이터에 연결하지 못했어요", "LD플레이어: 꺼져 있어요"), (off.Result, off.Title, off.Sub));

        var missing = await ScreenCheck.RunAsync(new ScriptEmulator { PrepareProblem = "ld.exe 를 못 찾았어요: C:\\없는곳\\ld.exe" }, () => new Held(), Table, null);
        Assert.Equal((ProbeResult.NotReady, "ld.exe 를 못 찾았어요: C:\\없는곳\\ld.exe"), (missing.Result, missing.Sub));

        var none = await ScreenCheck.RunAsync(new ScriptEmulator { Now = null }, () => new Held(), Table, null);
        Assert.Equal((ProbeResult.NoCapture, "화면을 못 찍었어요", "LD플레이어를 껐다 켜 보세요"), (none.Result, none.Title, none.Sub));

        var wide = await ScreenCheck.RunAsync(new ScriptEmulator { Now = Paint.Blank(1600, 900) }, () => new Held(), Table, null);
        Assert.Equal(("화면 크기가 1600 x 900 이에요", "게임 화면이 900 x 1600 세로로 찍히게 LD플레이어 해상도를 바꿔 주세요"), (wide.Title, wide.Sub));

        var unknown = await ScreenCheck.RunAsync(new ScriptEmulator { Now = Paint.Blank() }, () => new Held(), Table, null);
        Assert.Equal(("지금은 모르는 화면이에요", "저택 · 노트 · 일일 던전 화면 중 한 곳으로 가 주세요"), (unknown.Title, unknown.Sub));
    }

    // ───── 설정 ─────

    [Fact]
    public void 던전_설정의_기본값은_옛_창과_같고_보상_받기는_꺼져_있다()
    {
        var d = new DungeonSettings();
        Assert.Equal(("haesingung", "hard", 2, 0), (d.DungeonId, d.DifficultyId, d.MaxHours, d.MaxCycles));
        Assert.True(d.Breaks && d.Thumbs && d.Partner);
        Assert.False(d.ClaimReward);
        Assert.Equal(new RunOptions { MaxHours = 2 }, d.ToRunOptions());
        Assert.NotNull(Data.Table(d.DungeonId, d.DifficultyId));
    }

    [Fact]
    public void 던전_설정을_매크로_옵션으로_바꾼다()
    {
        var o = new DungeonSettings { MaxHours = 0, MaxCycles = 200, Breaks = false, Thumbs = false, Partner = false, ClaimReward = true }.ToRunOptions();
        Assert.Equal(new RunOptions { MaxCycles = 200, NoBreaks = true, NoThumbs = true, SkipPartner = true, ClaimReward = true }, o);
        // 이상한 값은 안전한 쪽으로
        var odd = new DungeonSettings { MaxHours = -3, MaxCycles = 1234567 }.ToRunOptions();
        Assert.Equal((0d, DungeonSettings.MaxCustomCycles), (odd.MaxHours, odd.MaxCycles));
        Assert.Equal(0, new DungeonSettings { MaxCycles = -1 }.ToRunOptions().MaxCycles);
    }
}
