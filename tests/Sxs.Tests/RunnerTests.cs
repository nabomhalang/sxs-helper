using System.Text.RegularExpressions;
using Sxs.Core;
using Sxs.Core.Emulators;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>가짜 에뮬레이터: 지금 화면(Now)을 찍어 주고, 누른 점을 적는다. 화면을 바꾸는 것은 시험이 한다 (가짜 게임).</summary>
internal sealed class ScriptEmulator : IEmulator
{
    public Picture? Now { get; set; } = Paint.Blank();

    /// <summary>찍기 직전 (몇 번째 찍기인지 · 0부터).</summary>
    public Action<int>? BeforeCapture { get; set; }

    public Action<int, int>? OnPress { get; set; }

    public int Captures { get; private set; }
    public List<(int X, int Y)> Presses { get; } = [];

    public EmulatorKind Kind => EmulatorKind.Ld;
    public string Name { get; init; } = "LD플레이어";

    /// <summary>준비에서 낼 문제 (없으면 준비됨).</summary>
    public string? PrepareProblem { get; init; }

    /// <summary>켜져 있나 (null = 모름).</summary>
    public bool? Running { get; init; } = true;

    public List<int> Keys { get; } = [];
    public List<string> Shells { get; } = [];

    public Task<string?> PrepareAsync(CancellationToken ct = default) => Task.FromResult(PrepareProblem);
    public Task<bool?> IsRunningAsync(CancellationToken ct = default) => Task.FromResult(Running);

    public Task<string?> ShellAsync(string command, int timeoutMs = 20000, CancellationToken ct = default)
    {
        Shells.Add(command);
        return Task.FromResult<string?>("");
    }

    public Task<ScreenSetting?> ReadScreenAsync(CancellationToken ct = default) => Task.FromResult<ScreenSetting?>(null);

    public Action<int>? OnKey { get; set; }

    public Task<bool> KeyAsync(int key, CancellationToken ct = default)
    {
        Keys.Add(key);
        OnKey?.Invoke(key);
        return Task.FromResult(true);
    }

    public Task<Shot> CaptureAsync(CancellationToken ct = default)
    {
        BeforeCapture?.Invoke(Captures);
        Captures++;
        return Task.FromResult(new Shot(Now, null, Now is null ? "못 찍음" : ""));
    }

    public Task<bool> PressAsync(int x, int y, int x2, int y2, int durationMs, CancellationToken ct = default)
    {
        Presses.Add((x, y));
        OnPress?.Invoke(x, y);
        return Task.FromResult(true);
    }
}

/// <summary>정해 준 값만 내는 난수 (가지를 고르는 시험용). NextDouble = 0.5 · Next(min, max) = min · Next() = 줄 세워 둔 값.</summary>
internal sealed class FixedRandom : IRandom
{
    public Queue<int> Keys { get; } = new();
    private int _counter;

    public double NextDouble() => 0.5;
    public int Next() => Keys.Count > 0 ? Keys.Dequeue() : ++_counter;
    public int Next(int minInclusive, int maxExclusive) => minInclusive;
}

public class DungeonRunnerTests
{
    private static readonly GameData Data = GameData.Load(Paint.DataDir);
    private static readonly ScreenTable Plain = Data.Table("haesingung");
    private static readonly ScreenTable WithClaim = Data.Table("haesingung", "hard", ["claim"]);

    // 누를 칸 (data/screens.toml · dungeons/haesingung/dungeon.toml)
    private static readonly Box Card = new(160, 690, 740, 930);
    private static readonly Box Match = new(500, 1348, 860, 1398);
    private static readonly Box Accept = new(490, 1350, 820, 1402);
    private static readonly Box Decline = new(90, 1352, 410, 1405);
    private static readonly Box Ready = new(290, 1160, 610, 1226);
    private static readonly Box Back = new(28, 1492, 150, 1552);
    private static readonly Box Claim = new(500, 1502, 820, 1550);
    private static readonly Box NextArrow = new(830, 585, 882, 655);
    private static readonly Box PrevArrow = new(20, 585, 70, 655);
    private static readonly Box HardTab = new(550, 1492, 635, 1555);

    private static bool In(Box b, (int X, int Y) p) => p.X >= b.X0 && p.X <= b.X1 && p.Y >= b.Y0 && p.Y <= b.Y1;

    private static Picture Screen(params string[] refs)
    {
        var frame = Paint.Blank();
        foreach (var name in refs) frame = frame.With(WithClaim.Templates[name], WithClaim.Pos[name].X, WithClaim.Pos[name].Y);
        return frame;
    }

    private static Picture Titled(Picture frame, string dungeon, string difficulty) =>
        frame.With(Plain.Combos.Single(c => c.Dungeon == dungeon && c.Difficulty == difficulty).Title, Plain.TitleAt.X, Plain.TitleAt.Y);

    private static Picture MyName(Picture frame, int slot) =>
        frame.WithRect(NameReader.Slots[slot].X + 50, 1160, 100, 18, 250, 214, 60);

    private static Picture ThumbAt(Picture frame, params int[] slots)
    {
        var thumb = Paint.Ref("ref/thumb_off.png");
        foreach (int i in slots) frame = frame.With(thumb, Marks.ThumbSlots[i].X, Marks.ThumbSlots[i].Y);
        return frame;
    }

    private static readonly Picture List = Screen("title", "list_card");
    private static readonly Picture ReadyHard = Titled(Screen("title", "match_btn"), "haesingung", "hard");
    private static readonly Picture MatchingHard = Titled(Screen("cancel_btn"), "haesingung", "hard");
    private static readonly Picture AcceptMe = MyName(Screen("accept_btn", "decline_btn"), 1);
    private static readonly Picture AcceptNoName = Screen("accept_btn", "decline_btn");
    private static readonly Picture Prep = Screen("ready_btn");
    private static readonly Picture Lobby = Screen("lobby_title").WithRect(300, 650, 60, 60, 204, 207, 103).WithRect(300, 950, 60, 60, 204, 207, 103);
    private static readonly Picture Result = Screen("result_btn", "back_btn");
    private static readonly Picture ResultClaim = Screen("claim_btn", "back_btn");
    private static readonly Picture ResultDone = Screen("done_btn", "back_btn");
    private static readonly Picture Home = Screen("home_label");
    private static readonly Picture Battle = Paint.Blank();

    private sealed class FakePeople : IPeopleBook
    {
        public int BlackCount { get; init; }
        public string ReaderProblem { get; init; } = "";
        public Func<MatchNames, BlackHit?> Answer { get; set; } = _ => null;
        public List<bool> Remembered { get; } = [];

        public BlackHit? Check(Picture frame, MatchNames names, bool remember)
        {
            Remembered.Add(remember);
            return Answer(names);
        }
    }

    private sealed class FakeConfirm(Picture dialog) : IClaimConfirmFinder
    {
        public static readonly Box Ok = new(480, 900, 800, 980);
        public static readonly Box Tap = new(538, 916, 742, 964);
        public int Looks { get; private set; }

        public ClaimConfirm? Find(Picture frame)
        {
            Looks++;
            return ReferenceEquals(frame, dialog) ? new ClaimConfirm(Ok, Tap) : null;
        }
    }

