using System.Globalization;

namespace Sxs.Core;

public static class VersionOrder
{
    /// <summary>
    /// <paramref name="version"/> 이 <paramref name="than"/> 보다 새 버전인가. 읽을 수 없는 글이면 false.
    /// 숫자 부분(1.2.3)이 같으면 시험판 번호까지 본다: -dev · -beta.2 &lt; -beta.10 &lt; 꼬리 없음(정식).
    /// </summary>
    public static bool IsNewer(string? version, string? than) =>
        Parse(version) is { } a && Parse(than) is { } b && (a.Core > b.Core || (a.Core == b.Core && a.Tail > b.Tail));

    private static (Version Core, int Tail)? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string full = text.Trim().TrimStart('v', 'V').Split('+')[0];       // 1.2.3+커밋 → 1.2.3
        int cut = full.IndexOf('-', StringComparison.Ordinal);
        if (!Version.TryParse(cut < 0 ? full : full[..cut], out var core)) return null;
        return (core, cut < 0 ? int.MaxValue : Number(full[(cut + 1)..]));
    }

    /// <summary>beta.3 → 3 · 번호가 없는 꼬리(dev)는 가장 작음.</summary>
    private static int Number(string tail)
    {
        int dot = tail.LastIndexOf('.');
        return dot >= 0 && int.TryParse(tail.AsSpan(dot + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : -1;
    }
}
