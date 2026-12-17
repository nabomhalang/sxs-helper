namespace Sxs.Core.Calc;

/// <summary>계산기에 적어 둔 것. 칸에 적은 글 그대로 둔다 (다음에 켜도 그대로 보이게).</summary>
public sealed record CalcSettings
{
    /// <summary>보던 계산기: exp · server · star.</summary>
    public string Tab { get; init; } = "exp";

    /// <summary>내 서버가 열린 날.</summary>
    public string Open { get; init; } = "";

    public int ExpSeason { get; init; } = 1;
    public string Level { get; init; } = "";
    public string Exp { get; init; } = "";
    public string PerHour { get; init; } = "";
    public string Goal { get; init; } = "";

    /// <summary>매일 무료 2시간 가속을 쓴다.</summary>
    public bool Boost { get; init; } = true;

    public int StarSeason { get; init; } = 1;
    public string Character { get; init; } = "";
    public string Gear { get; init; } = "";
    public string Skill { get; init; } = "";
    public string Fantomon { get; init; } = "";
    public string Relic { get; init; } = "";

    /// <summary>지난 시즌까지 모은 별.</summary>
    public string Before { get; init; } = "";
}