    /// <summary>시험 한 판: 가짜 에뮬레이터 · 가짜 시계 · 기록.</summary>
    private sealed class Rig
    {
        public ScriptEmulator Emulator { get; } = new();
        public VirtualClock Clock { get; } = new(new DateTime(2026, 1, 1, 9, 0, 0));
        public ListRunLog Log { get; } = new();
        public IRandom Random { get; set; } = new SystemRandom(1);
        public Func<bool>? Stop { get; set; }
        public IPeopleBook? People { get; set; }
        public IClaimConfirmFinder? Confirm { get; set; }
        public Atlas? Atlas { get; set; }

        /// <summary>이만큼 찍으면 멈춘다 (시험이 끝없이 돌지 않게).</summary>
        public int MaxCaptures { get; set; } = 300;

        public DungeonRunner Build(RunOptions? options = null) =>
            DungeonRunner.Create(Data, "haesingung", "hard", options ?? new RunOptions(), new RunParts
            {
                Emulator = Emulator,
                Clock = Clock,
                Random = Random,
                Log = Log,
                StopRequested = () => Stop?.Invoke() ?? Emulator.Captures >= MaxCaptures,
                People = People,
                ClaimConfirm = Confirm,
                Atlas = Atlas,
            });

        public Task<int> Run(RunOptions? options = null) => Build(options).RunAsync();

        /// <summary>기록에서 시각과 누른 점 · 시간을 뺀 것.</summary>
        public List<string> Said => Log.Lines.Select(l => Regex.Replace(l[16..], @"\d+,\d+ · \d+ms", "@")).ToList();
    }

    // ---------- 한 바퀴 ----------

    [Fact]
    public async Task 목록에서_결과까지_한_바퀴를_돈다()
    {
        var rig = new Rig();
        var e = rig.Emulator;
        string state = "list";
        int since = 0;
        void Go(string next, Picture picture)
        {
            state = next;
            since = e.Captures;
            e.Now = picture;
        }
        Go("list", List);
        e.BeforeCapture = n =>
        {
            if (state == "matching" && n - since >= 3) Go("accept", AcceptMe);
            if (state == "battle" && n - since >= 3) Go("result", ThumbAt(Result, 0, 2));
        };
        e.OnPress = (x, y) =>
        {
            var p = (x, y);
            switch (state)
            {
                case "list" when In(Card, p): Go("ready", ReadyHard); break;
                case "ready" when In(Match, p): Go("matching", MatchingHard); break;
                case "accept" when In(Accept, p): Go("prep", Prep); break;
                case "prep" when In(Ready, p): Go("lobby", Lobby); break;
                case "lobby" when y < 800: Go("battle", Battle); break;
                case "result" when In(Back, p): Go("list", List); break;
            }
        };

        int cycles = await rig.Run(new RunOptions { MaxCycles = 1 });

        Assert.Equal(1, cycles);
        Assert.Equal(
            [
                "시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 최대 1바퀴)",
                "목록 → 해신궁 유적",
                "던전 화면 · 해신궁 유적 · 어려움 → 매칭",
                "매칭 기다리는 중 · 해신궁 유적 · 어려움",
                "매칭 성공 → 수락",
                "전투 준비 → 준비",
                "  준비 눌렀어요 (@)",
                "로비 맵 → 투표",
                "  투표했어요 (@)",
                "결과 화면 → 나가기",
                "  따봉 2명 줬어요",
                "한 바퀴 끝 · 1번째",
                "정한 횟수를 채워서 멈춰요",
            ],
            rig.Said);
        // 누른 차례: 카드 → 매칭 → 수락 → 준비 → 로비 맨 위 칸 → 따봉 둘 → 나가기
        var p = e.Presses;
        Assert.Equal(8, p.Count);
        Assert.True(In(Card, p[0]) && In(Match, p[1]) && In(Accept, p[2]) && In(Ready, p[3]));
        Assert.True(In(new Box(302, 652, 358, 708), p[4]), p[4].ToString());
        var thumbs = new[] { p[5], p[6] }.Select(t => t.X < 300 ? 0 : 2).OrderBy(i => i);
        Assert.Equal([0, 2], thumbs);
        Assert.True(In(Back, p[7]));
        Assert.Equal("starting", rig.Log.Statuses[0].State);
        Assert.Equal("stopped", rig.Log.Statuses[^1].State);
        Assert.Equal(1, rig.Log.Statuses[^1].Cycles);
        Assert.Contains(rig.Log.Statuses, s => s.State == "matching");
    }

    [Fact]
    public async Task 누를_칸은_마지막으로_본_화면에_맞춘다()
    {
        // 처음 볼 때는 카드가 제자리, 누르기 직전 다시 볼 때는 목록이 300 밀려 있다 → 밀린 자리를 눌러야 한다
        var rig = new Rig();
        var card = Plain.Templates["list_card"];
        var (cx, cy) = Plain.Pos["list_card"];
        var moved = Screen("title").With(card, cx, cy + 300);
        rig.Emulator.Now = List;
        rig.Emulator.BeforeCapture = n => rig.Emulator.Now = n == 0 ? List : moved;
        rig.Stop = () => rig.Emulator.Presses.Count >= 1;

        await rig.Run();

        var press = Assert.Single(rig.Emulator.Presses);
        Assert.True(In(new Box(Card.X0, Card.Y0 + 300, Card.X1, Card.Y1 + 300), press), press.ToString());
        Assert.False(In(Card, press));
    }

    // ---------- 보상 수령 ----------

    [Fact]
    public async Task 보상_수령을_끄면_받지_않고_나가기를_누른다()
    {
        // 12-22 자기야: 끄면 기다리지 말고 그냥 나가서 다시 돌기 — 일일 보상 수령 횟수를 안 쓰고 계속 반복
        var rig = new Rig { MaxCaptures = 6 };
        rig.Emulator.Now = ResultClaim;
        var runner = rig.Build(new RunOptions());

        Assert.False(runner.ClaimReward);
        Assert.Contains(runner.Table.Rows, r => r.Name == "result_skip");
        await runner.RunAsync();

        Assert.NotEmpty(rig.Emulator.Presses);
        Assert.All(rig.Emulator.Presses, p => Assert.True(In(new Box(28, 1492, 150, 1552), p) && !In(Claim, p), $"{p}"));
        Assert.Contains("결과 화면 (보상은 안 받음) → 나가기", rig.Said);
        Assert.DoesNotContain(rig.Said, l => l.StartsWith("결과 화면에 「보상 수령」이 남아 있어요", StringComparison.Ordinal));
        Assert.Contains(rig.Log.Statuses, s => s.State == "result_skip");
    }

    private static readonly Box LeaveOk = new(468, 884, 764, 958);

