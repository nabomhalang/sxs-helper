using Sxs.Core.Screens;

namespace Sxs.Core.Calc;

/// <summary>별 보상 하나: 이번 시즌까지 모은 별이 Stars 개면 Effect.</summary>
public sealed record StarReward(int Stars, string Effect);

/// <summary>한 레벨(장비 · 스킬 · 판타몬 · 유물은 한 칸의 한 레벨)이 주는 점수.</summary>
public sealed record StarPoints(int Character, int Gear, int Skill, int Fantomon, int Relic);

/// <summary>시즌 하나: 서버 오픈 From 일째 ~ Until 일째 · 최초의 별 셈법.</summary>
public sealed record CalcSeason(
    int Id, string Land, int From, int Until, int Base, int RelicBase, int Fixed, int PerStar, StarPoints Points, IReadOnlyList<StarReward> Rewards);

public enum OpenKind { Land, Season, Dungeon, Score, Map, Relic, Fantomon }

/// <summary>서버 오픈 Day 일째(첫날 = 1) 아침 8시에 열리는 것.</summary>
public sealed record ServerOpen(int Day, OpenKind Kind, string Name, string Note);

/// <summary>보물 대작전: First 일째부터 Every 일마다 한 회.</summary>
public sealed record TreasureRule(int First, int Every, IReadOnlyList<string> Rewards, IReadOnlyList<string> Games);

/// <summary>계산기 자료 (data/calc.toml).</summary>
public sealed class CalcTable
{
    public const string FileName = "calc.toml";

    private readonly Dictionary<int, long[]> _totals = [];

    /// <summary>시즌 → 한 레벨 올리는 데 드는 경험치 (첫 칸 = 1 → 2레벨).</summary>
    private readonly Dictionary<int, int[]> _needs = [];

    public required IReadOnlyList<CalcSeason> Seasons { get; init; }
    public required IReadOnlyList<ServerOpen> Opens { get; init; }
    public required TreasureRule Treasure { get; init; }

    private CalcTable() { }

    /// <summary>경험치 표가 있는 시즌들.</summary>
    public IReadOnlyList<int> ExpSeasons => [.. _needs.Keys.Order()];

    /// <summary>그 시즌 경험치 표의 가장 높은 레벨.</summary>
    public int MaxLevel(int season) => _totals[season].Length;

    /// <summary>level 이 되기까지 1레벨부터 모은 경험치.</summary>
    public long Total(int season, int level) => _totals[season][level - 1];

    /// <summary>level - 1 → level 에 드는 경험치 (1레벨은 0).</summary>
    public int Need(int season, int level) => level <= 1 ? 0 : _needs[season][level - 2];

    public CalcSeason Season(int id) => Seasons.First(s => s.Id == id);

    /// <exception cref="GameDataException">파일이 없거나 칸이 틀렸을 때.</exception>
    public static CalcTable Load(string dir)
    {
        var root = TomlNode.Read(Path.Combine(dir, FileName), FileName);
        var seasons = new List<CalcSeason>();
        foreach (var s in root.Tables("seasons", (_, i) => $"시즌 {i + 1}번째"))
        {
            var p = s.Table("points", "points") ?? throw new GameDataException($"{s.Where} 에 points 가 없어요.");
            var rewards = s.Tables("rewards", (_, i) => $"보상 {i + 1}번째").Select(r => new StarReward(r.Number("stars"), r.Text("effect"))).ToList();
            if (rewards.Zip(rewards.Skip(1)).Any(pair => pair.First.Stars >= pair.Second.Stars)) throw new GameDataException($"{s.Where} 의 rewards 는 별이 적은 것부터 적어야 해요.");
            var season = new CalcSeason(s.Number("id"), s.Text("land"), s.Number("from"), s.Number("until"), s.Number("base"), s.Number("relic_base"),
                s.Number("fixed"), s.Number("per_star"),
                new StarPoints(p.Number("character"), p.Number("gear"), p.Number("skill"), p.Number("fantomon"), p.Number("relic")), rewards);
            if (season.PerStar <= 0 || season.Until < season.From || (seasons.Count > 0 && season.From != seasons[^1].Until + 1))
                throw new GameDataException($"{s.Where} 의 날짜나 per_star 가 틀렸어요.");
            seasons.Add(season);
        }
        if (seasons.Count == 0) throw new GameDataException($"{FileName} 에 시즌([[seasons]])이 없어요.");

        var opens = root.Tables("opens", (_, i) => $"여는 날 {i + 1}번째").Select(o => new ServerOpen(o.Number("day"),
            Enum.TryParse<OpenKind>(o.Text("kind"), ignoreCase: true, out var kind) ? kind : throw new GameDataException($"{o.Where} 의 kind = \"{o.Text("kind")}\" 를 모르겠어요."),
            o.Text("name"), o.TextOr("note", ""))).OrderBy(o => o.Day).ToList();

        var t = root.Table("treasure", "treasure") ?? throw new GameDataException($"{FileName} 에 [treasure] 가 없어요.");
        var treasure = new TreasureRule(t.Number("first"), t.Number("every"), t.Texts("rewards"), t.Texts("games"));
        if (treasure.Every <= 0 || treasure.Games.Count == 0) throw new GameDataException($"{t.Where} 의 every · games 가 틀렸어요.");

        var table = new CalcTable { Seasons = seasons, Opens = opens, Treasure = treasure };
        foreach (var e in root.Tables("exp", (_, i) => $"경험치 {i + 1}번째"))
        {
            var need = e.NumberList("need");
            if (need.Any(n => n <= 0)) throw new GameDataException($"{e.Where} 의 need 에 0 이하인 값이 있어요.");
            var totals = new long[need.Length + 1];
            for (int i = 0; i < need.Length; i++) totals[i + 1] = totals[i] + need[i];
            if (!table._needs.TryAdd(e.Number("season"), need)) throw new GameDataException($"{e.Where} 의 시즌이 두 번 있어요.");
            table._totals[e.Number("season")] = totals;
        }
        if (table._needs.Count == 0) throw new GameDataException($"{FileName} 에 경험치([[exp]])가 없어요.");
        return table;
    }
}
