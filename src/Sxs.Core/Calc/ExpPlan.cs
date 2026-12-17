namespace Sxs.Core.Calc;

/// <summary>경험치가 모이는 데 걸리는 시간. 무료 가속은 매일 아침 8시에 한꺼번에 들어오는 것으로 친다.</summary>
public static class ExpPlan
{
    /// <summary>매일 무료 가속 (시간).</summary>
    public const double BoostHours = 2;

    private const int ResetHour = 8;

    /// <summary>다음 아침 8시.</summary>
    public static DateTime NextReset(DateTime now)
    {
        var reset = now.Date.AddHours(ResetHour);
        return reset <= now ? reset.AddDays(1) : reset;
    }

    /// <summary>경험치 left 를 시간당 rate 로 모으는 데 걸리는 시간.</summary>
    public static double Hours(double left, double rate, DateTime now, bool boost)
    {
        if (left <= 0) return 0;
        if (!boost) return left / rate;
        double first = (NextReset(now) - now).TotalHours;
        if (left <= rate * first) return left / rate;       // 첫 가속을 받기 전에 다 모인다
        left -= rate * first;
        if (left <= rate * BoostHours) return first;        // 8시에 가속을 받는 순간
        left -= rate * BoostHours;
        double day = rate * (24 + BoostHours);
        double days = Math.Floor(left / day);
        left -= days * day;
        double hours = first + days * 24;
        if (left <= 0) return hours;
        return left <= rate * 24 ? hours + left / rate : hours + 24;
    }

    /// <summary>hours 시간 뒤의 시각 (초까지). 아주 작은 셈 찌꺼기 때문에 「08:00」 이 「07:59」 로 적히지 않게 1밀리초를 얹고 버린다.</summary>
    public static DateTime After(DateTime now, double hours) => now.AddSeconds(Math.Floor(hours * 3600 + 0.001));

    /// <summary>at 까지 모이는 경험치.</summary>
    public static double Gain(double rate, DateTime now, DateTime at, bool boost)
    {
        if (at <= now) return 0;
        int resets = 0;
        if (boost && NextReset(now) is var first && first <= at) resets = (int)Math.Floor((at - first).TotalDays) + 1;
        return rate * ((at - now).TotalHours + resets * BoostHours);
    }

    /// <summary>1레벨부터 모은 경험치가 total 이면 몇 레벨인가.</summary>
    public static int LevelAt(CalcTable table, int season, double total)
    {
        int level = 1;
        while (level < table.MaxLevel(season) && table.Total(season, level + 1) <= total) level++;
        return level;
    }
}