    [Fact]
    public async Task 보상을_안_받고_나가면_뜨는_확인_창에서_확인을_누르고_바퀴를_센다()
    {
        // 12-22 자기야가 보내 준 창: 「일일 던전 보상을 수령하지 않았어요. 던전에서 나가시겠어요?」 (취소 · 확인)
        var popup = LeaveRulesTests.Popup();
        var rig = new Rig();
        var e = rig.Emulator;
        e.Now = ResultClaim;
        e.OnPress = (x, y) =>
        {
            if (ReferenceEquals(e.Now, ResultClaim) && In(Back, (x, y))) e.Now = popup;
            else if (ReferenceEquals(e.Now, popup) && In(LeaveOk, (x, y))) e.Now = List;
        };

        await rig.Run(new RunOptions { MaxCycles = 1 });

        Assert.Equal(
            [
                "시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 최대 1바퀴)",
                "결과 화면 (보상은 안 받음) → 나가기",
                "  따봉 줄 사람이 없어요",
                "  확인 창 (보상을 받지 않고 나가기) → 확인 (@)",
                "한 바퀴 끝 · 1번째",
                "정한 횟수를 채워서 멈춰요",
            ],
            rig.Said);
        Assert.Equal(2, e.Presses.Count);
        Assert.True(In(Back, e.Presses[0]) && In(LeaveOk, e.Presses[1]) && !e.Presses.Any(p => In(Claim, p)));
        Assert.Same(List, e.Now);       // 정한 횟수로 멈춰도 창은 닫고 멈춘다
        Assert.Contains(rig.Log.Statuses, s => s.State == "leave_confirm");
    }

    [Fact]
    public async Task 나가기_확인_창에서_확인을_두_번_눌러도_그대로면_멈춘다()
    {
        var popup = LeaveRulesTests.Popup();
        var rig = new Rig();
        var e = rig.Emulator;
        e.Now = ResultClaim;
        e.OnPress = (x, y) =>
        {
            if (ReferenceEquals(e.Now, ResultClaim) && In(Back, (x, y))) e.Now = popup;
        };

        await rig.Run();

        Assert.Equal(3, e.Presses.Count);
        Assert.True(In(Back, e.Presses[0]) && In(LeaveOk, e.Presses[1]) && In(LeaveOk, e.Presses[2]));
        Assert.Equal("나가기 확인 창에서 「확인」을 2번 눌러도 그대로라 멈춰요", rig.Said[^1]);
    }

    [Fact]
    public async Task 나가기_확인_창은_매크로가_나가기를_누른_뒤에만_누른다()
    {
        // 같은 꼴의 창(게임 종료 · 루나 기부 …)을 잘못 누르지 않게 — 처음부터 떠 있는 창은 모르는 화면이다
        var rig = new Rig { MaxCaptures = 30 };
        rig.Emulator.Now = LeaveRulesTests.Popup();

        await rig.Run();

        Assert.Empty(rig.Emulator.Presses);
        Assert.DoesNotContain(rig.Log.Statuses, s => s.State == "leave_confirm");
    }

    [Fact]
    public async Task 나가기를_눌렀는데_확인_창_없이_넘어가면_그대로_이어_간다()
    {
        var rig = new Rig();
        var e = rig.Emulator;
        e.Now = ResultClaim;
        e.OnPress = (x, y) =>
        {
            if (ReferenceEquals(e.Now, ResultClaim) && In(Back, (x, y))) e.Now = List;
        };

        await rig.Run(new RunOptions { MaxCycles = 1 });

        Assert.Single(e.Presses);
        Assert.Contains("  나가기를 눌렀는데 「보상을 수령하지 않았어요」 확인 창은 안 보였어요", rig.Said);
        Assert.Equal("정한 횟수를 채워서 멈춰요", rig.Said[^1]);
    }

    [Fact]
    public async Task 보상_수령을_켰는데_확인_창을_읽을_수_없으면_나가지_않고_기다린다()
    {
        // 받으려고 켠 사람의 보상을 말없이 건너뛰지 않는다 — 누르지 않고 한 번만 알려 준다
        var rig = new Rig { MaxCaptures = 40 };
        rig.Emulator.Now = ResultClaim;
        var runner = rig.Build(new RunOptions { ClaimReward = true });

        Assert.False(runner.ClaimReward);
        Assert.DoesNotContain(runner.Table.Rows, r => r.Do == "claim" || r.Name == "result_skip");
        await runner.RunAsync();

        Assert.Empty(rig.Emulator.Presses);
        Assert.Equal("시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 제한 없음)", rig.Said[0]);
        Assert.Equal("  (Windows 글자 읽기를 켜지 못했어요 · 확인 창을 읽을 수 없어서 「보상 수령」 이 남은 결과 화면에서는 누르지 않고 기다려요)", rig.Said[1]);
        Assert.Single(rig.Said, l => l.StartsWith("결과 화면에 「보상 수령」이 남아 있어요 · 확인 창을 읽을 수 없어서", StringComparison.Ordinal));
        Assert.All(rig.Log.Statuses.Skip(1).SkipLast(1), s => Assert.Equal("unknown", s.State));
    }

    [Fact]
    public async Task 보상_수령을_켜면_보상_수령_확인_따봉_나가기_순서로_누른다()
    {
        var dialog = Paint.Blank().WithRect(100, 700, 700, 400, 60, 60, 70);
        var rig = new Rig { Confirm = new FakeConfirm(dialog) };
        var e = rig.Emulator;
        e.Now = ResultClaim;
        e.OnPress = (x, y) =>
        {
            var p = (x, y);
            if (ReferenceEquals(e.Now, ResultClaim) && In(Claim, p)) e.Now = dialog;
            else if (ReferenceEquals(e.Now, dialog) && In(FakeConfirm.Tap, p)) e.Now = ResultDone;
            else if (ReferenceEquals(e.Now, ResultDone) && In(Back, p)) e.Now = List;
        };

        var runner = rig.Build(new RunOptions { ClaimReward = true, MaxCycles = 1 });
        Assert.True(runner.ClaimReward);
        await runner.RunAsync();

        Assert.Equal(
            [
                "시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 최대 1바퀴 · 결과에서 보상 받기)",
                "결과 화면 → 보상 수령",
                "  보상 수령을 눌렀어요 (@)",
                "  확인 창 (보상 수령 횟수 1회 소모) → 확인 (@)",
                "결과 화면 (획득 완료) → 나가기",
                "  따봉 줄 사람이 없어요",
                "한 바퀴 끝 · 1번째",
                "정한 횟수를 채워서 멈춰요",
            ],
            rig.Said);
        Assert.Equal(3, e.Presses.Count);
        Assert.True(In(Claim, e.Presses[0]) && In(FakeConfirm.Tap, e.Presses[1]) && In(Back, e.Presses[2]));
        Assert.Contains(rig.Log.Statuses, s => s.State == "claim_confirm");
    }

    [Fact]
    public async Task 보상_수령을_세_번_눌러도_그대로면_멈추고_나가기는_누르지_않는다()
    {
        var rig = new Rig { Confirm = new FakeConfirm(Paint.Blank(10, 10)) };
        rig.Emulator.Now = ResultClaim;

        await rig.Run(new RunOptions { ClaimReward = true });

        Assert.Equal(3, rig.Emulator.Presses.Count);
        Assert.All(rig.Emulator.Presses, p => Assert.True(In(Claim, p)));
        Assert.Equal("「보상 수령」을 3번 눌러도 그대로라 멈춰요 (나가기는 누르지 않았어요)", rig.Said[^1]);
        // 다시 누르기 전에 4초는 기다린다 (확인 창 · 「획득 완료」 가 뜰 시간)
        Assert.True(rig.Clock.Now - new DateTime(2026, 1, 1, 9, 0, 0) >= TimeSpan.FromSeconds(8));
    }

