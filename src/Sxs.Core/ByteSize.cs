using System.Globalization;

namespace Sxs.Core;

public static class ByteSize
{
    /// <summary>내려받는 크기를 사람이 읽는 꼴로 (예: 3.2 MB).</summary>
    public static string Format(long bytes)
    {
        if (bytes < 0) bytes = 0;
        if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return kb.ToString(kb < 10 ? "0.#" : "0", CultureInfo.InvariantCulture) + " KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return mb.ToString(mb < 100 ? "0.#" : "0", CultureInfo.InvariantCulture) + " MB";
        return (mb / 1024.0).ToString("0.##", CultureInfo.InvariantCulture) + " GB";
    }
}
