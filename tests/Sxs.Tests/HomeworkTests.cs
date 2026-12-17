using System.Text.Json;
using Sxs.Core;
using Sxs.Core.Homework;
using Sxs.Core.Run;
using Sxs.Core.Screens;

namespace Sxs.Tests;

public sealed class HomeworkTableTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-hw-" + Guid.NewGuid().ToString("N"));

    public HomeworkTableTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    internal static HomeworkTable Real => HomeworkTable.Load(Paint.DataDir);

    [Fact]
    public void 들어_있는_숙제_표를_읽는다()
    {
        var t = Real;
        Assert.Equal(8, t.ResetHour);
        Assert.Equal(["free", "light", "mid", "heavy"], t.Tiers.Select(x => x.Id));
        Assert.Equal(["realm_iron", "realm_gold", "realm_monster", "realm_sand", "dungeon_extra", "arena_ticket", "guild_donate", "guild_tool"], t.Paid.Select(x => x.Id));
        Assert.Equal(10, t.Free.Count);
        Assert.Equal(["gold", "top"], t.Item("guild_tool")!.Options.Select(o => o.Id));
        Assert.True(t.Item("guild_donate")!.Guild);
        Assert.NotEmpty(t.Item("arena_ticket")!.Unsure);
        // 하루 최대: 재료 비경은 게임 창의 20 (값은 10번째까지) · 나머지는 값 사다리 길이
        Assert.Equal([20, 20, 20, 20, 2, 8, 5, 1], t.Paid.Select(x => x.Limit));
    }

    [Fact]
    public void 단계마다_기본_횟수가_값_사다리_안이고_기본_등급이_있다()
    {
        var t = Real;
        foreach (var item in t.Paid)
            foreach (var tier in t.Tiers)
            {
                Assert.True(item.Preset.ContainsKey(tier.Id), $"{item.Id} 에 {tier.Id} 기본 횟수가 없음");
                string? opt = item.OptionPreset.GetValueOrDefault(tier.Id);
                if (item.Options.Count > 0) Assert.Contains(item.Options, o => o.Id == opt);
                Assert.InRange(item.PresetFor(tier.Id), 0, item.PricesFor(opt).Count);
            }
    }

    private string Write(string toml)
    {
        File.WriteAllText(Path.Combine(_dir, HomeworkTable.FileName), toml);
        return _dir;
    }

    private const string Item = "[[paid]]\nid = \"x\"\ngroup = \"g\"\nname = \"엑스\"\nprices = [10, 20]";

    [Fact]
    public void 대신_사는_흐름을_읽는다()
    {
        var t = HomeworkTable.Load(Write(Tiers + "\n" + Item + "\n[paid.buy]\nkind = \"buy\"\nscreen = \"s\"\ndialog = \"d\"\nread = \"buy\"\nplus = [670, 874]\nbutton = [612, 1042]"));
        Assert.Equal(new HomeworkBuy(BuyKind.Buy, "s", "d", "buy", (670, 874), (612, 1042), null, null, null, false), t.Item("x")!.Buy);
        var real = HomeworkTableTests.Real.Item("guild_donate")!.Buy!;
        Assert.Equal((BuyKind.Donate, "donate_confirm", (615, 920)), (real.Kind, real.Confirm, real.ConfirmOk!.Value));
        var dungeon = HomeworkTableTests.Real.Item("dungeon_extra")!.Buy!;
        Assert.Equal((BuyKind.Slide, (153, 803), "dungeon_room", false, true), (dungeon.Kind, dungeon.Minus!.Value, dungeon.Room, dungeon.Verified, dungeon.Open));
        Assert.Null(HomeworkTableTests.Real.Item("guild_tool")?.Buy);
    }

    private const string Tiers = """
        [[tiers]]
        id = "a"
        name = "가"
        """;

    [Theory]
    [InlineData("[[paid]]\nid = \"x\"\ngroup = \"g\"\nname = \"엑스\"\nprices = [10, 20]\npreset = { a = 3 }", "0 ~ 2")]
    [InlineData("[[paid]]\nid = \"x\"\ngroup = \"g\"\nname = \"엑스\"\nprices = [10]\npreset = { b = 1 }", "없는 단계")]
    [InlineData("[[paid]]\nid = \"x\"\ngroup = \"g\"\nname = \"엑스\"\noption_preset = { a = \"zz\" }\n[[paid.options]]\nid = \"o\"\nname = \"오\"\nprices = [1]", "없는 등급")]
    [InlineData("[[paid]]\nid = \"x\"\ngroup = \"g\"\nname = \"엑스\"\nprices = [1]\n[[paid]]\nid = \"x\"\ngroup = \"g\"\nname = \"또\"\nprices = [1]", "두 번")]
    [InlineData("[[paid]]\nid = \"x\"\ngroup = \"g\"\nname = \"엑스\"\nprices = []", "prices")]
    [InlineData("[[paid]]\nid = \"x\"\ngroup = \"g\"\nname = \"엑스\"\nprices = [1, 2, 3]\nlimit = 2", "limit")]
    [InlineData("", "루나 숙제")]
    [InlineData(Item + "\n[paid.buy]\nkind = \"sell\"\nscreen = \"s\"\ndialog = \"d\"\nread = \"buy\"\nbutton = [1, 2]", "kind")]
    [InlineData(Item + "\n[paid.buy]\nkind = \"buy\"\nscreen = \"s\"\ndialog = \"d\"\nread = \"buy\"\nbutton = [1, 2]", "plus")]
    [InlineData(Item + "\n[paid.buy]\nkind = \"slide\"\nscreen = \"s\"\ndialog = \"d\"\nread = \"buy\"\nplus = [1, 2]\nbutton = [1, 2]", "minus")]
    [InlineData(Item + "\n[paid.buy]\nkind = \"donate\"\nscreen = \"s\"\ndialog = \"d\"\nread = \"donate\"\nbutton = [1, 2]", "confirm")]
    [InlineData(Item + "\n[paid.buy]\nkind = \"buy\"\nscreen = \"s\"\ndialog = \"d\"\nread = \"buy\"\nplus = [1, 2]\nbutton = [1]", "button")]
    [InlineData(Item + "\n[[free]]\nid = \"x\"\nname = \"안 드는 것\"", "두 번")]
    [InlineData(Item + "\n[[free]]\nname = \"id 없음\"", "id")]
    [InlineData("[[paid]]\nid = \"x\"\ngroup = \"g\"\nname = \"엑스\"\n[[paid.options]]\nid = \"o\"\nname = \"오\"\nprices = [1]\n[paid.buy]\nkind = \"buy\"\nscreen = \"s\"\ndialog = \"d\"\nread = \"buy\"\nplus = [1, 2]\nbutton = [1, 2]", "등급을 고르는")]
    public void 틀린_칸은_어디가_틀렸는지_알린다(string paid, string says)
    {
        var e = Assert.Throws<GameDataException>(() => HomeworkTable.Load(Write(Tiers + "\n" + paid)));
        Assert.Contains(says, e.Message);
    }

    [Fact]
    public void 파일이_없으면_까닭()
    {
        var e = Assert.Throws<GameDataException>(() => HomeworkTable.Load(_dir));
        Assert.Contains(HomeworkTable.FileName, e.Message);
    }
}