    [Fact]
    public async Task 확인을_두_번_눌러도_창이_그대로면_멈춘다()
    {
        var dialog = Paint.Blank().WithRect(100, 700, 700, 400, 60, 60, 70);
        var rig = new Rig { Confirm = new FakeConfirm(dialog) };
        var e = rig.Emulator;
        e.Now = ResultClaim;
        e.OnPress = (x, y) =>
        {
            if (ReferenceEquals(e.Now, ResultClaim) && In(Claim, (x, y))) e.Now = dialog;
        };

        await rig.Run(new RunOptions { ClaimReward = true });

        Assert.Equal(3, e.Presses.Count);
        Assert.True(In(Claim, e.Presses[0]) && In(FakeConfirm.Tap, e.Presses[1]) && In(FakeConfirm.Tap, e.Presses[2]));
        Assert.Equal("보상 수령 확인 창에서 「확인」을 2번 눌러도 그대로라 멈춰요", rig.Said[^1]);
    }

    [Fact]
    public async Task 확인_창은_다_뜬_뒤에만_누른다()
    {
        // 뜨는 중: 단추가 볼 때마다 다른 자리 → 누르지 않는다. 12초가 지나면 더 찾지 않고 기다린다고 적는다
        var dialog = Paint.Blank().WithRect(100, 700, 700, 400, 60, 60, 70);
        int looks = 0;
        var moving = new MovingConfirm(dialog, () => looks++);
        var rig = new Rig { Confirm = moving, MaxCaptures = 120 };
        var e = rig.Emulator;
        e.Now = ResultClaim;
        e.OnPress = (x, y) => e.Now = dialog;

        await rig.Run(new RunOptions { ClaimReward = true });

        Assert.Single(e.Presses);       // 「보상 수령」 한 번뿐 — 확인은 안 눌렀다
        Assert.True(looks >= 4);
        Assert.Contains("  보상 수령을 눌렀는데 확인 창도 「획득 완료」도 못 알아봤어요 · 더 누르지 않고 기다려요", rig.Said);
    }

    private sealed class MovingConfirm(Picture dialog, Action looked) : IClaimConfirmFinder
    {
        private int _n;

        public ClaimConfirm? Find(Picture frame)
        {
            if (!ReferenceEquals(frame, dialog)) return null;
            looked();
            int d = 10 * ++_n;
            return new ClaimConfirm(new Box(480 - d, 900, 800 + d, 980), new Box(538, 916, 742, 964));
        }
    }

    [Theory]
    [InlineData(0, 0, 0, 0, true)]
    [InlineData(3, -3, 3, -3, true)]
    [InlineData(4, 0, 0, 0, false)]
    [InlineData(0, 0, 0, -4, false)]
    public void 두_칸이_같은_자리인가(int a, int b, int c, int d, bool same)
    {
        Assert.Equal(same, DungeonRunner.SameBox(new Box(100, 200, 300, 400), new Box(100 + a, 200 + b, 300 + c, 400 + d)));
    }

    // ---------- 매칭 · 수락 ----------

    [Fact]
    public async Task 다른_던전에서_매칭_중이면_한_번_더_보고_취소하고_잡힌_매칭은_거절한다()
    {
        var other = Titled(Screen("cancel_btn"), "gisinsan", "hard");
        var rig = new Rig();
        var e = rig.Emulator;
        e.Now = other;
        e.OnPress = (x, y) =>
        {
            if (ReferenceEquals(e.Now, other)) e.Now = AcceptMe;        // 취소를 눌렀지만 그 전에 매칭이 잡혔다
        };
        rig.Stop = () => e.Presses.Count >= 2;

        await rig.Run();

        Assert.Equal(
            [
                "시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 제한 없음)",
                "매칭 기다리는 중 · 기신산 · 어려움",
                "  고른 곳(해신궁 유적 · 어려움)이 아닌 기신산 · 어려움 에서 매칭 중이라 취소했어요 (@)",
                "매칭 성공 → 수락",
                "  고른 곳(해신궁 유적 · 어려움)이 아닌 던전 매칭이 잡혀서 거절했어요 (@)",
                "멈춰 달라는 요청이 와서 멈춰요",
            ],
            rig.Said);
        Assert.True(In(Match, e.Presses[0]));       // 「매칭 취소」 는 「매칭」 과 같은 자리
        Assert.True(In(Decline, e.Presses[1]));
        Assert.Equal(300, rig.Clock.Delays[0]);     // 처음 본 것은 0.3초 뒤 다시 본다
    }

