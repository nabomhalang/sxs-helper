using System.Globalization;

namespace Sxs.Core.Calc;

/// <summary>경험치 표의 한 줄. Marks = 그 레벨쯤에 열리는 것 (「12/23 황천각」).</summary>
public sealed record ExpRow(int Level, string Left, string Time, string When, bool Goal, string Marks);

/// <summary>새로 열리는 날의 예상 레벨.</summary>
public sealed record ExpMark(string Name, string When, string Level);

/// <param name="Hint">지금 경험치 칸 아래의 글 · Bad 면 고쳐야 하는 것.</param>
public sealed record ExpView(string Hint, bool Bad, string Title, string Sub, string LeftHead, string TimeHead, IReadOnlyList<ExpRow> Rows, IReadOnlyList<ExpMark> Marks);

public sealed record DayLine(string Name, string Note, string When, string Away, OpenKind? Kind, bool Warn);

/// <summary>달력 한 칸. ServerDay 가 0 이면 서버가 열리기 전.</summary>
public sealed record DayCell(DateOnly Date, bool InMonth, bool Today, int ServerDay, IReadOnlyList<DayEvent> Events)
{
    public string Tip => ServerDay < 1 ? "" : $"{ServerDay}일째" + string.Concat(Events.Select(e => "\n" + e.Name));

    /// <summary>칸 안에 적는 짧은 이름들 (미리 챙길 것은 뺀다).</summary>
    public IReadOnlyList<(string Text, OpenKind? Kind)> Marks => [.. Events.Where(e => !e.Warn).Select(e => (CalcViews.Short(e), e.Kind))];
}

public sealed record DayGroup(string Title, string Sub, IReadOnlyList<DayLine> Lines);

/// <param name="Ready">서버가 열린 날을 읽었나 (아니면 Title · Sub 가 무엇을 적을지 알려 준다).</param>
public sealed record ServerView(bool Ready, bool Bad, string Title, string Sub, IReadOnlyList<DayLine> Next);

public sealed record StarPartView(StarPart Part, string Score, string Sample, string Hint, bool Bad);

public sealed record StarRow(string Stars, string Effect, string State, bool Got, bool Next);

public sealed record StarView(
    string Title, string Sub, double Filled, string NextTitle, string NextSub, IReadOnlyList<(string Name, string Levels)> Ways,
    IReadOnlyDictionary<StarPart, StarPartView> Parts, IReadOnlyList<StarRow> Rows);

/// <summary>계산기 화면에 적는 글 (윈도우 · 맥이 같은 말을 쓰게). 시각은 부르는 쪽이 준다.</summary>
public static class CalcViews
{
    private const double TooLong = 24 * 365 * 5;

    public const string PlaceholderDate = "예: 10-05";
    public const string ExpFoot = "새 던전 · 시즌이 열리는 날은 「서버 일정」 에 서버가 열린 날을 적으면 같이 보여요.";
    public const string ServerFoot = "날짜는 먼저 열린 글로벌 서버의 순서로 셈한 거예요. 서버를 합칠 때 며칠 달라질 수 있으니 게임 안의 남은 시간을 먼저 봐 주세요. 시즌 3부터의 던전 이름은 한국 서버에 열린 뒤에 적을게요.";
    public const string StarFoot = "한 칸에 레벨 하나만 적으면 평균으로 셈해요. 칸마다 적으면(예: 110 112 115 113 118) 더 정확해요.";

    /// <summary>화면 제목 아래의 글.</summary>
    public static string Head(string tab) => tab switch
    {
        "server" => "다음에 무엇이 열리는지 달력으로 보여 드려요",
        "star" => "별 몇 개인지 · 다음 보상까지 셈해 드려요",
        _ => "다음 레벨까지 얼마나 걸리는지 셈해 드려요",
    };

    /// <summary>셈을 맞춰 본 곳.</summary>
    public static Uri Page(string tab) => new("https://swordxstaff.ledinwiki.org/" + tab switch { "server" => "roadmap", "star" => "season-calc", _ => "exp-calc" });

    public static ServerDays? Days(CalcTable table, CalcSettings s, DateOnly today) =>
        CalcText.Date(s.Open, today) is { } open && open <= today ? new ServerDays(table, open) : null;

