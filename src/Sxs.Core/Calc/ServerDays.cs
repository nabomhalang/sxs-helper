namespace Sxs.Core.Calc;

/// <summary>달력 · 일정에 적는 일 하나. Warn = 미리 챙길 것 (여는 날 전날).</summary>
public sealed record DayEvent(OpenKind? Kind, string Name, string Note, bool Warn = false);

/// <summary>내 서버의 며칠째에 무엇이 있나. 서버가 열린 날이 1일째.</summary>
public sealed class ServerDays(CalcTable table, DateOnly open)
{
    public DateOnly Open => open;

    public int DayOf(DateOnly date) => date.DayNumber - open.DayNumber + 1;

    public DateOnly DateOf(int day) => open.AddDays(day - 1);

    /// <summary>그날의 시즌. 시즌 1 전이거나 아는 시즌이 끝났으면 null.</summary>
    public CalcSeason? SeasonAt(int day) => table.Seasons.FirstOrDefault(s => day >= s.From && day <= s.Until);

    /// <summary>그날 뒤에 시작하는 첫 시즌.</summary>
    public CalcSeason? NextSeason(int day) => table.Seasons.FirstOrDefault(s => s.From > day);

    /// <summary>그날이 보물 대작전의 첫날이면 그 회차 (1부터). 아니면 0.</summary>
    public int TreasureStart(int day) =>
        day >= table.Treasure.First && (day - table.Treasure.First) % table.Treasure.Every == 0 ? (day - table.Treasure.First) / table.Treasure.Every + 1 : 0;

    /// <summary>그날이 들어 있는 보물 대작전 회차 (아직이면 0).</summary>
    public int TreasureRound(int day) => day < table.Treasure.First ? 0 : (day - table.Treasure.First) / table.Treasure.Every + 1;

    /// <summary>그 회차의 보상 (모르면 빈 글) · 같이 열리는 놀이 (첫 회는 없음).</summary>
    public (string Reward, string Game) Treasure(int round)
    {
        var t = table.Treasure;
        return (round >= 1 && round <= t.Rewards.Count ? t.Rewards[round - 1] : "", round >= 2 ? t.Games[(round - 2) % t.Games.Count] : "");
    }

    /// <summary>그날 열리는 것 · 미리 챙길 것. 서버가 열리기 전이면 빈 목록.</summary>
    public IReadOnlyList<DayEvent> Events(int day)
    {
        var list = new List<DayEvent>();
        if (day < 1) return list;
        foreach (var o in table.Opens.Where(o => o.Day == day)) list.Add(new DayEvent(o.Kind, o.Name, o.Note));
        // 첫날부터 있는 던전 말고, 다음 날 새 던전이 열리면 횟수를 남겨 두라고 적는다
        if (table.Opens.FirstOrDefault(o => o.Day == day + 1 && o.Kind == OpenKind.Dungeon) is { } next)
            list.Add(new DayEvent(null, $"내일 {next.Name} 열림", "오늘 던전 보상 횟수를 4번 남겨 두면 첫날 6번 받을 수 있어요", Warn: true));
        return list;
    }
}
