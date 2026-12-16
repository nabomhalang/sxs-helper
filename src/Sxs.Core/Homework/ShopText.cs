using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Sxs.Core.Homework;

/// <summary>창의 「n/N」: 오늘 한 횟수 / 하루 최대.</summary>
public readonly record struct ShopCount(int Done, int Limit)
{
    public override string ToString() => $"{Done}/{Limit}";
}

/// <summary>
/// 구매 · 기부 · 임대 창에서 글자로 읽은 것 → 숫자. **꼴이 딱 맞을 때만** 값을 주고, 조금이라도 이상하면 null 이다
/// (null = 못 읽음 → 사는 쪽은 그 창을 「취소」 한다). 글자 읽기가 숫자 하나를 빼먹거나 더 붙이면 잘못 사게 되므로
/// 비슷한 글자(O → 0 · l → 1)를 고쳐 읽지 않는다.
/// </summary>
public static partial class ShopText
{
    /// <summary>
    /// 「오늘 한정 구매: 4/20」 · 「매일 기부 횟수: 3/5」 → 4/20.
    /// 이름표 끝(「구매」 · 「횟수」)이 바로 앞에 같이 읽혀야 하고(사이의 「:」 는 빠지거나 「.」 「;」 로 읽혀도 됨 — 숫자로 헷갈릴 글자가 아니라서),
    /// 글 안의 숫자는 n/N 뿐 · 0 ≤ n ≤ N · 1 ≤ N ≤ 99.
    /// </summary>
    public static ShopCount? Count(string text)
    {
        string s = Squash(text);
        var matches = CountPattern().Matches(s);
        if (matches.Count != 1) return null;
        var m = matches[0];
        var n = m.Groups["n"];
        var limit = m.Groups["limit"];
        // n/N 밖에 숫자가 더 있으면 (잘못 붙은 숫자) 안 받는다
        if (s.Remove(n.Index, limit.Index + limit.Length - n.Index).Any(char.IsAsciiDigit)) return null;
        int done = Parse(n.Value), max = Parse(limit.Value);
        return max >= 1 && done <= max ? new ShopCount(done, max) : null;
    }

    /// <summary>
    /// 던전 화면의 「일일 보상 수령 횟수: 4/2」 → 4 (남은 횟수). 산 만큼 2 를 넘으므로 <see cref="Count"/> 와 달리 n 이 더 커도 된다 (한 자리까지).
    /// 나머지 규칙은 같다: 이름표 끝 「횟수」 가 같이 읽혀야 하고 글 안의 숫자는 n/2 뿐.
    /// </summary>
    public static int? Reward(string text)
    {
        string s = Squash(text);
        var matches = RewardPattern().Matches(s);
        return matches.Count == 1 && s.Count(char.IsAsciiDigit) == 2 ? Parse(matches[0].Groups["n"].Value) : null;
    }

    /// <summary>
    /// 단추 알약처럼 **숫자만 있는** 자리: 「150」 · 「1,080」 → 값 (1 ~ 99,999). 숫자 말고 다른 글자가 끼면 null.
    /// </summary>
    public static int? Amount(string text)
    {
        string s = Squash(text);
        if (!AmountPattern().IsMatch(s)) return null;
        string digits = s.Replace(",", "", StringComparison.Ordinal);
        if (digits.Length > 5 || digits[0] == '0') return null;
        return Parse(digits);
    }

    /// <summary>「무료 기부」 단추: 「무료」 가 읽히고 숫자가 하나도 없을 때만.</summary>
    public static bool Free(string text)
    {
        string s = Squash(text);
        return s.Contains("무료", StringComparison.Ordinal) && !s.Any(char.IsAsciiDigit);
    }

    /// <summary>확인 창 글: 「20루나를 …」 처럼 「N루나」 가 한 번만, 글 안의 숫자는 그것뿐일 때 → N (1 ~ 99,999).</summary>
    public static int? Luna(string text)
    {
        string s = Squash(text);
        var matches = LunaPattern().Matches(s);
        if (matches.Count != 1) return null;
        var number = matches[0].Groups["n"];
        if (s.Remove(number.Index, number.Length).Any(char.IsAsciiDigit)) return null;
        string digits = number.Value.Replace(",", "", StringComparison.Ordinal);
        return digits.Length <= 5 && digits[0] != '0' ? Parse(digits) : null;
    }