    // ---------- 경험치

    public static ExpView Exp(CalcTable table, CalcSettings s, DateTime now)
    {
        int season = table.ExpSeasons.Contains(s.ExpSeason) ? s.ExpSeason : table.ExpSeasons[0];
        int max = table.MaxLevel(season);
        int? typed = CalcText.Level(s.Level);
        int level = Math.Min(typed ?? 1, max);
        int goal = Math.Clamp(CalcText.Level(s.Goal) ?? DefaultGoal(level), level, max);
        double? exp = s.Exp.Length == 0 ? 0 : CalcText.Number(s.Exp), rate = s.PerHour.Length == 0 ? 0 : CalcText.Number(s.PerHour);
        int need = level < max ? table.Need(season, level + 1) : 0;

        string hint = "";
        bool bad = true;
        if (s.Level.Length > 0 && typed is null) hint = "레벨을 숫자로 적어 주세요";
        else if (typed > max) hint = $"이 시즌의 경험치는 {max}레벨까지 있어요";
        else if (exp is null) hint = "지금 경험치를 숫자로 적어 주세요";
        else if (rate is null) hint = "시간당 경험치를 숫자로 적어 주세요";
        else if (s.Goal.Length > 0 && CalcText.Level(s.Goal) is null) hint = "목표 레벨을 숫자로 적어 주세요";
        else if (typed is not null && level < max && exp >= need) hint = $"{level}레벨의 경험치는 0 ~ {CalcText.Count(need - 1)} 이에요";
        else
        {
            bad = false;
            if (typed is not null && level < max) hint = $"다음 레벨까지 {CalcText.Count(need)} 가운데 {(exp.Value / need * 100).ToString("0.0", CultureInfo.InvariantCulture)}%";
        }

        // 잘못 적은 칸이 있으면 셈하지 않고 표만 보여 준다
        bool known = !bad && typed is not null, timed = known && rate > 0;
        double have = table.Total(season, level) + (known ? exp!.Value : 0);
        double Left(int at) => Math.Max(0, table.Total(season, at) - have);
        double HoursTo(int at) => ExpPlan.Hours(Left(at), rate!.Value, now, s.Boost);

        // 새 던전 · 시즌이 열릴 때의 예상 레벨 (이 시즌 것과 다음 시즌 시작까지)
        var marks = new List<ExpMark>();
        var byLevel = new Dictionary<int, List<string>>();
        if (timed && Days(table, s, DateOnly.FromDateTime(now)) is { } days)
        {
            var seasonNow = table.Season(season);
            foreach (var open in table.Opens.Where(o => o.Kind is OpenKind.Dungeon or OpenKind.Season && o.Day >= seasonNow.From && o.Day <= seasonNow.Until + 1))
            {
                if (open.Kind == OpenKind.Dungeon && table.Opens.Any(o => o.Day == open.Day && o.Kind == OpenKind.Season)) continue;    // 시즌 첫 던전은 시즌 시작과 한 줄
                var at = days.DateOf(open.Day).ToDateTime(new TimeOnly(8, 0));
                if (at <= now) continue;
                int then = ExpPlan.LevelAt(table, season, have + ExpPlan.Gain(rate!.Value, now, at, s.Boost));
                marks.Add(new ExpMark(open.Name, CalcText.Day(DateOnly.FromDateTime(at)), $"{then}레벨쯤"));
                if (!byLevel.TryGetValue(then, out var list)) byLevel[then] = list = [];
                list.Add($"{at.Month}/{at.Day} {open.Name.Split(" · ")[0]}");
            }
        }

        var rows = new List<ExpRow>();
        int last = Math.Min(max, Math.Max(goal, level + 25));
        for (int at = known ? level + 1 : 2; at <= (known ? last : max); at++)
        {
            string time = "", when = "";
            if (timed)
            {
                double hours = HoursTo(at);
                time = hours > TooLong ? "5년 넘게" : CalcText.Duration(hours);
                when = hours > TooLong ? "" : CalcText.When(ExpPlan.After(now, hours), now);
            }
            else if (!known) time = CalcText.Count(table.Total(season, at));
            rows.Add(new ExpRow(at, CalcText.Count(known ? Left(at) : table.Need(season, at)), time, when, known && at == goal && goal > level, string.Join(" · ", byLevel.GetValueOrDefault(at) ?? [])));
        }

        string title, sub;
        if (!known)
        {
            title = $"시즌 {season} 레벨별 경험치";
            sub = bad ? hint : "지금 레벨 · 경험치 · 시간당 경험치를 적으면 언제 오르는지 알려 드려요";
        }
        else if (level >= max) (title, sub) = ("이 시즌 표의 끝이에요", $"시즌 {season}의 경험치는 {max}레벨까지 있어요");
        else if (goal <= level) (title, sub) = ("목표 레벨에 벌써 왔어요", "목표를 지금보다 높게 적어 주세요");
        else if (!timed) (title, sub) = ($"{goal}레벨까지 경험치 {CalcText.Count(Left(goal))}", "시간당 경험치를 적으면 언제 오르는지 알려 드려요");
        else
        {
            double hours = HoursTo(goal);
            title = hours > TooLong ? $"{goal}레벨까지 5년 넘게 걸려요" : $"{goal}레벨까지 {CalcText.Duration(hours)}";
            sub = (hours > TooLong ? "" : $"{CalcText.When(ExpPlan.After(now, hours), now)}쯤 · ") + $"남은 경험치 {CalcText.Count(Left(goal))}";
        }
        return new ExpView(hint, bad, title, sub, known ? "남은 경험치" : "드는 경험치", known ? "걸리는 시간" : "1레벨부터", rows, marks);
    }

