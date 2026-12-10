namespace Sxs.Core;

public static class VersionOrder
{
    /// <summary>
    /// <paramref name="version"/> 이 <paramref name="than"/> 보다 새 버전인가.
    /// 숫자 부분(1.2.3)만 본다. 읽을 수 없는 글이면 false.
    /// </summary>
    public static bool IsNewer(string? version, string? than) =>
        Parse(version) is { } a && Parse(than) is { } b && a > b;

    private static Version? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var core = text.Trim().TrimStart('v', 'V');
        var cut = core.IndexOfAny(['-', '+']);       // 1.2.3-dev · 1.2.3+커밋 → 1.2.3
        if (cut >= 0) core = core[..cut];
        return Version.TryParse(core, out var v) ? v : null;
    }
}
