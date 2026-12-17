namespace Sxs.Core.Calc;

public enum StarPart { Character, Gear, Skill, Fantomon, Relic }

/// <summary>최초의 별 셈: 다섯 가지의 레벨 → 점수 → 별.</summary>
public sealed class StarPlan
{
    public static readonly IReadOnlyList<StarPart> Parts = [StarPart.Character, StarPart.Gear, StarPart.Skill, StarPart.Fantomon, StarPart.Relic];

    public CalcSeason Season { get; }

    /// <summary>지난 시즌까지 모은 별.</summary>
    public int Before { get; }

    public IReadOnlyDictionary<StarPart, int> Scores { get; }
    public int Score { get; }

    /// <summary>지난 시즌 것까지 더한 별.</summary>
    public int Stars { get; }

    /// <summary>다음 별 하나까지 남은 점수.</summary>
    public int ToNextStar { get; }

    /// <summary>다음 보상 (다 받았으면 null) · 거기까지 남은 별과 점수.</summary>
    public StarReward? Next { get; }
    public int StarsLeft { get; }
    public int ScoreLeft { get; }

    /// <param name="levels">칸마다의 레벨. 하나만 있으면 모든 칸의 평균.</param>
    public StarPlan(CalcSeason season, IReadOnlyDictionary<StarPart, IReadOnlyList<double>> levels, int before)
    {
        Season = season;
        Before = season.Id == 1 ? 0 : Math.Max(0, before);
        Scores = Parts.ToDictionary(p => p, p => PartScore(season, p, levels.GetValueOrDefault(p) ?? []));
        Score = Scores.Values.Sum();
        int gained = season.Fixed + Score / season.PerStar;
        Stars = Before + gained;
        ToNextStar = season.PerStar - Score % season.PerStar;
        Next = season.Rewards.FirstOrDefault(r => r.Stars > Stars);
        if (Next is null) return;
        StarsLeft = Next.Stars - Stars;
        ScoreLeft = ToNextStar + (StarsLeft - 1) * season.PerStar;
    }

    /// <summary>칸 수.</summary>
    public static int Slots(StarPart part) => part switch
    {
        StarPart.Character => 1, StarPart.Gear => 5, StarPart.Skill => 8, StarPart.Fantomon => 4, _ => 20,
    };

    /// <summary>점수가 0 인 레벨.</summary>
    public static int Floor(CalcSeason season, StarPart part) => part == StarPart.Relic ? season.RelicBase : season.Base;

    /// <summary>한 칸의 한 레벨이 주는 점수.</summary>
    public static int Point(CalcSeason season, StarPart part) => part switch
    {
        StarPart.Character => season.Points.Character, StarPart.Gear => season.Points.Gear, StarPart.Skill => season.Points.Skill,
        StarPart.Fantomon => season.Points.Fantomon, _ => season.Points.Relic,
    };

    private static int PartScore(CalcSeason season, StarPart part, IReadOnlyList<double> levels)
    {
        int floor = Floor(season, part);
        double over = levels.Count == 1 ? Math.Max(0, levels[0] - floor) * Slots(part) : levels.Sum(l => Math.Max(0, l - floor));
        return (int)Math.Floor(over * Point(season, part) + 0.5);
    }

    /// <summary>다음 보상까지 이것만 올린다면 (칸을 다 합쳐) 몇 레벨.</summary>
    public int LevelsFor(StarPart part) => (int)Math.Ceiling(ScoreLeft / (double)Point(Season, part));
}
