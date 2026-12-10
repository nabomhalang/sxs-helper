using System.Globalization;
using Sxs.Core.People;
using Sxs.Core.Vision;

namespace Sxs.Cli;

/// <summary>
/// sxs-cli names: PowerShell 판이 저장 화면에서 찾은 「내 칸 · 이름 줄 · 이름 그림」 (tools/parity/dump-names.ps1 의 정답지)과
/// 이 코드가 찾는 것을 한 줄씩 맞춰 본다.
/// </summary>
internal static class NamesParity
{
    public static int Run(Args a)
    {
        string shots = a.Need("shots");
        int show = a.Int("show", 10);
        var counts = new SortedDictionary<string, (int Same, int Diff)>(StringComparer.Ordinal);
        var skipped = new List<string>();
        var shown = new List<string>();
        string rel = "";
        Picture? frame = null;
        var now = new NameSig?[4];
        var before = new NameSig?[4];
        bool beforeKnown = false;       // 바로 앞 화면을 이 코드도 읽었나 (잘린 그림 다음 장은 「앞 화면과 견주기」 를 못 한다)
        int notCompared = 0;

        void Count(string kind, bool same, string detail)
        {
            var c = counts.GetValueOrDefault(kind);
            counts[kind] = same ? (c.Same + 1, c.Diff) : (c.Same, c.Diff + 1);
            if (!same && shown.Count < show) shown.Add($"{rel}: {detail}");
        }

        foreach (var line in File.ReadLines(a.Need("golden")))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split(' ');
            switch (parts[0])
            {
                case "F":
                    rel = parts[1];
                    beforeKnown = frame is not null;
                    Array.Copy(now, before, 4);
                    Array.Clear(now);
                    try
                    {
                        frame = Picture.Load(Path.Combine(shots, rel.Replace('/', Path.DirectorySeparatorChar)));
                        Count("F", $"{frame.Width}x{frame.Height}" == parts[2], $"크기 {parts[2]} → {frame.Width}x{frame.Height}");
                    }
                    catch (InvalidDataException)
                    {
                        frame = null;       // 끝이 잘린 그림: 이 코드는 읽지 않는다
                        skipped.Add(rel);
                    }
                    break;
                case "N" when frame is not null:
                {
                    int k = int.Parse(parts[1], CultureInfo.InvariantCulture);
                    var band = NameReader.FindBand(frame, NameReader.Slots[k]);
                    now[k] = band is { } found ? NameReader.Sig(frame, found) : null;
                    string mine = $"N {k} yellow={NameReader.CountYellow(frame, NameReader.Slots[k])} " +
                                  $"band={(band is { } b ? $"{b.X},{b.Y},{b.W},{b.H}" : "-")} sig={now[k]?.Fingerprint() ?? "-"}";
                    Count("N", mine == line, $"{line} → {mine}");
                    break;
                }
                case "M" when frame is not null:
                {
                    var read = NameReader.Read(frame);
                    string mine = $"M me={read.Me} others={string.Join(';', read.Others.Select(o => $"{o.Slot}:{o.Sig?.Fingerprint() ?? "-"}"))}";
                    Count("M", mine == line, $"{line} → {mine}");
                    break;
                }
                case "SAME" when frame is not null:
                {
                    int k = int.Parse(parts[1], CultureInfo.InvariantCulture);
                    if (parts[2] == "prev" && !beforeKnown)
                    {
                        notCompared++;
                        break;
                    }
                    var other = parts[2] == "prev" ? before[k] : now[k + 1];
                    double mine = NameReader.Same(now[k], other);
                    double theirs = double.Parse(parts[3], CultureInfo.InvariantCulture);
                    Count("SAME", Math.Abs(mine - theirs) <= 1e-12, $"{line} → {mine.ToString("R", CultureInfo.InvariantCulture)}");
                    break;
                }
            }
        }

        int diff = 0;
        foreach (var (kind, c) in counts)
        {
            Console.WriteLine($"{kind,-5} 같음 {c.Same,6}  다름 {c.Diff,4}");
            diff += c.Diff;
        }
        if (skipped.Count > 0) Console.WriteLine($"읽지 않은 화면 (끝이 잘린 그림) {skipped.Count}장: {string.Join(", ", skipped)}");
        if (notCompared > 0) Console.WriteLine($"  그 다음 장의 「앞 화면과 같은 사람인가」 {notCompared}줄은 견주지 않음");
        foreach (var s in shown) Console.WriteLine("  " + s);
        Console.WriteLine(diff == 0 ? "같음" : $"다름 {diff}줄");
        return diff == 0 ? 0 : 1;
    }
}