    /// <summary>목표를 안 적었을 때: 다음 10 단위.</summary>
    public static int DefaultGoal(int level) => (level / 10 + 1) * 10;

    // ---------- 서버 일정

    public static ServerView Server(CalcTable table, CalcSettings s, DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        if (s.Open.Trim().Length == 0)
            return new(false, false, "내 서버가 언제 열렸나요?", "캐릭터를 만든 날이 아니라 서버가 열린 날을 적어 주세요", []);
        if (CalcText.Date(s.Open, today) is not { } open) return new(false, true, "날짜를 못 읽었어요", "「10-05」 이나 「2026-10-05」 처럼 적어 주세요", []);
        if (open > today) return new(false, true, "아직 안 온 날이에요", "서버가 열린 날을 적어 주세요", []);

        var days = new ServerDays(table, open);
        int day = days.DayOf(today);
        var season = days.SeasonAt(day);
        var next = days.NextSeason(day);
        string title = $"오늘은 {day}일째" + (season is null ? "" : $" · 시즌 {season.Id}의 {day - season.From + 1}일째");
        string sub = next is not null ? $"시즌 {next.Id}까지 {next.From - day}일 · {CalcText.Day(days.DateOf(next.From))} 아침 8시" : "다음 시즌 날짜는 아직 몰라요";

        var lines = new List<DayLine>();
        foreach (var o in table.Opens.Where(o => o.Day >= day).Take(6)) lines.Add(Line(days, day, o));
        return new(true, false, title, sub, lines);
    }

    /// <summary>서버가 열린 날을 모르면 며칠째인지만.</summary>
    private static DayLine Line(ServerDays? days, int today, ServerOpen o) =>
        new(o.Name, Note(o.Kind, o.Note), days is null ? $"{o.Day}일째" : CalcText.Day(days.DateOf(o.Day)), days is null ? "" : Away(o.Day - today), o.Kind, false);

    private static string Note(OpenKind? kind, string note) => kind == OpenKind.Dungeon && note.Length > 0 ? "전투력 " + note : note;

    /// <summary>달력 칸에 들어가는 짧은 이름.</summary>
    internal static string Short(DayEvent e) => e.Kind switch
    {
        OpenKind.Season => e.Name.Split(" 시작")[0],
        OpenKind.Land => e.Name.Split(" · ")[^1],
        OpenKind.Dungeon => e.Name.StartsWith("시즌", StringComparison.Ordinal) ? "새 던전" : e.Name.Split(' ')[0],
        OpenKind.Score => "점수판", OpenKind.Map => "지도", OpenKind.Relic => "유물",
        OpenKind.Fantomon => "판타몬",
        _ => e.Name.Replace("대작전 ", "", StringComparison.Ordinal).TrimEnd('회'),
    };