public sealed class HomeworkPlanTests
{
    private static readonly HomeworkTable T = HomeworkTableTests.Real;

    private static HomeworkSettings Tier(string id) => HomeworkPlan.ChooseTier(T, new HomeworkSettings(), id);

    [Theory]
    [InlineData("free", 825)]
    [InlineData("light", 1375)]
    [InlineData("mid", 1895)]
    [InlineData("heavy", 3665)]
    public void 단계마다_하루_합계(string tier, int total)
    {
        var s = Tier(tier);
        Assert.Equal(tier, s.Tier);
        Assert.Equal(total, HomeworkPlan.Total(T, s));
    }

    [Fact]
    public void 처음엔_무과금_기본값()
    {
        var s = HomeworkPlan.Normalize(T, new HomeworkSettings());
        Assert.Equal("free", s.Tier);
        Assert.Equal(2, s.Counts!["realm_iron"]);
        Assert.Equal(0, s.Counts!["guild_tool"]);
        Assert.Equal("gold", s.Options!["guild_tool"]);
        Assert.True(s.Guild);
    }

    [Fact]
    public void 손으로_고치면_직접이고_되돌리면_그_단계()
    {
        var s = HomeworkPlan.Step(T, Tier("mid"), "arena_ticket", +1);
        Assert.Equal(HomeworkTable.CustomTier, s.Tier);
        Assert.Equal(4, s.Counts!["arena_ticket"]);
        Assert.Equal(1895 + 30, HomeworkPlan.Total(T, s));

        Assert.Equal("mid", HomeworkPlan.Step(T, s, "arena_ticket", -1).Tier);
    }

