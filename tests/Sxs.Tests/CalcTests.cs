using Sxs.Core;
using Sxs.Core.Calc;
using Sxs.Core.Screens;

namespace Sxs.Tests;

/// <summary>계산기: 자료 · 글 읽기 · 경험치 · 서버 일정 · 최초의 별. 날짜 · 레벨은 다 지어낸 것.</summary>
public sealed class CalcTests
{
    private static readonly CalcTable T = CalcTable.Load(GameFiles.DefaultDir);
    private static readonly DateTime Now = new(2026, 12, 12, 16, 20, 0);
    private static readonly DateOnly Today = new(2026, 12, 12), Open = new(2026, 11, 20);
    private static readonly CalcSettings Filled = new() { Level = "95", Exp = "120,000", PerHour = "5.2만", Goal = "110", Open = "2026-11-20" };

    // ---------- 자료

    [Fact]
    public void 자료가_이어진다()
    {
        Assert.Equal([1, 2], T.ExpSeasons);
        Assert.Equal((138, 211), (T.MaxLevel(1), T.MaxLevel(2)));
        Assert.Equal([12, 47, 114, 226, 335], T.Seasons.Select(s => s.From));
        Assert.Equal([15, 14, 12, 10, 10], T.Seasons.Select(s => s.Rewards.Count));
        // 시즌이 시작하는 날마다 그 나라와 첫 던전이 같이 열린다
        Assert.All(T.Seasons, s => Assert.Equal([OpenKind.Season, OpenKind.Dungeon], T.Opens.Where(o => o.Day == s.From).Select(o => o.Kind)));
        Assert.All(T.Opens.Where(o => o.Kind == OpenKind.Season), o => Assert.EndsWith(T.Seasons.First(s => s.From == o.Day).Land, o.Name, StringComparison.Ordinal));
    }

    [Fact]
    public void 경험치_표는_레벨이_오를수록_안_줄어든다()
    {
        foreach (int season in T.ExpSeasons)
            for (int level = 2; level <= T.MaxLevel(season); level++)
            {
                Assert.Equal(T.Total(season, level) - T.Total(season, level - 1), T.Need(season, level));
                if (level > 20) Assert.True(T.Need(season, level) >= T.Need(season, level - 1), $"시즌 {season} {level}레벨");
            }
    }

    [Fact]
    public void 자료가_틀리면_어디인지_말한다()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sxs-calc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string good = File.ReadAllText(Path.Combine(GameFiles.DefaultDir, CalcTable.FileName)), path = Path.Combine(dir, CalcTable.FileName);
            Assert.Throws<GameDataException>(() => CalcTable.Load(dir));
            foreach (var (from, to) in new[] { ("per_star = 100", "per_star = 0"), ("from = 47", "from = 48"), ("kind = \"land\"", "kind = \"집\""), ("{ stars = 72,", "{ stars = 40,"), ("[treasure]", "[treasures]") })
            {
                int at = good.IndexOf(from, StringComparison.Ordinal);
                Assert.True(at > 0, from);
                File.WriteAllText(path, string.Concat(good.AsSpan(0, at), to, good.AsSpan(at + from.Length)));
                Assert.Throws<GameDataException>(() => CalcTable.Load(dir));
            }
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // ---------- 글 읽기