    private static string Away(int days) => days == 0 ? "오늘" : days > 0 ? $"D-{days}" : "지남";

    /// <summary>그달의 달력 (일요일부터 · 여섯 줄). 서버가 열리기 전 날은 ServerDay = 0.</summary>
    public static IReadOnlyList<DayCell> Month(ServerDays days, DateOnly month, DateOnly today)
    {
        var first = new DateOnly(month.Year, month.Month, 1);
        var from = first.AddDays(-(int)first.DayOfWeek);
        return [.. Enumerable.Range(0, 42).Select(i =>
        {
            var date = from.AddDays(i);
            int day = Math.Max(0, days.DayOf(date));
            int round = day < 1 ? 0 : days.TreasureStart(day);
            return new DayCell(date, date.Month == month.Month, date == today, day, round == 0 ? days.Events(day) : [.. days.Events(day), new DayEvent(null, $"보물 대작전 {round}회", "")]);
        })];
    }

    public static string MonthTitle(DateOnly month) => $"{month.Year}년 {month.Month}월";

    /// <summary>고른 날: 제목 · 그날의 시즌 · 그날 있는 일들.</summary>
    public static DayGroup Detail(CalcTable table, ServerDays days, DateOnly date)
    {
        int day = days.DayOf(date);
        string title = $"{date.Month}월 {date.Day}일 {CalcText.Weekdays[(int)date.DayOfWeek]}요일";
        if (day < 1) return new(title, "서버가 열리기 전이에요", []);
        var season = days.SeasonAt(day);
        var lines = days.Events(day).Select(e => new DayLine(e.Name, Note(e.Kind, e.Note), "", "", e.Kind, e.Warn)).ToList();
        int round = days.TreasureRound(day);
        if (round > 0)
        {
            var (reward, game) = days.Treasure(round);
            int at = (day - table.Treasure.First) % table.Treasure.Every + 1;
            lines.Add(new DayLine($"보물 대작전 {round}회 · {at}일째", string.Join(" · ", new[] { reward, game }.Where(t => t.Length > 0)), "", "", null, false));
        }
        if (date.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Wednesday or DayOfWeek.Friday) lines.Add(new DayLine("길드전", "매주 월 · 수 · 금", "", "", null, false));
        return new(title, $"{day}일째" + (season is null ? day < table.Seasons[0].From ? " · 시즌 1 전" : "" : $" · 시즌 {season.Id}의 {day - season.From + 1}일째"), lines);
    }

    /// <summary>처음부터 끝까지의 일정, 시즌마다 한 묶음.</summary>
    public static IReadOnlyList<DayGroup> Timeline(CalcTable table, ServerDays? days, DateOnly today)
    {
        int now = days?.DayOf(today) ?? 0;
        DayGroup Group(string title, int from, int until) => new(title, days is null ? $"{from} ~ {until}일째" : $"{CalcText.Day(days.DateOf(from))} ~ {CalcText.Day(days.DateOf(until))} · {until - from + 1}일",
            [.. table.Opens.Where(o => o.Day >= from && o.Day <= until).Select(o => Line(days, now, o))]);
        return [Group("시즌 1 전", 1, table.Seasons[0].From - 1), .. table.Seasons.Select(s => Group($"시즌 {s.Id} · {s.Land}", s.From, s.Until))];
    }

    // ---------- 최초의 별

    public static string PartName(StarPart part) => part switch
    {
        StarPart.Character => "캐릭터", StarPart.Gear => "장비", StarPart.Skill => "스킬", StarPart.Fantomon => "판타몬", _ => "유물",
    };

    /// <summary>「5칸 평균 레벨」.</summary>
    public static string PartSub(StarPart part) => part switch
    {
        StarPart.Character => "레벨", StarPart.Relic => "20칸 평균 강화 (+)", _ => $"{StarPlan.Slots(part)}칸 평균 레벨",
    };

