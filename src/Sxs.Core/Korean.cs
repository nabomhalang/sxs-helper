namespace Sxs.Core;

/// <summary>한국어 글 다듬기.</summary>
public static class Korean
{
    /// <summary>
    /// 낱말 뒤에 조사를 붙인다: 받침이 있으면 withFinal(을 · 이 · 은), 없으면 without(를 · 가 · 는).
    /// 한글로 끝나지 않는 낱말은 받침이 없는 것으로 본다.
    /// </summary>
    public static string Josa(string word, string withFinal, string without)
    {
        if (string.IsNullOrEmpty(word)) return without;
        int c = word[^1];
        return c is >= 0xAC00 and <= 0xD7A3 && (c - 0xAC00) % 28 != 0 ? word + withFinal : word + without;
    }
}