    [Fact]
    public void 고친_횟수가_다른_단계와_같아지면_그_단계()
    {
        // 소과금(4/2/2/4) 에서 몬스터만 4 → 중과금(4/2/4/4) · 도구 등급만 다름 → 등급도 바꾸면 중과금
        var s = HomeworkPlan.Step(T, Tier("light"), "realm_monster", +2);
        s = HomeworkPlan.Step(T, s, "arena_ticket", +1);
        Assert.Equal(HomeworkTable.CustomTier, s.Tier);
        Assert.Equal("mid", HomeworkPlan.ChooseOption(T, s, "guild_tool", "top").Tier);
    }

    [Fact]
    public void 횟수는_0_에서_하루_최대까지()
    {
        var s = Tier("free");
        for (int i = 0; i < 5; i++) s = HomeworkPlan.Step(T, s, "dungeon_extra", +1);
        Assert.Equal(2, s.Counts!["dungeon_extra"]);
        for (int i = 0; i < 5; i++) s = HomeworkPlan.Step(T, s, "dungeon_extra", -1);
        Assert.Equal(0, s.Counts!["dungeon_extra"]);
    }

    [Fact]
    public void 등급을_바꾸면_값이_바뀐다()
    {
        var s = Tier("light");
        Assert.Equal(150, HomeworkPlan.Cost(T.Item("guild_tool")!, s.Options!["guild_tool"], 1));
        s = HomeworkPlan.ChooseOption(T, s, "guild_tool", "top");
        Assert.Equal(1375 - 150 + 450, HomeworkPlan.Total(T, s));
        Assert.Equal("gold", HomeworkPlan.ChooseOption(T, s, "guild_tool", "없는등급").Options!["guild_tool"]);
    }

    [Fact]
    public void 길드를_끄면_길드_숙제를_뺀다()
    {
        var s = HomeworkPlan.SetGuild(T, Tier("mid"), false);
        Assert.Equal(1895 - 70 - 450, HomeworkPlan.Total(T, s));
        Assert.Equal("mid", s.Tier);    // 횟수는 그대로라 단계도 그대로
    }

    [Fact]
    public void 저장된_값은_표에_맞춘다()
    {
        var s = HomeworkPlan.Normalize(T, new HomeworkSettings
        {
            Tier = "heavy",
            Counts = new Dictionary<string, int> { ["realm_iron"] = 99, ["arena_ticket"] = -3, ["없는숙제"] = 4 },
            Options = new Dictionary<string, string> { ["guild_tool"] = "없는등급" },
        });
        Assert.Equal(10, s.Counts!["realm_iron"]);       // 하루 최대
        Assert.Equal(0, s.Counts!["arena_ticket"]);
        Assert.Equal(6, s.Counts!["realm_gold"]);        // 저장 안 된 숙제 = 저장된 단계의 기본 횟수
        Assert.False(s.Counts!.ContainsKey("없는숙제"));
        Assert.Equal("gold", s.Options!["guild_tool"]);
        Assert.Equal(HomeworkTable.CustomTier, s.Tier);
    }

    [Fact]
    public void 직접을_누르면_횟수는_그대로()
    {
        var s = HomeworkPlan.ChooseTier(T, Tier("mid"), HomeworkTable.CustomTier);
        Assert.Equal(HomeworkTable.CustomTier, s.Tier);
        Assert.Equal(1895, HomeworkPlan.Total(T, s));
        Assert.Equal("mid", HomeworkPlan.Normalize(T, s).Tier);     // 다시 읽으면 횟수에서 다시 맞춤 (옛 판과 같음)
    }
}

public sealed class HomeworkAutoBuyTests
{
    private static readonly HomeworkTable T = HomeworkTables.Locked;

