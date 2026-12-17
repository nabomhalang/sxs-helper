using System.Text.RegularExpressions;

namespace Sxs.Core.Updates;

/// <summary>릴리스에 붙인 마크다운을 알림 창에 보일 줄글로 바꾼다 (제목 · 목록 표시를 걷어 내고 링크는 글만 남김).</summary>
public static partial class ReleaseNotes
{
    public static IReadOnlyList<string> ToLines(string? markdown)
    {
        var lines = new List<string>();
        if (string.IsNullOrWhiteSpace(markdown)) return lines;
        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith('#')) line = line.TrimStart('#').Trim();
            else if (line.StartsWith("- ") || line.StartsWith("* ")) line = "· " + line[2..].Trim();
            line = Link().Replace(line, "$1").Replace("**", "").Replace("`", "");
            if (line.Length > 0) lines.Add(line);
        }
        return lines;
    }

    [GeneratedRegex(@"\[([^\]]*)\]\([^)\s]*\)")]
    private static partial Regex Link();
}
