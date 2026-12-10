using System.Text;

namespace Sxs.Core.People;

/// <summary>적어 둔 이름과 읽은 글자가 같은 사람인지. PowerShell 판의 ConvertTo-NameKey · Test-NameMatch.</summary>
public static class NameMatch
{
    // 빈칸 · 따옴표 · 문장 부호는 빼고 견준다
    private const string Dropped = "\'\"`.,:;|·“”‘’";

    /// <summary>견줄 때 쓰는 꼴: 빈칸 · 따옴표 · 문장 부호를 빼고 소문자로.</summary>
    public static string Key(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var key = new StringBuilder(text.Length);
        foreach (char c in text)
            if (!char.IsWhiteSpace(c) && !Dropped.Contains(c)) key.Append(c);
        return key.ToString().ToLowerInvariant();
    }

    /// <summary>두 글자열 사이 편집 거리 (한 글자 바꾸기 · 넣기 · 빼기 = 1).</summary>
    public static int EditDistance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
            }
        return d[a.Length, b.Length];
    }

    /// <summary>
    /// 적은 이름(want)과 읽은 글자(read)가 같은 사람인가. 글자 읽기가 한두 글자 틀리는 만큼은 봐준다:
    /// 세 글자 넘는 이름은 군더더기 두 글자까지 · 한 글자 틀림까지, 여섯 글자 넘으면 두 글자 틀림까지.
    /// 두 글자 이름은 남의 이름 속에 들어 있기 쉬워서 똑같을 때만.
    /// </summary>
    public static bool IsSame(string? want, string? read)
    {
        string a = Key(want), b = Key(read);
        if (a.Length == 0 || b.Length == 0) return false;
        if (a == b) return true;
        if (a.Length >= 3 && b.Length <= a.Length + 2 && b.Contains(a, StringComparison.Ordinal)) return true;
        int distance = EditDistance(a, b);
        if (a.Length >= 3 && distance <= 1) return true;
        if (a.Length >= 6 && distance <= 2) return true;
        return false;
    }
}