    [Fact]
    public void 처음엔_자동으로_사기가_다_꺼져_있다()
    {
        var s = HomeworkPlan.Normalize(T, new HomeworkSettings());
        Assert.Empty(s.AutoBuy!);
        Assert.Empty(HomeworkPlan.AutoRequests(T, s));
        Assert.Equal(0, HomeworkPlan.AutoCost(T, s));
    }

    [Fact]
    public void 실제로_확인한_숙제만_켤_수_있다()
    {
        Assert.Equal(["arena_ticket"], T.Paid.Where(HomeworkPlan.CanAutoBuy).Select(i => i.Id));
        var s = HomeworkPlan.SetAutoBuy(T, new HomeworkSettings(), "realm_iron", true);
        Assert.Empty(s.AutoBuy!);                                   // 확인 전 흐름은 안 켜짐
        s = HomeworkPlan.SetAutoBuy(T, s, "nothing", true);
        Assert.Empty(s.AutoBuy!);
        s = HomeworkPlan.SetAutoBuy(T, s, "arena_ticket", true);
        Assert.Equal(["arena_ticket"], s.AutoBuy!);
        s = HomeworkPlan.SetAutoBuy(T, s, "arena_ticket", true);   // 두 번 켜도 하나
        Assert.Equal(["arena_ticket"], s.AutoBuy!);
        Assert.Empty(HomeworkPlan.SetAutoBuy(T, s, "arena_ticket", false).AutoBuy!);
    }

    [Fact]
    public void 저장된_목록에서_확인_전_숙제와_모르는_id_는_버린다()
    {
        var s = HomeworkPlan.Normalize(T, new HomeworkSettings { AutoBuy = ["guild_donate", "old_thing", "arena_ticket", "realm_sand"] });
        Assert.Equal(["arena_ticket"], s.AutoBuy!);
    }

    [Fact]
    public void 오늘_숙제_하기는_켠_숙제를_그날_횟수까지_산다()
    {
        var s = HomeworkPlan.SetAutoBuy(T, HomeworkPlan.ChooseTier(T, new HomeworkSettings(), "heavy"), "arena_ticket", true);
        Assert.Equal([new BuyRequest("arena_ticket", 5)], HomeworkPlan.AutoRequests(T, s));
        Assert.Equal(10 + 15 + 20 + 30 + 40, HomeworkPlan.AutoCost(T, s));
        // 단계 · 횟수를 바꿔도 켠 것은 그대로
        s = HomeworkPlan.ChooseTier(T, s, "free");
        Assert.Equal(["arena_ticket"], s.AutoBuy!);
        Assert.Equal([new BuyRequest("arena_ticket", 2)], HomeworkPlan.AutoRequests(T, s));
        Assert.Equal(25, HomeworkPlan.AutoCost(T, s));
        s = HomeworkPlan.Step(T, HomeworkPlan.Step(T, s, "arena_ticket", -1), "arena_ticket", -1);
        Assert.Equal(["arena_ticket"], s.AutoBuy!);
        Assert.Empty(HomeworkPlan.AutoRequests(T, s));             // 0번이면 안 삼
        s = HomeworkPlan.SetGuild(T, HomeworkPlan.Step(T, s, "arena_ticket", 1), false);
        Assert.Equal([new BuyRequest("arena_ticket", 1)], HomeworkPlan.AutoRequests(T, s));     // 길드가 없어도 아레나는 삼
    }

    [Fact]
    public void 자동으로_사기를_설정_파일에_적고_다시_읽는다()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sxs-hwa-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"));
            store.Save(new AppSettings { Homework = HomeworkPlan.SetAutoBuy(T, new HomeworkSettings(), "arena_ticket", true) });
            Assert.Contains("\"autoBuy\"", File.ReadAllText(store.FilePath));
            var back = HomeworkPlan.Normalize(T, store.Load().Homework);
            Assert.Equal(["arena_ticket"], back.AutoBuy!);
            // 옛 판이 적은 파일 (autoBuy 칸 없음) = 다 꺼짐
            File.WriteAllText(store.FilePath, """{"homework":{"tier":"mid"}}""");
            Assert.Empty(HomeworkPlan.Normalize(T, store.Load().Homework).AutoBuy!);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}