    public static string Typed(CalcSettings s, StarPart part) => part switch
    {
        StarPart.Character => s.Character, StarPart.Gear => s.Gear, StarPart.Skill => s.Skill, StarPart.Fantomon => s.Fantomon, _ => s.Relic,
    };

    public static CalcSettings Typing(CalcSettings s, StarPart part, string text) => part switch
    {
        StarPart.Character => s with { Character = text }, StarPart.Gear => s with { Gear = text }, StarPart.Skill => s with { Skill = text },
        StarPart.Fantomon => s with { Fantomon = text }, _ => s with { Relic = text },
    };

    public static StarView Star(CalcTable table, CalcSettings s)
    {
        var season = table.Seasons.FirstOrDefault(x => x.Id == s.StarSeason) ?? table.Seasons[0];
        var levels = new Dictionary<StarPart, IReadOnlyList<double>>();
        var hints = new Dictionary<StarPart, (string Text, bool Bad)>();
        foreach (var part in StarPlan.Parts)
        {
            var read = CalcText.Levels(Typed(s, part));
            int slots = StarPlan.Slots(part);
            if (read is null) hints[part] = ("숫자만 적어 주세요", true);
            else if (read.Count > slots) hints[part] = (slots == 1 ? "레벨 하나만 적어 주세요" : $"{slots}칸보다 많이 적었어요", true);
            else if (read.Count > 1 && read.Count < slots) hints[part] = ($"{slots}칸 가운데 {read.Count}칸만 셈했어요", false);
            else if (read.Count == slots && slots > 1) hints[part] = ($"평균 {read.Average().ToString("0.#", CultureInfo.InvariantCulture)}", false);
            else hints[part] = ($"{StarPlan.Floor(season, part)}을 넘는 만큼 점수가 돼요", false);
            levels[part] = hints[part].Bad ? [] : read!;
        }
        var plan = new StarPlan(season, levels, (int)Math.Min(1_000_000, CalcText.Number(s.Before) ?? 0));

        bool empty = levels.Values.All(v => v.Count == 0);
        var rows = season.Rewards.Select(r => new StarRow(CalcText.Count(r.Stars), r.Effect,
            r.Stars <= plan.Stars ? "받음" : r == plan.Next ? $"{CalcText.Count(plan.StarsLeft)}개 더" : "", r.Stars <= plan.Stars, r == plan.Next)).ToList();
        var ways = plan.Next is null || empty ? [] : StarPlan.Parts.Select(p => (PartName(p), p switch
        {
            StarPart.Character => $"{CalcText.Count(plan.LevelsFor(p))}레벨", StarPart.Relic => $"강화 {CalcText.Count(plan.LevelsFor(p))}번", _ => $"{CalcText.Count(plan.LevelsFor(p))}레벨",
        })).ToList();
        int got = rows.Count(r => r.Got);
        return new StarView(
            empty ? "레벨을 적으면 별을 셈해 드려요" : $"별 {CalcText.Count(plan.Stars)}개",
            empty ? $"시즌 {season.Id}은 누구나 {season.Fixed}개에서 시작하고 {season.PerStar}점마다 1개예요"
                : $"점수 {CalcText.Count(plan.Score)} · 다음 별까지 {CalcText.Count(plan.ToNextStar)}점 · 보상 {got}/{rows.Count}",
            rows.Count == 0 ? 0 : got / (double)rows.Count,
            plan.Next is null ? "이 시즌의 보상을 다 받았어요" : $"별 {CalcText.Count(plan.Next.Stars)}개 · {plan.Next.Effect}",
            plan.Next is null ? "" : $"{CalcText.Count(plan.StarsLeft)}개 더 = {CalcText.Count(plan.ScoreLeft)}점" + (empty ? "" : ". 한 가지만 올린다면 (칸을 다 합쳐서)"),
            ways, StarPlan.Parts.ToDictionary(p => p, p => new StarPartView(p, $"{CalcText.Count(plan.Scores[p])}점", $"예: {StarPlan.Floor(season, p) + (p == StarPart.Relic ? 2 : 10)}", hints[p].Text, hints[p].Bad)), rows);
    }
}
