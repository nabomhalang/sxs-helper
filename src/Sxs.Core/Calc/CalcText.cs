using System.Globalization;
using System.Text.RegularExpressions;

namespace Sxs.Core.Calc;

/// <summary>계산기 칸에 사람이 적은 글 읽기 · 값을 글로 적기.</summary>
public static partial class CalcText
{
    [GeneratedRegex(@"\G(\d+(?:\.\d+)?|\.\d+)(억|천만|백만|만|천|[kmb])?", RegexOptions.IgnoreCase)]
    private static partial Regex Piece();

    [GeneratedRegex(@"^(?:(\d{4})\D+)?(\d{1,2})\D+(\d{1,2})\D*$")]
    private static partial Regex Spaced();

    [GeneratedRegex(@"^(\d{4})?(\d{2})(\d{2})$")]
    private static partial Regex Packed();

    /// <summary>숫자: 「12,000」 「182만」 「1억 2000만」 「1.82M」. 못 읽으면 null.</summary>
    public static double? Number(string? text)
    {
        string s = (text ?? "").Replace(",", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal);
        if (s.Length == 0 || s.Length > 24) return null;
        double sum = 0;
        int at = 0;
        while (at < s.Length)
        {
            var m = Piece().Match(s, at);
            if (!m.Success) return null;
            double unit = m.Groups[2].Value.ToLowerInvariant() switch
            {
                "억" => 1e8, "천만" => 1e7, "백만" => 1e6, "만" => 1e4, "천" => 1e3, "k" => 1e3, "m" => 1e6, "b" => 1e9, _ => 1,
            };
            sum += double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * unit;
            at += m.Length;
        }
        return sum < 1e15 ? sum : null;
    }

    /// <summary>레벨처럼 작은 정수. 못 읽거나 0 이면 null.</summary>
    public static int? Level(string? text) => Number(text) is { } n and >= 1 and <= 9999 ? (int)n : null;

    /// <summary>칸마다 적은 레벨들: 「110 112 115」 「110, 112, 115」. 못 읽는 것이 있으면 null.</summary>
    public static IReadOnlyList<double>? Levels(string? text)
    {
        var parts = (text ?? "").Split([' ', ',', '/', '·', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var values = new List<double>();
        foreach (var part in parts)
        {
            if (!double.TryParse(part.TrimStart('+'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double v) || v > 9999) return null;
            values.Add(v);
        }
        return values;
    }

    /// <summary>날짜: 「2026-11-21」 「11/21」 「11월 21일」 「1121」. 해를 안 적으면 오늘까지의 가장 가까운 그날. 못 읽으면 null.</summary>
    public static DateOnly? Date(string? text, DateOnly today)
    {
        string s = (text ?? "").Trim();
        var m = Packed().Match(s);
        if (!m.Success) m = Spaced().Match(s);
        if (!m.Success) return null;
        int month = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), day = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        DateOnly? Make(int year) => month is >= 1 and <= 12 && day >= 1 && year is >= 2000 and <= 9000 && day <= DateTime.DaysInMonth(year, month) ? new DateOnly(year, month, day) : null;
        if (m.Groups[1].Success) return Make(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        return Make(today.Year) is { } now && now <= today ? now : Make(today.Year - 1);
    }

    public const string Weekdays = "일월화수목금토";

    public static string Count(double n) => Math.Round(n, MidpointRounding.AwayFromZero).ToString("#,0", CultureInfo.InvariantCulture);

    /// <summary>「12/23(수)」.</summary>
    public static string Day(DateOnly d) => $"{d.Month}/{d.Day}({Weekdays[(int)d.DayOfWeek]})";

    /// <summary>「12/23(수) 08:05」 · 해가 다르면 「27.1/2(토) 08:05」.</summary>
    public static string When(DateTime at, DateTime now) =>
        (at.Year == now.Year ? "" : $"{at.Year % 100:00}.") + $"{Day(DateOnly.FromDateTime(at))} {at.Hour:00}:{at.Minute:00}";

    /// <summary>「3일 4시간」 「9시간 30분」 「12분」 (분은 올림 · 하루가 넘으면 분은 안 적음).</summary>
    public static string Duration(double hours)
    {
        long minutes = (long)Math.Ceiling(hours * 60);
        long d = minutes / 1440, h = minutes % 1440 / 60, m = minutes % 60;
        var parts = new List<string>();
        if (d > 0) parts.Add($"{d:#,0}일");
        if (h > 0) parts.Add($"{h}시간");
        if (m > 0 && d == 0) parts.Add($"{m}분");
        return parts.Count > 0 ? string.Join(' ', parts) : "지금";
    }
}