public sealed class HomeworkAutoViewTests
{
    private static readonly HomeworkTable T = HomeworkTables.Locked;
    private static readonly HomeworkSettings On = HomeworkPlan.SetAutoBuy(T, HomeworkPlan.ChooseTier(T, new HomeworkSettings(), "heavy"), "arena_ticket", true);
    private static readonly DateTime At = new(2026, 12, 12, 8, 30, 0);

    private static MacroSnapshot Snap(bool running = false, MacroKind kind = MacroKind.Homework, bool stop = false, params string[] lines) =>
        new(running, running && stop, null, null, "", lines, lines.Length, 1) { Kind = kind };

    private static AutoCardView Card(HomeworkSettings s, MacroSnapshot? snap = null, bool canRun = true, IReadOnlyList<BuyRequest>? confirming = null, AutoLast? last = null, bool fresh = true) =>
        HomeworkAutoViews.Build(T, s, snap ?? Snap(), canRun, confirming, last, fresh);

    [Fact]
    public void 이름은_짧은_묶음_이름을_앞에_붙인다()
    {
        Assert.Equal("결투장 입장권 구매", HomeworkAutoViews.Label(T.Item("arena_ticket")!));
        Assert.Equal("길드 기부", HomeworkAutoViews.Label(T.Item("guild_donate")!));
        Assert.Equal("철석 광굴", HomeworkAutoViews.Label(T.Item("realm_iron")!));
    }

    [Fact]
    public void 고른_숙제가_없으면_단추가_꺼져_있다()
    {
        var c = Card(new HomeworkSettings());
        Assert.Equal(("none", "할 숙제를 골라 주세요", false), (c.State, c.Title, c.PrimaryEnabled));
        Assert.Equal("아래에서 대신 할 숙제를 체크해요", c.Sub);
        var zero = Card(HomeworkPlan.Step(T, HomeworkPlan.SetAutoBuy(T, HomeworkPlan.ChooseTier(T, new HomeworkSettings(), "free"), "arena_ticket", true), "arena_ticket", -2));
        Assert.Equal(("none", "오늘 할 고른 숙제가 없어요", false), (zero.State, zero.Title, zero.PrimaryEnabled));
    }

    [Fact]
    public void 고르면_몇_개_최대_얼마인지_보인다()
    {
        var c = Card(On);
        Assert.Equal(("ready", "고른 숙제 1개 · 최대 115 루나", "시작하기", true), (c.State, c.Title, c.Primary, c.PrimaryEnabled));
        Assert.Equal("정한 횟수까지 · 이미 산 만큼은 빼고 사요", c.Sub);
        Assert.Empty(c.Results);
    }

    [Fact]
    public void 누르면_한_번_더_묻는다()
    {
        var c = Card(On, confirming: [new BuyRequest("arena_ticket", 5)]);
        Assert.Equal(("confirm", "정말 살까요?", "사기 시작", true, true), (c.State, c.Title, c.Primary, c.PrimaryEnabled, c.ShowCancel));
        // 루나가 맨 앞 (길어서 잘려도 얼마인지는 보이게)
        Assert.Equal("최대 115 루나 · 결투장 입장권 구매 5번째까지 · 사는 동안 게임 화면을 건드리지 말아 주세요", c.Sub);
    }

    [Fact]
    public void 던전이_도는_중엔_못_누른다()
    {
        var c = Card(On, Snap(running: true, kind: MacroKind.Dungeon), confirming: [new BuyRequest("arena_ticket", 5)]);
        Assert.Equal(("blocked", false, false), (c.State, c.PrimaryEnabled, c.ShowCancel));
        Assert.Equal("던전 매크로가 멈춘 뒤에 할 수 있어요", c.Sub);
    }

    [Fact]
    public void 사는_중엔_마지막_줄과_멈추기()
    {
        var c = Card(On, Snap(running: true, lines: ListRunLog.Format(At, "결투장 입장권 구매 · 창을 열었어요")));
        Assert.Equal(("running", ViewTone.Run, "결투장 입장권 구매 · 창을 열었어요", "멈추기", true, true), (c.State, c.Tone, c.Sub, c.Primary, c.PrimaryEnabled, c.PrimaryStop));
        var stopping = Card(On, Snap(running: true, stop: true));
        Assert.Equal(("stopping", "멈추기", false), (stopping.State, stopping.Primary, stopping.PrimaryEnabled));
    }