    [Fact]
    public async Task 매칭_취소를_세_번_눌러도_그대로면_멈춘다()
    {
        var rig = new Rig();
        rig.Emulator.Now = Titled(Screen("cancel_btn"), "yggdrasil", "normal");

        await rig.Run();

        Assert.Equal(3, rig.Emulator.Presses.Count);
        Assert.Equal("이그드라실 · 일반 매칭 취소를 3번 눌러도 그대로라 멈춰요", rig.Said[^1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 파트너가_낀_매칭은_고른_대로_수락하거나_거절한다(bool skip)
    {
        var rig = new Rig();
        rig.Emulator.Now = MyName(Screen("accept_btn_p", "decline_btn_p"), 0);
        rig.Stop = () => rig.Emulator.Presses.Count >= 1;

        await rig.Run(new RunOptions { SkipPartner = skip });

        var press = Assert.Single(rig.Emulator.Presses);
        Assert.True(In(skip ? new Box(90, 1445, 410, 1498) : new Box(490, 1443, 820, 1495), press), press.ToString());
        Assert.Equal("매칭 성공 (파트너 포함) → 수락", rig.Said[1]);
        if (skip) Assert.Equal("  파트너가 낀 매칭이라 거절했어요 (-SkipPartner · @)", rig.Said[2]);
        Assert.Contains("파트너 매칭 거절", skip ? rig.Said[0] : "파트너 매칭 거절");
    }

    [Fact]
    public async Task 내_이름이_안_보이면_다섯_번_더_찍어_보고_그래도_없으면_수락한다()
    {
        // 장부가 없어도 블랙리스트가 켜져 있으면 이름이 보일 때까지 기다린다 (찍는 횟수가 옵션에 달려 있다)
        var rig = new Rig();
        rig.Emulator.Now = AcceptNoName;
        rig.Stop = () => rig.Emulator.Presses.Count >= 1;

        await rig.Run();

        Assert.Equal(7, rig.Emulator.Captures);     // 처음 · 누르기 전 · 다섯 번 더
        Assert.Equal(5, rig.Clock.Delays.Count(d => d == 350));
        Assert.Equal("  (같이 잡힌 사람 이름이 안 보여서 확인 못 했어요)", rig.Said[2]);
        Assert.True(In(Accept, Assert.Single(rig.Emulator.Presses)));
    }

    [Fact]
    public async Task 블랙리스트를_끄면_이름을_기다리지_않는다()
    {
        var people = new FakePeople { BlackCount = 3 };
        var rig = new Rig { People = people };
        rig.Emulator.Now = AcceptNoName;
        rig.Stop = () => rig.Emulator.Presses.Count >= 1;

        await rig.Run(new RunOptions { NoBlacklist = true });

        Assert.Equal(2, rig.Emulator.Captures);
        Assert.Empty(people.Remembered);
        Assert.Equal("시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 제한 없음 · 블랙리스트 끔)", rig.Said[0]);
    }

    [Fact]
    public async Task 이름이_늦게_그려지면_그려진_화면을_읽는다()
    {
        var people = new FakePeople { BlackCount = 1 };
        MatchNames? got = null;
        people.Answer = names =>
        {
            got = names;
            return null;
        };
        var rig = new Rig { People = people };
        var e = rig.Emulator;
        e.Now = AcceptNoName;
        e.BeforeCapture = n => e.Now = n >= 4 ? AcceptMe : AcceptNoName;     // 다섯 번째 찍을 때부터 이름이 보인다
        rig.Stop = () => e.Presses.Count >= 1;

        await rig.Run();

        Assert.Equal(5, e.Captures);
        Assert.Equal(1, got!.Me);
        Assert.Equal([0, 2, 3], got.Others.Select(o => o.Slot));
        Assert.Equal("시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 제한 없음 · 블랙리스트 1명)", rig.Said[0]);
        Assert.DoesNotContain(rig.Said, l => l.Contains("확인 못 했어요", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 블랙리스트에_있는_사람이_있으면_거절한다()
    {
        var people = new FakePeople { BlackCount = 1, Answer = _ => new BlackHit("지어낸이름", "이름 그림 0.95") };
        var rig = new Rig { People = people };
        rig.Emulator.Now = AcceptMe;
        rig.Stop = () => rig.Emulator.Presses.Count >= 1;

        await rig.Run();

        Assert.True(In(Decline, Assert.Single(rig.Emulator.Presses)));
        Assert.Equal("  블랙리스트에 있는 「지어낸이름」 님이 있어서 거절했어요 (이름 그림 0.95 · @)", rig.Said[2]);
        // 거절 뒤에는 3 ~ 6초 기다린다
        Assert.InRange(rig.Clock.Delays[^1], 3000, 6000);
    }

    [Fact]
    public async Task 이름을_살피다_오류가_나면_막지_않고_수락한다()
    {
        var people = new FakePeople { Answer = _ => throw new InvalidOperationException("장부가 깨졌어요") };
        var rig = new Rig { People = people };
        rig.Emulator.Now = AcceptMe;
        rig.Stop = () => rig.Emulator.Presses.Count >= 1;

        await rig.Run();

        Assert.Equal("  (이름을 못 읽었어요: 장부가 깨졌어요)", rig.Said[2]);
        Assert.True(In(Accept, Assert.Single(rig.Emulator.Presses)));
    }

    [Fact]
    public async Task 이름을_기다리는_사이_수락_창이_사라지면_누르지_않는다()
    {
        var rig = new Rig { MaxCaptures = 30 };
        var e = rig.Emulator;
        e.Now = AcceptNoName;
        e.BeforeCapture = n => e.Now = n >= 3 ? Battle : AcceptNoName;

        await rig.Run();

        Assert.Empty(e.Presses);
        Assert.DoesNotContain(rig.Said, l => l.Contains("확인 못 했어요", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 같은_수락_창은_최근_만난_사람에_한_번만_남긴다()
    {
        var people = new FakePeople();
        var rig = new Rig { People = people };
        var e = rig.Emulator;
        e.Now = AcceptMe;
        int presses = 0;
        e.OnPress = (_, _) =>
        {
            presses++;
            if (presses == 2) e.Now = Battle;       // 두 번 눌러야 넘어간다 (게임이 늦게 받음)
        };
        e.BeforeCapture = n =>
        {
            if (presses == 2 && ReferenceEquals(e.Now, Battle) && n % 7 == 0) e.Now = AcceptMe;     // 새 수락 창
        };
        rig.Stop = () => e.Presses.Count >= 3;

        await rig.Run();

        Assert.Equal([true, false, true], people.Remembered);
    }

    // ---------- 준비 · 로비 ----------

    [Fact]
    public async Task 준비를_눌러도_그대로면_3초_뒤_다시_누르고_세_번까지만_누른다()
    {
        var rig = new Rig { MaxCaptures = 60 };
        rig.Emulator.Now = Prep;

        await rig.Run();

        Assert.Equal(3, rig.Emulator.Presses.Count);
        Assert.All(rig.Emulator.Presses, p => Assert.True(In(Ready, p)));
        Assert.Equal(3, rig.Said.Count(l => l == "  준비를 눌렀는데 아직 그대로예요 (@) · 다시 볼게요"));
        Assert.Single(rig.Said, l => l == "전투 준비 → 준비");
    }

    [Fact]
    public async Task 로비에서_노란_칸을_못_찾으면_그냥_둔다()
    {
        var rig = new Rig { MaxCaptures = 30 };
        rig.Emulator.Now = Screen("lobby_title");

        await rig.Run();

        Assert.Empty(rig.Emulator.Presses);
        Assert.Single(rig.Said, l => l == "  (노란 칸을 못 찾아서 그냥 둬요)");
    }

    [Fact]
    public async Task 로비는_한_번_나올_때_한_번만_투표한다()
    {
        var rig = new Rig { MaxCaptures = 30 };
        rig.Emulator.Now = Lobby;

        await rig.Run();

        Assert.Single(rig.Emulator.Presses);
        Assert.Single(rig.Said, l => l == "  투표했어요 (@)");
    }

    // ---------- 던전 화면 길 찾기 ----------

    [Fact]
    public async Task 다른_던전_화면이면_화살표와_탭으로_고른_곳까지_간다()
    {
        var gisin = Titled(Screen("title", "match_btn"), "gisinsan", "hard");
        var normal = Titled(Screen("title", "match_btn"), "haesingung", "normal");
        var rig = new Rig();
        var e = rig.Emulator;
        e.Now = gisin;
        e.OnPress = (x, y) =>
        {
            var p = (x, y);
            if (ReferenceEquals(e.Now, gisin) && In(NextArrow, p)) e.Now = normal;
            else if (ReferenceEquals(e.Now, normal) && In(HardTab, p)) e.Now = ReadyHard;
        };

        await rig.Run(new RunOptions { StopAtTarget = true });

        Assert.Equal(
            [
                "시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 제한 없음)",
                "던전 화면 · 기신산 · 어려움",
                "  해신궁 유적 · 어려움 쪽으로 오른쪽 화살표 (@)",
                "던전 화면 · 해신궁 유적 · 일반",
                "  해신궁 유적 · 어려움 쪽으로 「어려움」 탭 (@)",
                "던전 화면 · 해신궁 유적 · 어려움 → 매칭",
                "(시험) 해신궁 유적 · 어려움 화면까지 왔어요 · 매칭은 안 누르고 멈춰요",
            ],
            rig.Said);
        Assert.Equal(2, e.Presses.Count);
    }

    [Fact]
    public async Task 제목을_모르는_던전_화면은_두_번_보고_넘기다가_못_찾으면_멈춘다()
    {
        var rig = new Rig();
        rig.Emulator.Now = Screen("title", "match_btn");

        await rig.Run();

        int limit = Data.Dungeons.Sum(d => d.Difficulties.Count) + 2;        // 제목 수 + 2
        Assert.Equal(limit, rig.Emulator.Presses.Count);
        // 고른 난이도 탭 → 화살표 → 탭 → …
        Assert.All(rig.Emulator.Presses.Select((p, i) => (p, i)), x => Assert.True(In(x.i % 2 == 0 ? HardTab : NextArrow, x.p)));
        Assert.Equal("던전 화면 · 모르는 던전", rig.Said[1]);
        Assert.Equal($"해신궁 유적 · 어려움을 {limit}번 넘겨도 못 찾아서 멈춰요 (잠겨 있거나 아직 없는 던전일 수 있어요)", rig.Said[^1]);
        Assert.Equal(400, rig.Clock.Delays[0]);
    }

    [Fact]
    public async Task 고른_던전의_모르는_난이도에_있으면_탭_한_번으로_간다()
    {
        // 해신궁 유적의 악몽처럼 자료에 없는 난이도가 열려 있을 때
        var rig = new Rig();
        var e = rig.Emulator;
        e.Now = Screen("title", "match_btn");
        e.OnPress = (x, y) => { if (In(HardTab, (x, y))) e.Now = ReadyHard; };

        await rig.Run(new RunOptions { StopAtTarget = true });

        Assert.Single(e.Presses);
        Assert.Equal("  해신궁 유적 · 어려움 쪽으로 「어려움」 탭 (@)", rig.Said[2]);
    }

    [Fact]
    public async Task 고른_난이도가_잠겨_있으면_아무것도_안_누르고_멈춘다()
    {
        var rig = new Rig();
        rig.Emulator.Now = Titled(Screen("title", "locked_label"), "haesingung", "hard");

        await rig.Run();

        Assert.Empty(rig.Emulator.Presses);
        Assert.Equal(
            [
                "시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 제한 없음)",
                "잠긴 난이도 화면 · 해신궁 유적 · 어려움",
                "해신궁 유적 · 어려움이 아직 잠겨 있어서 멈춰요 (게임의 「해제 조건」 을 채우면 돌 수 있어요)",
            ],
            rig.Said);
    }

    [Fact]
    public async Task 다른_던전의_잠긴_난이도에_있으면_거기서_고른_곳까지_간다()
    {
        // 황천각 · 지옥은 조건을 채우기 전에도 화면이 열린다
        var hell = Titled(Screen("title", "locked_label"), "hwangcheongak", "hell");
        var normal = Titled(Screen("title", "match_btn"), "hwangcheongak", "normal");
        var rig = new Rig();
        var e = rig.Emulator;
        e.Now = hell;
        e.OnPress = (x, y) =>
        {
            if (!In(PrevArrow, (x, y))) return;
            e.Now = ReferenceEquals(e.Now, hell) ? normal : ReadyHard;
        };

        await rig.Run(new RunOptions { StopAtTarget = true });

        Assert.Equal(2, e.Presses.Count);
        Assert.Equal("잠긴 난이도 화면 · 황천각 · 지옥", rig.Said[1]);
        Assert.Equal("  해신궁 유적 · 어려움 쪽으로 왼쪽 화살표 (@)", rig.Said[2]);
        Assert.Equal("(시험) 해신궁 유적 · 어려움 화면까지 왔어요 · 매칭은 안 누르고 멈춰요", rig.Said[^1]);
    }

    [Fact]
    public async Task 잠긴_화면만_이어지면_넘기다가_멈춘다()
    {
        var rig = new Rig();
        rig.Emulator.Now = Titled(Screen("title", "locked_label"), "hwangcheongak", "hell");

        await rig.Run();

        int limit = Data.Dungeons.Sum(d => d.Difficulties.Count) + 2;
        Assert.Equal(limit, rig.Emulator.Presses.Count);
        Assert.Contains($"{limit}번 넘겨도 못 찾아서 멈춰요", rig.Said[^1]);
    }

    // ---------- 멈추는 조건 ----------

    [Fact]
    public async Task 같은_화면에서_여섯_번_눌러도_안_넘어가면_멈춘다()
    {
        var rig = new Rig();
        rig.Emulator.Now = Home;

        await rig.Run();

        Assert.Equal(6, rig.Emulator.Presses.Count);
        Assert.Equal("같은 화면(home)에서 6번 눌러도 안 넘어가서 멈춰요", rig.Said[^1]);
        Assert.Equal("저택 → 노트", rig.Said[1]);
    }

    [Fact]
    public async Task 화면을_열_번_연달아_못_찍으면_멈춘다()
    {
        var rig = new Rig();
        rig.Emulator.Now = null;

        await rig.Run();

        Assert.Equal(10, rig.Emulator.Captures);
        Assert.Equal(Enumerable.Repeat(3000, 9), rig.Clock.Delays);
        Assert.Equal("화면을 10번 연속 못 찍어서 멈춰요 (LD플레이어를 껐다 켜 주세요)", rig.Said[^1]);
    }

    [Fact]
    public async Task 화면_크기가_다르면_멈춘다()
    {
        var rig = new Rig();
        rig.Emulator.Now = Paint.Blank(1600, 900);

        await rig.Run();

        Assert.Equal("화면 크기가 1600x900 이에요. 900x1600 세로에서만 돌아서 멈춰요", rig.Said[^1]);
        Assert.Empty(rig.Emulator.Presses);
    }

    [Fact]
    public async Task 아는_화면이_오래_안_나오면_멈춘다()
    {
        var rig = new Rig { MaxCaptures = 100000 };
        rig.Emulator.Now = Battle;

        await rig.Run(new RunOptions { IdleLimitMin = 1 });

        Assert.Equal("아는 화면이 1분 동안 안 나와서 멈춰요", rig.Said[^1]);
        Assert.Empty(rig.Emulator.Presses);
        Assert.InRange((rig.Clock.Now - new DateTime(2026, 1, 1, 9, 0, 0)).TotalSeconds, 60, 61);
    }

    [Fact]
    public async Task 정한_시간이_지나면_멈춘다()
    {
        var rig = new Rig { MaxCaptures = 100000 };
        rig.Emulator.Now = Battle;

        await rig.Run(new RunOptions { MaxHours = 0.01 });

        Assert.Equal("시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 최대 0.01시간)", rig.Said[0]);
        Assert.Equal("정한 시간(0.01시간)이 지나서 멈춰요", rig.Said[^1]);
    }

    [Fact]
    public async Task 멈춰_달라고_하면_다음_바퀴_맨_위에서_멈춘다()
    {
        var rig = new Rig { Stop = () => true };

        await rig.Run();

        Assert.Equal(0, rig.Emulator.Captures);
        Assert.Equal(["시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 제한 없음)", "멈춰 달라는 요청이 와서 멈춰요"], rig.Said);
    }

    [Fact]
    public async Task 취소하면_기다리던_중에도_멈춘다()
    {
        var rig = new Rig { MaxCaptures = 100000 };
        rig.Emulator.Now = Battle;
        using var cancel = new CancellationTokenSource();
        rig.Emulator.BeforeCapture = n =>
        {
            if (n == 5) cancel.Cancel();
        };

        await rig.Build().RunAsync(cancel.Token);

        Assert.Equal("멈춰 달라는 요청이 와서 멈춰요", rig.Said[^1]);
        Assert.Equal("stopped", rig.Log.Statuses[^1].State);
    }

    // ---------- 쉬는 시간 · 따봉 ----------

    private static Rig TwoScreenGame(IRandom random)
    {
        // 결과 → (나가기) → 목록 → (카드) → 결과 … 만 오가는 가짜 게임
        var rig = new Rig { Random = random, MaxCaptures = 2000 };
        var e = rig.Emulator;
        e.Now = Result;
        e.OnPress = (x, y) =>
        {
            var p = (x, y);
            if (ReferenceEquals(e.Now, Result) && In(Back, p)) e.Now = List;
            else if (ReferenceEquals(e.Now, List) && In(Card, p)) e.Now = Result;
        };
        return rig;
    }

    [Fact]
    public async Task 바퀴를_채우면_목록에서_쉬고_다음_쉴_때를_다시_정한다()
    {
        var rig = TwoScreenGame(new FixedRandom());         // 쉴 때 = 5바퀴 · 쉬는 시간 = 5.0분

        await rig.Run(new RunOptions { MaxCycles = 6, NoThumbs = true });

        Assert.Equal("5 바퀴 돌아서 5.0분 쉬어요", Assert.Single(rig.Said, l => l.Contains("쉬어요", StringComparison.Ordinal)));
        Assert.Equal(60, rig.Clock.Delays.Count(d => d == 5000));
        Assert.Equal(60, rig.Log.Statuses.Count(s => s.State == "break"));
        Assert.All(rig.Log.Statuses.Where(s => s.State == "break"), s => Assert.NotNull(s.BreakUntil));
        Assert.Equal(10, rig.Log.Statuses[^1].NextBreak);
        Assert.Null(rig.Log.Statuses[^1].BreakUntil);
        Assert.Equal("한 바퀴 끝 · 6번째", rig.Said[^2]);
    }

    [Fact]
    public async Task 쉬는_시간을_끄면_쉬지_않는다()
    {
        var rig = TwoScreenGame(new FixedRandom());

        await rig.Run(new RunOptions { MaxCycles = 6, NoThumbs = true, NoBreaks = true });

        Assert.DoesNotContain(rig.Said, l => l.Contains("쉬어요", StringComparison.Ordinal));
        Assert.Contains("쉬는 시간 없음", rig.Said[0]);
        Assert.False(rig.Log.Statuses[^1].Breaks);
    }

    [Fact]
    public async Task 쉬는_중에_멈춰_달라고_하면_바로_멈춘다()
    {
        var rig = TwoScreenGame(new FixedRandom());
        DateTime? breakStarted = null;
        rig.Stop = () =>
        {
            var last = rig.Log.Statuses.Count > 0 ? rig.Log.Statuses[^1] : null;
            if (last?.State == "break") breakStarted ??= rig.Clock.Now;
            return breakStarted is { } at && rig.Clock.Now - at >= TimeSpan.FromSeconds(20);
        };

        await rig.Run(new RunOptions { NoThumbs = true });

        Assert.InRange(rig.Clock.Delays.Count(d => d == 5000), 4, 6);
        Assert.Equal("멈춰 달라는 요청이 와서 멈춰요", rig.Said[^1]);
        Assert.Equal("5 바퀴 돌아서 5.0분 쉬어요", rig.Said[^2]);
    }

    [Fact]
    public async Task 따봉은_칸마다_뽑은_난수가_작은_순서로_누른다()
    {
        // PowerShell 판의 Sort-Object { $Rng.Next() }: 칸 차례대로 하나씩 뽑고 작은 것부터
        var random = new FixedRandom();
        foreach (int key in (int[])[30, 10, 20]) random.Keys.Enqueue(key);
        var rig = new Rig { Random = random };
        var e = rig.Emulator;
        e.Now = ThumbAt(Result, 0, 1, 3);
        rig.Stop = () => e.Presses.Count >= 4;

        await rig.Run();

        Assert.Equal("  따봉 3명 줬어요", rig.Said[2]);
        // 칸 0 · 1 · 3 의 열쇠가 30 · 10 · 20 → 1 → 3 → 0 → 나가기
        Assert.Equal([1, 3, 0], e.Presses.Take(3).Select(p => Array.FindIndex(Marks.ThumbSlots, s => p.X >= s.X && p.X <= s.X + 87)));
        Assert.True(In(Back, e.Presses[3]));
    }

    [Fact]
    public async Task 따봉을_끄면_바로_나간다()
    {
        var rig = new Rig();
        rig.Emulator.Now = ThumbAt(Result, 0, 1);
        rig.Stop = () => rig.Emulator.Presses.Count >= 1;

        await rig.Run(new RunOptions { NoThumbs = true });

        Assert.True(In(Back, Assert.Single(rig.Emulator.Presses)));
        Assert.DoesNotContain(rig.Said, l => l.Contains("따봉", StringComparison.Ordinal));
    }

    // ---------- 지도 · 재생 ----------

    [Fact]
    public async Task 던전_흐름_밖_화면은_지도의_이름을_한_번만_적는다()
    {
        var atlas = Atlas.Load(Path.Combine(Paint.DataDir, "atlas"));
        // 지도 화면 하나를 조각으로 그린다 (던전 표가 모르는 것으로)
        AtlasScreen? pick = null;
        Picture? drawn = null;
        foreach (var screen in atlas.Screens)
        {
            var frame = Paint.Blank();
            foreach (var piece in screen.Need) frame = frame.With(piece.Picture, piece.X, piece.Y);
            if (atlas.Find(frame)?.Id != screen.Id || Plain.Find(frame) is not null) continue;
            pick = screen;
            drawn = frame;
            break;
        }
        Assert.NotNull(pick);
        var rig = new Rig { Atlas = atlas, MaxCaptures = 20 };
        rig.Emulator.Now = drawn;

        await rig.Run();

        Assert.Equal($"지금 화면: {pick.Name} · 던전 매크로가 쓰는 화면이 아니라 기다려요", Assert.Single(rig.Said.Skip(1).SkipLast(1)));
        Assert.Contains(rig.Log.Statuses, s => s.State == "unknown" && s.Screen == pick.Id);
        Assert.Empty(rig.Emulator.Presses);
    }

    [Fact]
    public async Task 저장_화면을_재생하면_누르기는_기록에만_남고_다_보여_주면_멈춘다()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sxs-run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Picture[] frames = [List, List, ReadyHard, MatchingHard, AcceptMe];
            for (int i = 0; i < frames.Length; i++) File.WriteAllBytes(Path.Combine(dir, $"f{i + 1:D5}.png"), Paint.Png(frames[i], alpha: true));
            var clock = new VirtualClock(new DateTime(2026, 12, 10, 8, 0, 0));
            var log = new ListRunLog();
            var replay = new ReplayEmulator(ReplayEmulator.FilesIn(dir), m => log.Line(clock.Now, m), () => clock.Advance(900), "LD플레이어");
            var runner = DungeonRunner.Create(Data, "haesingung", "hard", new RunOptions(), new RunParts
            {
                Emulator = replay,
                Clock = clock,
                Random = new SystemRandom(12345),
                Log = log,
                StopRequested = () => replay.Ended,
            });

            await runner.RunAsync();

            var said = log.Lines.Select(l => l[16..]).ToList();
            Assert.Equal("시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 제한 없음)", said[0]);
            Assert.Equal("목록 → 해신궁 유적", said[1]);
            Assert.Matches(@"^  \(시험\) f0000[12]\.png · input swipe \d+ \d+ \d+ \d+ \d+$", said[2]);
            Assert.Equal("멈춰 달라는 요청이 와서 멈춰요", said[^1]);
            Assert.StartsWith("12-10 08:00:00  시작해요", log.Lines[0], StringComparison.Ordinal);
            // 같은 씨앗 · 같은 화면이면 기록이 글자까지 같다
            var clock2 = new VirtualClock(new DateTime(2026, 12, 10, 8, 0, 0));
            var log2 = new ListRunLog();
            var replay2 = new ReplayEmulator(ReplayEmulator.FilesIn(dir), m => log2.Line(clock2.Now, m), () => clock2.Advance(900), "LD플레이어");
            await DungeonRunner.Create(Data, "haesingung", "hard", new RunOptions(), new RunParts
            {
                Emulator = replay2,
                Clock = clock2,
                Random = new SystemRandom(12345),
                Log = log2,
                StopRequested = () => replay2.Ended,
            }).RunAsync();
            Assert.Equal(log.Lines, log2.Lines);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static (List<string> Said, RecordedConfirm Confirm) ReplayClaim(string dir, Picture[] frames, string golden)
    {
        for (int i = 0; i < frames.Length; i++) File.WriteAllBytes(Path.Combine(dir, $"f{i + 1:D5}.png"), Paint.Png(frames[i], alpha: true));
        var clock = new VirtualClock(new DateTime(2026, 12, 10, 8, 0, 0));
        var log = new ListRunLog();
        var replay = new ReplayEmulator(ReplayEmulator.FilesIn(dir), m => log.Line(clock.Now, m), () => clock.Advance(900), "LD플레이어");
        var confirm = new RecordedConfirm(replay, RecordedConfirm.Parse(golden.Split('\n')));
        var runner = DungeonRunner.Create(Data, "haesingung", "hard", new RunOptions { ClaimReward = true }, new RunParts
        {
            Emulator = replay,
            Clock = clock,
            Random = new SystemRandom(7),
            Log = log,
            StopRequested = () => replay.Ended,
            ClaimConfirm = confirm,
        });
        Assert.True(runner.ClaimReward);
        runner.RunAsync().GetAwaiter().GetResult();
        return (log.Lines.Select(l => Regex.Replace(l[16..], @"\d+,\d+ · \d+ms", "@")).ToList(), confirm);
    }

    [Fact]
    public void 재생에서는_적어_둔_답으로_확인_창을_본다()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sxs-claim-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var dialog = Paint.Blank().WithRect(100, 700, 700, 400, 60, 60, 70);
            string folder = Path.GetFileName(dir);
            // 폴더/파일 로 적은 것 · 파일 이름만 적은 것 둘 다 찾는다
            string golden = $"# sxs claim v1\nF {folder}/f00001.png 900x1600\nC -\nF f00002.png 900x1600\nC ok=480,900,800,980 tap=538,916,742,964\n" +
                            "F f00003.png 900x1600\nC -\nF f00004.png 900x1600\nC -\n";
            var (said, confirm) = ReplayClaim(dir, [ResultClaim, dialog, ResultDone, List], golden);

            Assert.Equal("시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 결과에서 보상 받기)", said[0]);      // 「제한 없음」 은 적을 것이 하나도 없을 때만 (PowerShell 판과 같음)
            Assert.Equal("결과 화면 → 보상 수령", said[1]);
            Assert.Matches(@"^  \(시험\) f00001\.png · input swipe ", said[2]);
            Assert.Equal("  보상 수령을 눌렀어요 (@)", said[3]);
            Assert.Matches(@"^  \(시험\) f00002\.png · input swipe ", said[4]);
            Assert.Equal("  확인 창 (보상 수령 횟수 1회 소모) → 확인 (@)", said[5]);
            Assert.Equal("결과 화면 (획득 완료) → 나가기", said[6]);
            Assert.Equal("멈춰 달라는 요청이 와서 멈춰요", said[^1]);
            Assert.Equal(2, confirm.Asked);     // 처음 본 것 · 다 떴는지 다시 본 것 (둘 다 f00002)
            // 「확인」 은 적힌 누를 칸 안을 눌렀다
            var tap = Regex.Match(ReplayRaw(dir, golden)[4], @"input swipe (\d+) (\d+) ");
            Assert.InRange(int.Parse(tap.Groups[1].Value), 538, 742);
            Assert.InRange(int.Parse(tap.Groups[2].Value), 916, 964);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static List<string> ReplayRaw(string dir, string golden)
    {
        var clock = new VirtualClock(new DateTime(2026, 12, 10, 8, 0, 0));
        var log = new ListRunLog();
        var replay = new ReplayEmulator(ReplayEmulator.FilesIn(dir), m => log.Line(clock.Now, m), () => clock.Advance(900), "LD플레이어");
        DungeonRunner.Create(Data, "haesingung", "hard", new RunOptions { ClaimReward = true }, new RunParts
        {
            Emulator = replay,
            Clock = clock,
            Random = new SystemRandom(7),
            Log = log,
            StopRequested = () => replay.Ended,
            ClaimConfirm = new RecordedConfirm(replay, RecordedConfirm.Parse(golden.Split('\n'))),
        }).RunAsync().GetAwaiter().GetResult();
        return log.Lines.Select(l => l[16..]).ToList();
    }

    [Fact]
    public void 적어_둔_답에_없는_화면을_물으면_조용히_넘기지_않는다()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sxs-claim-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var dialog = Paint.Blank().WithRect(100, 700, 700, 400, 60, 60, 70);
            var (said, _) = ReplayClaim(dir, [ResultClaim, dialog, ResultDone], "F f00001.png 900x1600\nC -\n");

            Assert.Equal($"예상 못 한 오류로 멈춰요: 확인 창 정답지에 없는 화면이에요: {Path.GetFileName(dir)}/f00002.png", said[^1]);
            Assert.DoesNotContain(said, l => l.Contains("→ 확인", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("F a.png 900x1600\nC ok=1,2,3\ntap=1,2,3,4")]
    [InlineData("F a.png 900x1600\nC ok=1,2,3,4 tap=1,2,x,4")]
    [InlineData("C -")]
    [InlineData("X a.png")]
    public void 확인_창_정답지가_이상하면_읽지_않는다(string text)
    {
        Assert.Throws<FormatException>(() => RecordedConfirm.Parse(text.Split('\n')));
    }

    [Fact]
    public void 확인_창_정답지를_읽는다()
    {
        var answers = RecordedConfirm.Parse(["# sxs claim v1", "", "F d/a.png 900x1600", "C -", "F d/B.png 900x1600", "C ok=480,900,800,980 tap=538,916,742,964"]);
        Assert.Equal(2, answers.Count);
        Assert.Null(answers["d/a.png"]);
        Assert.Equal(new ClaimConfirm(new Box(480, 900, 800, 980), new Box(538, 916, 742, 964)), answers["d/b.png"]);
    }

    [Fact]
    public void 재생_잠금은_에뮬레이터_잠금과_따로다()
    {
        Assert.Equal(@"Global\sxs-macro-replay", EmulatorLock.ReplayName);
        Assert.NotEqual(EmulatorLock.ReplayName, EmulatorLock.Name(new EmulatorOptions()));
    }

    [Theory]
    [InlineData("LD플레이어", "LD플레이어를")]
    [InlineData("블루스택", "블루스택을")]
    [InlineData("해신궁 유적 · 어려움", "해신궁 유적 · 어려움을")]
    [InlineData("MuMu", "MuMu를")]
    [InlineData("", "를")]
    public void 받침에_맞는_조사를_붙인다(string word, string want)
    {
        Assert.Equal(want, Korean.Josa(word, "을", "를"));
    }
}
