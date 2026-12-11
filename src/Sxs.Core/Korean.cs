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

    /// <summary>낱말 잇기 (U+2060 · 안 보이는 글자).</summary>
    public const char WordJoiner = '\u2060';

    /// <summary>
    /// 한글 줄바꿈: 창(WPF)은 한글을 글자마다 끊어서 「…눌러 주 / 세요」 처럼 낱말 가운데에서 줄이 넘어간다.
    /// 낱말 안 글자 사이에 낱말 잇기를 끼워서 띄어쓰기에서만 끊기게 한다 (한글이 낀 자리에만 — 긴 영어 경로는 그대로 끊긴다).
    /// 이미 끼워져 있으면 다시 끼우지 않는다.
    /// </summary>
    public static string KeepWords(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string plain = Plain(text);
        var sb = new System.Text.StringBuilder(plain.Length * 2);
        for (int i = 0; i < plain.Length; i++)
        {
            char c = plain[i];
            if (i > 0)
            {
                char p = plain[i - 1];
                if (!char.IsWhiteSpace(p) && !char.IsWhiteSpace(c) && (IsHangul(p) || IsHangul(c))) sb.Append(WordJoiner);
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>낱말 잇기를 걷어 낸 글 (도움말 · 다시 읽어 쓸 때).</summary>
    public static string Plain(string text) => string.IsNullOrEmpty(text) ? "" : text.Replace(WordJoiner.ToString(), "", StringComparison.Ordinal);

    private static bool IsHangul(char c) => c is >= '\uAC00' and <= '\uD7A3';
}