    [Fact]
    public void 다_사면_쓴_루나와_숙제마다_한_것()
    {
        var outcome = new BuyOutcome([new ItemOutcome("arena_ticket", ItemState.Done, 2, 35, "")], 35, "");
        var last = new AutoLast(new HomeworkRun(HomeworkResult.Ran, outcome, []), "", "", At);
        var c = Card(On, last: last);
        Assert.Equal(("done", "다 샀어요 · 35 루나 썼어요", true), (c.State, c.Title, c.PrimaryEnabled));
        Assert.Equal("지난번 · 08:30", c.ResultHead);
        Assert.Equal([new AutoResultLine("결투장 입장권 구매", "2번 샀어요 · 35 루나", false)], c.Results);
        // 숙제를 고치면 제목은 다시 「고른 숙제」 · 아래 줄은 그대로
        var after = Card(On, last: last, fresh: false);
        Assert.Equal("ready", after.State);
        Assert.Single(after.Results);
    }

    [Fact]
    public void 멈췄거나_못_했으면_까닭을_보인다()
    {
        var stopped = new BuyOutcome([new ItemOutcome("arena_ticket", ItemState.Stopped, 0, 0, "")], 0, "창 대신 모르는 화면이 나와서 멈춰요");
        var c = Card(On, last: new AutoLast(new HomeworkRun(HomeworkResult.Ran, stopped, []), "", "", At));
        Assert.Equal(("warn", ViewTone.Warn, "멈췄어요", "창 대신 모르는 화면이 나와서 멈춰요"), (c.State, c.Tone, c.Title, c.Sub));
        Assert.Equal([new AutoResultLine("결투장 입장권 구매", "멈췄어요", true)], c.Results);

        var busy = Card(On, last: new AutoLast(new HomeworkRun(HomeworkResult.Busy, null, []), "", ListRunLog.Format(At, "다른 매크로가 이미 돌고 있어서 시작하지 않아요"), At));
        Assert.Equal(("warn", "다른 매크로가 에뮬레이터를 쓰고 있어요", "다른 매크로가 이미 돌고 있어서 시작하지 않아요"), (busy.State, busy.Title, busy.Sub));
        Assert.Empty(busy.Results);

        var crash = Card(On, last: new AutoLast(null, "숙제 표를 읽지 못했어요", "", At));
        Assert.Equal(("warn", "숙제 사기가 멈췄어요", "숙제 표를 읽지 못했어요"), (crash.State, crash.Title, crash.Sub));
    }

    [Fact]
    public void 하나라도_못_했으면_다_샀다고_하지_않는다()
    {
        var mixed = new BuyOutcome([
            new ItemOutcome("realm_iron", ItemState.Skipped, 0, 0, "값이 표와 달라서 그만뒀어요"),
            new ItemOutcome("arena_ticket", ItemState.Done, 2, 35, ""),
        ], 35, "");
        var c = Card(On, last: new AutoLast(new HomeworkRun(HomeworkResult.Ran, mixed, []), "", "", At));
        Assert.Equal(("warn", ViewTone.Warn, "확인이 필요해요", "일부만 샀어요 · 35 루나 썼어요", "못 한 숙제와 까닭은 아래에 있어요"), (c.State, c.Tone, c.Pill, c.Title, c.Sub));
        Assert.Equal([
            new AutoResultLine("철석 광굴", "값이 표와 달라서 그만뒀어요", true),
            new AutoResultLine("결투장 입장권 구매", "2번 샀어요 · 35 루나", false),
        ], c.Results);

        var none = new BuyOutcome([new ItemOutcome("arena_ticket", ItemState.Skipped, 0, 0, "")], 0, "");
        var n = Card(On, last: new AutoLast(new HomeworkRun(HomeworkResult.Ran, none, []), "", "", At));
        Assert.Equal(("warn", "산 것이 없어요", "건너뛰었어요"), (n.State, n.Title, Assert.Single(n.Results).Text));
    }

    [Fact]
    public void 오늘_몫을_이미_했으면_그렇게_말한다()
    {
        var outcome = new BuyOutcome([new ItemOutcome("arena_ticket", ItemState.Already, 0, 0, "")], 0, "");
        var c = Card(On, last: new AutoLast(new HomeworkRun(HomeworkResult.Ran, outcome, []), "", "", At));
        Assert.Equal(("done", "오늘 몫은 이미 다 했어요"), (c.State, c.Title));
        Assert.Equal("이미 다 했어요", Assert.Single(c.Results).Text);
    }