    [Theory]
    [InlineData("12,000", 12000)]
    [InlineData(" 182만 ", 1820000)]
    [InlineData("1억 2000만", 120000000)]
    [InlineData("5.2만", 52000)]
    [InlineData("1.82M", 1820000)]
    [InlineData("930k", 930000)]
    [InlineData("3천", 3000)]
    [InlineData("0", 0)]
    public void 숫자를_읽는다(string text, double want) => Assert.Equal(want, CalcText.Number(text)!.Value, 6);

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("12 레벨")]
    [InlineData("1..2")]
    [InlineData("999999999999999999999")]
    [InlineData(null)]
    public void 못_읽는_숫자(string? text) => Assert.Null(CalcText.Number(text));

    [Theory]
    [InlineData("2026-11-21", "2026-11-21")]
    [InlineData("2026.11.21.", "2026-11-21")]
    [InlineData("2026년 11월 21일", "2026-11-21")]
    [InlineData("20261121", "2026-11-21")]
    [InlineData("11-21", "2026-11-21")]
    [InlineData("11/21", "2026-11-21")]
    [InlineData("11월 21일", "2026-11-21")]
    [InlineData("1121", "2026-11-21")]
    [InlineData("12-12", "2026-12-12")]
    [InlineData("12-25", "2025-12-25")]       // 아직 안 온 날이면 지난해
    [InlineData("13-01", null)]
    [InlineData("2-30", null)]
    [InlineData("2026-02-29", null)]
    [InlineData("어제", null)]
    [InlineData("", null)]
    public void 날짜를_읽는다(string text, string? want) =>
        Assert.Equal(want, CalcText.Date(text, Today)?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void 이월_이십구일은_그_날이_있는_해로() => Assert.Null(CalcText.Date("2-29", new DateOnly(2027, 3, 5)));

    [Theory]
    [InlineData(0, "지금")]
    [InlineData(0.001, "1분")]
    [InlineData(1.5, "1시간 30분")]
    [InlineData(24, "1일")]
    [InlineData(26.4, "1일 2시간")]
    [InlineData(24000, "1,000일")]
    public void 걸리는_시간(double hours, string want) => Assert.Equal(want, CalcText.Duration(hours));

    [Theory]
    [InlineData("110 112, 115/113·118", new double[] { 110, 112, 115, 113, 118 })]
    [InlineData("+12.5", new[] { 12.5 })]
    [InlineData("", new double[0])]
    [InlineData("110 열둘", null)]
    [InlineData("-3", null)]
    public void 칸마다의_레벨(string text, double[]? want) => Assert.Equal(want, CalcText.Levels(text));

    // ---------- 경험치 (셈은 레딘위키 계산기와 무작위 3만 6천 벌을 맞춰 봤다 — 여기는 손으로 셀 수 있는 것)

    [Fact]
    public void 무료_가속은_아침_여덟시에_한꺼번에()
    {
        var seven = new DateTime(2026, 12, 12, 7, 0, 0);
        Assert.Equal(1, ExpPlan.Hours(100, 100, seven, boost: true), 9);            // 8시 전에 다 모임
        Assert.Equal(1, ExpPlan.Hours(250, 100, seven, boost: true), 9);            // 8시에 받는 2시간치로 끝
        Assert.Equal(1.5, ExpPlan.Hours(350, 100, seven, boost: true), 9);          // 받고 30분 더
        Assert.Equal(3.5, ExpPlan.Hours(350, 100, seven, boost: false), 9);
        Assert.Equal(25, ExpPlan.Hours(100 + 2600, 100, seven, boost: true), 9);    // 다음 날 8시
        // 딱 8시면 그날 것은 이미 받았다
        Assert.Equal(24, ExpPlan.Hours(2500, 100, new DateTime(2026, 12, 12, 8, 0, 0), boost: true), 9);
        Assert.Equal(0, ExpPlan.Hours(0, 100, seven, boost: true));
    }

    [Fact]
    public void 걸리는_시간과_모이는_경험치는_서로_맞는다()
    {
        var random = new Random(7);
        for (int i = 0; i < 2000; i++)
        {
            var now = Now.AddMinutes(random.Next(60 * 24 * 30));
            double rate = random.Next(1, 100000), left = random.Next(1, 50_000_000);
            bool boost = random.Next(2) == 1;
            double hours = ExpPlan.Hours(left, rate, now, boost);
            if (hours > 24 * 3000) continue;
            var at = now.AddTicks((long)(hours * TimeSpan.TicksPerHour) + 10);
            Assert.True(ExpPlan.Gain(rate, now, at, boost) >= left - 1, $"{now:s} {rate} {left} {boost}: {hours}");
            Assert.True(ExpPlan.Gain(rate, now, at.AddSeconds(-2), boost) < left, $"{now:s} {rate} {left} {boost}: {hours}");
        }
    }

    [Fact]
    public void 경험치_화면()
    {
        var v = CalcViews.Exp(T, Filled, Now);
        Assert.False(v.Bad);
        Assert.Equal("110레벨까지 10일 6시간", v.Title);
        Assert.StartsWith("12/22(화) 22:20쯤 · 남은 경험치 13,832,304", v.Sub, StringComparison.Ordinal);
        Assert.Equal((96, 120), (v.Rows[0].Level, v.Rows[^1].Level));
        Assert.Equal(110, Assert.Single(v.Rows, r => r.Goal).Level);
        Assert.Equal(["수신전", "황천각", "시즌 2 시작 · 비늘의 나라"], v.Marks.Select(m => m.Name));       // 이 시즌 것만 · 봉마곡은 시즌 2 시작과 한 줄
        Assert.Contains(v.Rows, r => r.Marks == "12/22 황천각");
    }

    [Theory]
    [InlineData("", "", "", "", false, "시즌 1 레벨별 경험치")]
    [InlineData("95", "", "", "", false, "100레벨까지 경험치 3,599,054")]
    [InlineData("95", "678226", "1", "", true, "시즌 1 레벨별 경험치")]
    [InlineData("95", "678225", "", "", false, "100레벨까지 경험치 2,920,829")]
    [InlineData("구십", "", "", "", true, "시즌 1 레벨별 경험치")]
    [InlineData("95", "많이", "", "", true, "시즌 1 레벨별 경험치")]
    [InlineData("95", "", "많이", "", true, "시즌 1 레벨별 경험치")]
    [InlineData("95", "", "", "높게", true, "시즌 1 레벨별 경험치")]
    [InlineData("200", "", "", "", true, "시즌 1 레벨별 경험치")]
    [InlineData("138", "", "100", "", false, "이 시즌 표의 끝이에요")]
    [InlineData("95", "", "100", "90", false, "목표 레벨에 벌써 왔어요")]
    [InlineData("95", "", "1", "", false, "100레벨까지 5년 넘게 걸려요")]
    public void 적는_대로(string level, string exp, string rate, string goal, bool bad, string title)
    {
        var v = CalcViews.Exp(T, new CalcSettings { Level = level, Exp = exp, PerHour = rate, Goal = goal }, Now);
        Assert.Equal((bad, title), (v.Bad, v.Title));
        Assert.Equal(bad, v.Hint.Length > 0 && v.Sub == v.Hint);
    }

    // ---------- 서버 일정

    [Fact]
    public void 며칠째인가()
    {
        var d = new ServerDays(T, Open);
        Assert.Equal((1, 23, 0), (d.DayOf(Open), d.DayOf(Today), d.DayOf(Open.AddDays(-1))));
        Assert.Equal(new DateOnly(2026, 12, 22), d.DateOf(33));
        Assert.Null(d.SeasonAt(11));
        Assert.Equal((1, 1, 2, 5), (d.SeasonAt(12)!.Id, d.SeasonAt(46)!.Id, d.SeasonAt(47)!.Id, d.SeasonAt(443)!.Id));
        Assert.Null(d.SeasonAt(444));
        Assert.Null(d.NextSeason(335));
    }

    [Fact]
    public void 던전이_열리기_전날에는_횟수를_남겨_두라고()
    {
        var d = new ServerDays(T, Open);
        Assert.Equal(["내일 황천각 열림"], d.Events(32).Where(e => e.Warn).Select(e => e.Name));
        Assert.DoesNotContain(d.Events(33), e => e.Warn);
        Assert.Empty(d.Events(0));
        Assert.DoesNotContain(d.Events(1), e => e.Warn);
    }

    [Fact]
    public void 보물_대작전은_이레마다()
    {
        var d = new ServerDays(T, Open);
        Assert.Equal((0, 1, 1, 2), (d.TreasureRound(7), d.TreasureRound(8), d.TreasureRound(14), d.TreasureRound(15)));
        Assert.Equal((1, 0, 2), (d.TreasureStart(8), d.TreasureStart(9), d.TreasureStart(15)));
        Assert.Equal("", d.Treasure(1).Game);
        Assert.Equal(d.Treasure(2).Game, d.Treasure(5).Game);
        Assert.Equal("", d.Treasure(99).Reward);
    }

    [Fact]
    public void 서버_화면()
    {
        var v = CalcViews.Server(T, Filled, Now);
        Assert.True(v.Ready);
        Assert.Equal("오늘은 23일째 · 시즌 1의 12일째", v.Title);
        Assert.Equal("시즌 2까지 24일 · 1/5(화) 아침 8시", v.Sub);
        Assert.Equal(("수신전", "D-1", "12/13(일)"), (v.Next[0].Name, v.Next[0].Away, v.Next[0].When));
        Assert.Equal("오늘", CalcViews.Server(T, Filled, Now.AddDays(1)).Next[0].Away);
        Assert.False(CalcViews.Server(T, new CalcSettings(), Now) is { Bad: true });
        Assert.True(CalcViews.Server(T, new CalcSettings { Open = "어제" }, Now).Bad);
        Assert.True(CalcViews.Server(T, new CalcSettings { Open = "2026-12-13" }, Now).Bad);
        var old = CalcViews.Server(T, new CalcSettings { Open = "2020-01-01" }, Now);
        Assert.True(old.Ready);
        Assert.Empty(old.Next);
    }

    [Fact]
    public void 달력은_일요일부터_여섯_줄()
    {
        var cells = CalcViews.Month(new ServerDays(T, Open), new DateOnly(2026, 11, 5), Today);
        Assert.Equal(42, cells.Count);
        Assert.Equal((DayOfWeek.Sunday, new DateOnly(2026, 11, 1)), (cells[0].Date.DayOfWeek, cells[0].Date));
        Assert.Equal((0, 1), (cells[18].ServerDay, cells[19].ServerDay));
        Assert.Equal("", cells[0].Tip);
        Assert.Single(cells, c => c.Today);         // 12월 12일까지 보인다
        var december = CalcViews.Month(new ServerDays(T, Open), Today, Today);
        Assert.Equal(["해신궁"], december.Single(c => c.ServerDay == 12 && c.InMonth).Marks.Where(m => m.Kind == OpenKind.Dungeon).Select(m => m.Text));
        Assert.Equal(["보물 3"], december.Single(c => c.ServerDay == 22).Marks.Select(m => m.Text));
    }

    [Fact]
    public void 고른_날과_전체_일정()
    {
        var d = new ServerDays(T, Open);
        var day = CalcViews.Detail(T, d, Today);
        Assert.Equal(("12월 12일 토요일", "23일째 · 시즌 1의 12일째"), (day.Title, day.Sub));
        Assert.Equal(["내일 수신전 열림", "보물 대작전 3회 · 2일째"], day.Lines.Select(l => l.Name));
        Assert.Contains(CalcViews.Detail(T, d, Today.AddDays(2)).Lines, l => l.Name == "길드전");
        Assert.Empty(CalcViews.Detail(T, d, Open.AddDays(-3)).Lines);
        foreach (var days in new[] { d, null })
        {
            var groups = CalcViews.Timeline(T, days, Today);
            Assert.Equal(6, groups.Count);
            Assert.Equal(T.Opens.Count(o => o.Day <= T.Seasons[^1].Until), groups.Sum(g => g.Lines.Count));
        }
    }

    // ---------- 최초의 별

    private static StarPlan Star(int season, int before, params string[] levels) =>
        new(T.Season(season), StarPlan.Parts.Zip(levels).ToDictionary(p => p.First, p => CalcText.Levels(p.Second)!), before);

    [Fact]
    public void 별은_고정_별에_점수를_나눈_만큼()
    {
        var none = Star(1, 0);
        Assert.Equal((0, 10, 100), (none.Score, none.Stars, none.ToNextStar));
        // 캐릭터 12 × 100 + 장비 50 × 38 + 스킬 8 × 6.5 × 13 + 판타몬 20 × 14 + 유물 20 × 2.5 × 57
        var p = Star(1, 500, "112", "110 112 108 111 109", "106.5", "105", "12.5");
        Assert.Equal(1200 + 1900 + 676 + 280 + 2850, p.Score);
        Assert.Equal((79, 0), (p.Stars, p.Before));         // 시즌 1 에는 지난 시즌이 없다
        Assert.Equal((88, 9, 894), (p.Next!.Stars, p.StarsLeft, p.ScoreLeft));
        Assert.Equal((9, 24), (p.LevelsFor(StarPart.Character), p.LevelsFor(StarPart.Gear)));
    }

    [Fact]
    public void 적은_만큼_올리면_정말_다음_보상을_받는다()
    {
        for (int character = 100; character < 160; character++)
        {
            var p = Star(1, 0, character.ToString(System.Globalization.CultureInfo.InvariantCulture), "104", "103", "102", "11");
            int need = p.LevelsFor(StarPart.Character);
            string At(int more) => (character + more).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(Star(1, 0, At(need), "104", "103", "102", "11").Stars >= p.Next!.Stars);
            Assert.True(Star(1, 0, At(need - 1), "104", "103", "102", "11").Stars < p.Next.Stars);
        }
    }

    [Fact]
    public void 기준보다_낮은_칸은_빼지_않는다() => Assert.Equal(20 * 38, Star(1, 0, "90", "120 80 90 100 70").Score);

    [Fact]
    public void 지난_시즌_별을_더한다()
    {
        Assert.Equal(Star(2, 0).Stars + 300, Star(2, 300).Stars);
        Assert.Null(Star(2, 1_000_000).Next);
    }

    [Fact]
    public void 별_화면()
    {
        var s = new CalcSettings { Character = "112", Gear = "110 112", Skill = "1 2 3 4 5 6 7 8 9", Fantomon = "아무거나", Relic = "" };
        var v = CalcViews.Star(T, s);
        Assert.Equal("5칸 가운데 2칸만 셈했어요", v.Parts[StarPart.Gear].Hint);
        Assert.True(v.Parts[StarPart.Skill].Bad && v.Parts[StarPart.Fantomon].Bad);
        Assert.False(v.Parts[StarPart.Gear].Bad || v.Parts[StarPart.Relic].Bad);
        Assert.Equal("별 30개", v.Title);           // 10 + (1200 + 22 × 38) / 100
        Assert.Equal(5, v.Ways.Count);
        Assert.Single(v.Rows, r => r.Next);
        var empty = CalcViews.Star(T, new CalcSettings { StarSeason = 3 });
        Assert.Empty(empty.Ways);
        Assert.Equal("예: 170", empty.Parts[StarPart.Character].Sample);
        Assert.Equal("이 시즌의 보상을 다 받았어요", CalcViews.Star(T, new CalcSettings { StarSeason = 2, Before = "99999" }).NextTitle);
        foreach (var part in StarPlan.Parts) Assert.Equal("7", CalcViews.Typed(CalcViews.Typing(s, part, "7"), part));
    }

    // ---------- 설정

    [Fact]
    public void 적은_것은_다음에도_그대로()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sxs-calc-" + Guid.NewGuid().ToString("N")), path = Path.Combine(dir, "settings.json");
        try
        {
            var store = new SettingsStore(path);
            store.Save(new AppSettings { Calc = Filled with { Tab = "star", Gear = "110 112" } });
            Assert.Equal(Filled with { Tab = "star", Gear = "110 112" }, store.Load().Calc);
            File.WriteAllText(path, "{\"calc\":null,\"Calc\":null}");
            Assert.Equal(new CalcSettings(), store.Load().Calc);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