    /// <summary>
    /// 도구 남은 시간: 「추가로 1일 22시간 57분 57초 사용 가능」 → 1일 22:57:57. 「시간」 은 꼭 있어야 하고
    /// (일 · 분 · 초는 빠져도 됨), 시 &lt; 24 · 분 · 초 &lt; 60, 글 안의 숫자는 그것뿐.
    /// </summary>
    public static TimeSpan? Left(string text)
    {
        string s = Squash(text);
        var matches = LeftPattern().Matches(s);
        if (matches.Count != 1) return null;
        var m = matches[0];
        if (s.Remove(m.Index, m.Length).Any(char.IsAsciiDigit)) return null;
        int Part(string name) => m.Groups[name].Success ? Parse(m.Groups[name].Value) : 0;
        int d = Part("d"), h = Part("h"), min = Part("m"), sec = Part("s");
        return h < 24 && min < 60 && sec < 60 ? new TimeSpan(d, h, min, sec) : null;
    }

    /// <summary>
    /// 같은 자리를 여러 가지로 읽은 값들 중: **둘 이상 읽혔고, 읽힌 것이 다 같을 때만** 그 값.
    /// 하나만 읽혔거나 서로 다르면 null (= 못 읽음).
    /// </summary>
    public static T? Agree<T>(IEnumerable<T?> values) where T : struct
    {
        var read = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return read.Count >= 2 && read.All(v => v.Equals(read[0])) ? read[0] : null;
    }

    /// <summary>
    /// 사람이 보는 줄에 적어도 되는 글자만 남긴다 (숫자 · 기호 · 창에 나오는 낱말의 글자). 나머지(글자 · 다른 한글)는 「·」.
    /// 읽은 글 그대로 적지 않으려고 — 창 뒤로 다른 사람 이름이 비쳐 읽혀도 남지 않게.
    /// </summary>
    public static string Safe(string text)
    {
        var sb = new StringBuilder();
        foreach (char c in Squash(text))
            sb.Append(char.IsAsciiDigit(c) || Marks.Contains(c, StringComparison.Ordinal) || Words.Contains(c, StringComparison.Ordinal) ? c : '·');
        return sb.ToString();
    }

    /// <summary>기호는 그대로 (이름이 아니라서) — 「:」 가 무엇으로 읽히는지 보려고.</summary>
    private const string Marks = "/:,;.|!'\"-_()[]~*+=<>?ㆍ•∙․‥…';\\";

    private const string Words = "오늘한정구매일기부횟수무료소모회확인임대추가로사용가능시간분초루나취소최대보유수량총성공완료";

    /// <summary>띄어쓰기 · 줄바꿈을 빼고, 넓은 숫자 · 기호(４ ／ ：)를 보통 것으로.</summary>
    internal static string Squash(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c) || c == '⁠') continue;
            sb.Append(c switch
            {
                >= '０' and <= '９' => (char)('0' + (c - '０')),
                '／' => '/',
                '：' => ':',
                '，' => ',',
                _ => c,
            });
        }
        return sb.ToString();
    }

    private static int Parse(string digits) => int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"(?:구매|횟수)[:.;]?(?<n>\d{1,2})/(?<limit>\d{1,2})")]
    private static partial Regex CountPattern();

    [GeneratedRegex(@"횟수[:.;]?(?<n>\d)/2")]
    private static partial Regex RewardPattern();

    [GeneratedRegex(@"^(?:\d{1,3}(?:,\d{3})+|\d+)$")]
    private static partial Regex AmountPattern();

    [GeneratedRegex(@"(?<n>\d{1,3}(?:,\d{3})+|\d+)루나")]
    private static partial Regex LunaPattern();

    [GeneratedRegex(@"(?:(?<d>\d{1,3})일)?(?<h>\d{1,2})시간(?:(?<m>\d{1,2})분)?(?:(?<s>\d{1,2})초)?")]
    private static partial Regex LeftPattern();
}