    [Fact]
    public void 돌리는_길이_없으면_못_쓴다()
    {
        var c = Card(On, canRun: false);
        Assert.Equal(("off", false), (c.State, c.PrimaryEnabled));
    }

    [Fact]
    public void 숙제_줄에_자동으로_사기_칸()
    {
        var rows = HomeworkViews.Build(T, On).Groups.SelectMany(g => g.Rows).ToList();
        Assert.Equal(["arena_ticket"], rows.Where(r => r.CanAuto).Select(r => r.Id));
        Assert.Equal(["arena_ticket"], rows.Where(r => r.Auto).Select(r => r.Id));
        Assert.DoesNotContain(HomeworkViews.Build(T, new HomeworkSettings()).Groups.SelectMany(g => g.Rows), r => r.Auto);
    }
}

public sealed class HomeworkViewTests
{
    private static readonly HomeworkTable T = HomeworkTableTests.Real;

    [Fact]
    public void 무과금_화면()
    {
        var v = HomeworkViews.Build(T, new HomeworkSettings());
        Assert.Equal("free", v.TierId);
        Assert.Equal("무과금 — 루나는 게임에서 버는 만큼만", v.TierSub);
        Assert.Equal("825", v.Total);
        Assert.Equal("한 달(30일)이면 약 24,750 루나", v.Month);
        Assert.Equal("무과금 · 하루 825 루나", v.HeaderSub);
        Assert.Equal(["재료 비경 추가 구매", "일일 던전", "결투장", "길드"], v.Groups.Select(g => g.Name));
        Assert.Equal("2/2/2/2 · 480 루나", v.Groups[0].Side);
        Assert.Equal("250 루나", v.Groups[1].Side);
        Assert.Equal("guild_donate", v.Groups[3].GuildSwitchBefore);
        Assert.Equal("", v.Groups[0].GuildSwitchBefore);
        Assert.Equal(["재료 비경", "일일 던전", "결투장", "길드"], v.Breakdown.Select(b => b.Name));

        var donate = v.Groups[3].Rows[0];
        Assert.Equal("70 루나", donate.Cost);
        Assert.Equal("다음 번은 100 루나예요", donate.PlusTip);
        var tool = v.Groups[3].Rows[1];
        Assert.Equal("안 해요", tool.Cost);
        Assert.False(tool.CanMinus);
        Assert.True(tool.CanPlus);
    }

    [Fact]
    public void 첫_번이_무료면_무료라고_한다()
    {
        var s = HomeworkPlan.Normalize(T, new HomeworkSettings { Counts = new Dictionary<string, int> { ["guild_donate"] = 0 } });
        var row = HomeworkViews.Build(T, s).Groups[3].Rows[0];
        Assert.Equal("안 해요", row.Cost);
        Assert.Equal("다음 번은 무료예요", row.PlusTip);
        s = HomeworkPlan.Step(T, s, "guild_donate", +1);
        Assert.Equal("무료", HomeworkViews.Build(T, s).Groups[3].Rows[0].Cost);
    }

    [Fact]
    public void 끝까지_올리면_하루_최대를_알린다()
    {
        var s = HomeworkPlan.Normalize(T, new HomeworkSettings { Counts = new Dictionary<string, int> { ["dungeon_extra"] = 2 } });
        var row = HomeworkViews.Build(T, s).Groups[1].Rows[0];
        Assert.False(row.CanPlus);
        Assert.Equal("하루에 2번까지예요", row.PlusTip);
    }

    [Fact]
    public void 값을_다_모르는_숙제는_아는_데까지라고_한다()
    {
        var s = HomeworkPlan.Normalize(T, new HomeworkSettings { Counts = new Dictionary<string, int> { ["realm_iron"] = 10 } });
        var row = HomeworkViews.Build(T, s).Groups[0].Rows[0];
        Assert.False(row.CanPlus);
        Assert.Equal("값을 아는 건 10번까지예요 · 게임에서는 하루 20번까지", row.PlusTip);
    }

    [Fact]
    public void 길드가_없으면_길드_줄은_비우고_흐리게()
    {
        var v = HomeworkViews.Build(T, HomeworkPlan.SetGuild(T, new HomeworkSettings(), false));
        var guild = v.Groups[3];
        Assert.Equal(HomeworkViews.NoGuild, guild.Side);
        Assert.All(guild.Rows, r => { Assert.False(r.On); Assert.Equal("", r.Cost); Assert.False(r.CanPlus); Assert.False(r.CanMinus); });
        Assert.Equal(HomeworkViews.NoGuild, v.Breakdown[3].Text);
        Assert.Equal("755", v.Total);
        Assert.False(v.Free.Single(f => f.Name.StartsWith("길드", StringComparison.Ordinal)).On);
        Assert.True(v.Free[0].On);
    }

    [Fact]
    public void 직접_고르면_직접이라고_한다()
    {
        var s = HomeworkPlan.Step(T, new HomeworkSettings(), "arena_ticket", +1);
        var v = HomeworkViews.Build(T, s);
        Assert.Equal(HomeworkTable.CustomTier, v.TierId);
        Assert.Equal(HomeworkViews.CustomSub, v.TierSub);
        Assert.Equal("직접 고름 · 하루 845 루나", v.HeaderSub);
    }
}

public sealed class HomeworkSettingsTests
{
    [Fact]
    public void 설정_파일에_숙제를_적고_다시_읽는다()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sxs-hws-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"));
            var s = HomeworkPlan.ChooseOption(HomeworkTableTests.Real, HomeworkPlan.ChooseTier(HomeworkTableTests.Real, new HomeworkSettings(), "light"), "guild_tool", "top");
            store.Save(new AppSettings { Homework = s with { Guild = false } });
            var back = store.Load().Homework;
            Assert.Equal(s.Tier, back.Tier);
            Assert.False(back.Guild);
            Assert.Equal(s.Counts, back.Counts);
            Assert.Equal("top", back.Options!["guild_tool"]);
            Assert.Contains("\"realm_iron\": 4", File.ReadAllText(store.FilePath));    // 숙제 id 는 그대로 (camelCase 로 안 바꿈)
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void 숙제_칸이_null_이어도_기본값()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sxs-hws-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "settings.json"), """{"homework":null}""");
            var s = new SettingsStore(Path.Combine(dir, "settings.json")).Load();
            Assert.NotNull(s.Homework);
            Assert.Equal("free", HomeworkPlan.Normalize(HomeworkTableTests.Real, s.Homework).Tier);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void 옛_판_숙제_칸을_가져온다()
    {
        var r = LegacySettings.Read(
            """{"guild":false,"tier":"mid","homework":{"realm_iron":4,"realm_gold":"2","arena_ticket":3,"old_thing":9},"homeworkOpt":{"guild_tool":"top"}}""",
            new DungeonSettings(), (_, _) => true);
        var h = HomeworkPlan.Normalize(HomeworkTableTests.Real, r.Homework);
        Assert.False(h.Guild);
        Assert.Equal(4, h.Counts!["realm_iron"]);
        Assert.Equal(2, h.Counts!["realm_gold"]);
        Assert.Equal(4, h.Counts!["realm_monster"]);     // 옛 파일에 없는 숙제 = 옛 단계(중과금)의 기본 횟수
        Assert.Equal("top", h.Options!["guild_tool"]);
        Assert.False(h.Counts!.ContainsKey("old_thing"));
        Assert.Equal("mid", h.Tier);
        Assert.Empty(r.Notes);
    }

    [Fact]
    public void 옛_파일에_숙제_칸이_없으면_숙제는_그대로()
    {
        Assert.Null(LegacySettings.Read("""{"dungeon":"haesingung"}""", new DungeonSettings(), (_, _) => true).Homework);
    }

    [Fact]
    public void 숙제_설정은_json_으로_오간다()
    {
        var json = JsonSerializer.Serialize(new HomeworkSettings { Tier = "mid", Counts = new Dictionary<string, int> { ["a"] = 1 } });
        var back = JsonSerializer.Deserialize<HomeworkSettings>(json)!;
        Assert.Equal(1, back.Counts!["a"]);
        Assert.Null(back.Options);
    }
}
