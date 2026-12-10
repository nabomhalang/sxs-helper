using System.Globalization;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Cli;

/// <summary>
/// PowerShell 판이 저장 화면에서 낸 값(정답지 · tools/parity/dump-golden.ps1)과 이 코드가 내는 값을 한 줄씩 맞춰 본다.
/// 정답지 줄:
///   F 파일 폭x높이
///   D 이름 그림 x,y 평균색차이          (Matcher.Diff)
///   Y 이름 그림 x y0,y1 문턱 찾은y       (Matcher.FindY)
///   C 범위 색 tol step min 덩어리들      (Matcher.Clusters)
///   LB 칸                               (Marks.LobbyBox)
///   H 차이 네 개 · TB 칸들               (Marks.ThumbSlots · ThumbBoxes)
/// --data 를 주면 화면 자료(data/*.toml)로 만든 화면 표와 판정도 본다:
///   TABLE 던전/난이도/옵션 + 그 아래 P · LISTAREA · DS · COMBO · TARGET · ROW · STEP   (GameData.Table · ScreenTable.NextStep)
///   S 던전/옵션 화면 dy=밀린양 tapbox=누를칸                                    (ScreenTable.Find · TapBox — 난이도는 어려움)
///   K 던전:난이도                                                              (ScreenTable.FindCombo)
///   ATLAS · ROUTE 화면 지도의 화면 · 길                                         (Atlas.Describe — data/atlas)
///   A 화면                                                                     (Atlas.Find)
/// </summary>
internal static class Parity
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static int Run(Args args)
    {
        string golden = args.Need("golden"), shots = args.Need("shots");
        string? dataDir = args.Get("data");
        string refs = args.Get("refs") ?? dataDir ?? throw new ArgumentException("--refs 나 --data 가 필요해요.");
        int show = args.Int("show", 10);
        var data = dataDir is null ? null : GameData.Load(dataDir);
        // 화면 표: 정답지의 TABLE 줄을 만날 때마다 같은 것을 여기서도 만들어 아래 줄들과 차례로 맞춘다
        var tables = new Dictionary<string, ScreenTable>(StringComparer.Ordinal);
        var expect = new Queue<string>();
        // 화면 지도: 정답지에 ATLAS 줄이 있으면 data/atlas 를 읽어 같은 줄들을 만든다
        Atlas? atlas = null;
        Queue<string>? atlasExpect = null;

        var templates = new Dictionary<string, Picture>(StringComparer.Ordinal);
        Picture Template(string rel)
        {
            if (!templates.TryGetValue(rel, out var picture))
                templates[rel] = picture = Picture.Load(Path.Combine(refs, rel.Replace('/', Path.DirectorySeparatorChar)));
            return picture;
        }

        var total = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var wrong = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var skipped = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int inexact = 0, shown = 0, ties = 0;
        var damaged = new List<string>();
        bool skipFrame = false;
        Picture? frame = null;
        string file = "";

        foreach (var raw in File.ReadLines(golden))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#') continue;
            var w = line.Split(' ');
            string kind = w[0];
            string? problem;
            if (kind == "F") skipFrame = false;
            else if (skipFrame) continue;
            if (data is null && kind is "TABLE" or "P" or "LISTAREA" or "DS" or "COMBO" or "TARGET" or "ROW" or "STEP" or "S" or "K" or "ATLAS" or "ROUTE" or "A")
            {
                skipped[kind] = skipped.GetValueOrDefault(kind) + 1;
                continue;
            }
            try
            {
            switch (kind)
            {
                case "TABLE":
                {
                    problem = expect.Count == 0 ? null : $"앞 표에 여기만 있는 줄 {expect.Count}개 (첫 줄: {expect.Peek()})";
                    var id = w[1].Split('/');
                    var table = data!.Table(id[0], id[1], id[2] == "-" ? [] : [id[2]]);
                    if (id[1] == "hard") tables[$"{id[0]}/{id[2]}"] = table;
                    expect = new Queue<string>(table.Describe());
                    file = w[1];
                    break;
                }
                case "P" or "LISTAREA" or "DS" or "COMBO" or "TARGET" or "ROW" or "STEP":
                {
                    string got = expect.Count > 0 ? expect.Dequeue() : "(줄 없음)";
                    problem = got == line ? null : got;
                    break;
                }
                case "ATLAS" or "ROUTE":
                {
                    if (atlasExpect is null)
                    {
                        atlas = Atlas.Load(Path.Combine(dataDir!, "atlas"));
                        atlasExpect = new Queue<string>(atlas.Describe());
                    }
                    string got = atlasExpect.Count > 0 ? atlasExpect.Dequeue() : "(줄 없음)";
                    problem = got == line ? null : got;
                    break;
                }
                case "A":
                {
                    if (atlas is null) throw new FormatException("정답지에 ATLAS 줄보다 먼저 나온 A 줄이 있어요.");
                    string got = $"A {atlas.Find(Need(frame))?.Id ?? "-"}";
                    problem = got == line ? null : got;
                    break;
                }
                case "S":
                {
                    var table = tables[w[1]];
                    string got = table.Find(Need(frame)) is { } found
                        ? $"S {w[1]} {found.Row.Name} dy={found.Dy} tapbox={table.TapBox(found)}"
                        : $"S {w[1]} - dy=0 tapbox=";
                    problem = got == line ? null : got;
                    break;
                }
                case "K":
                {
                    var combo = tables.Values.First().FindCombo(Need(frame));
                    string got = combo is null ? "K -" : $"K {combo.Dungeon}:{combo.Difficulty}";
                    problem = got == line ? null : got;
                    break;
                }
                case "F":
                    if (expect.Count > 0) throw new FormatException($"정답지의 화면 표가 여기 것보다 짧아요 (여기만 있는 첫 줄: {expect.Peek()}).");
                    if (atlasExpect is { Count: > 0 }) throw new FormatException($"정답지의 화면 지도가 여기 것보다 짧아요 (여기만 있는 첫 줄: {atlasExpect.Peek()}).");
                    file = w[1];
                    try
                    {
                        frame = Picture.Load(Path.Combine(shots, file.Replace('/', Path.DirectorySeparatorChar)));
                    }
                    catch (InvalidDataException)
                    {
                        // 끝이 잘린 화면: 옛 판은 읽었지만 여기서는 「못 찍은 화면」 으로 친다 → 이 화면의 줄은 안 본다
                        damaged.Add(file);
                        skipFrame = true;
                        continue;
                    }
                    problem = $"{frame.Width}x{frame.Height}" == w[2] ? null : $"크기 {frame.Width}x{frame.Height}";
                    break;
                case "D":
                {
                    var tpl = Template(w[2]);
                    var at = Ints(w[3]);
                    problem = SameDiff(Need(frame), tpl, at[0], at[1], w[4], ref inexact);
                    break;
                }
                case "Y":
                {
                    var tpl = Template(w[2]);
                    var range = Ints(w[4]);
                    int y = Matcher.FindY(Need(frame), tpl, int.Parse(w[3], Inv), range[0], range[1], double.Parse(w[5], Inv));
                    problem = y == int.Parse(w[6], Inv) ? null : $"y {y}";
                    break;
                }
                case "C":
                {
                    var box = Ints(w[1]);
                    var color = Ints(w[2]);
                    var mine = Matcher.Clusters(Need(frame), new Area(box[0], box[1], box[2], box[3]), color[0], color[1], color[2],
                        int.Parse(w[3], Inv), int.Parse(w[4], Inv), int.Parse(w[5], Inv));
                    // 높이가 같은 덩어리의 순서는 옛 판에서 정해져 있지 않다 → 순서를 맞춘 뒤 비교
                    string Sorted(IEnumerable<string> cells) => string.Join(';', cells.Where(c => c.Length > 0)
                        .Select(c => Ints(c.Replace(':', ','))).OrderBy(c => c[1]).ThenBy(c => c[0]).ThenBy(c => c[2]).Select(c => $"{c[0]}:{c[1]}:{c[2]}"));
                    string got = Sorted(mine.Select(c => $"{c.X}:{c.Y}:{c.Cells}")), want = Sorted((w.Length > 6 ? w[6] : "").Split(';'));
                    problem = got == want ? null : got;
                    break;
                }
                case "LB":
                {
                    string got = Marks.LobbyBox(Need(frame))?.ToString() ?? "", want = w.Length > 1 ? w[1] : "";
                    problem = got == want ? null : got;
                    if (problem is not null && got.Length > 0 && want.Length > 0)
                    {
                        // 맨 위 줄에 칸이 둘 이상이면 옛 판은 그중 아무거나 골랐다 → 옛 판이 고른 것이 맨 위 줄의 다른 칸이면 다른 것으로 안 센다
                        var cells = Marks.LobbyCells(frame!);
                        var box = Ints(want);
                        if (cells.Any(c => c.Y == cells[0].Y && c.X == box[0] + 28 && c.Y == box[1] + 28)) { ties++; problem = null; }
                    }
                    break;
                }
                case "H":
                {
                    var thumb = Template("ref/thumb_off.png");
                    problem = null;
                    for (int i = 0; i < Marks.ThumbSlots.Length && problem is null; i++)
                        problem = SameDiff(Need(frame), thumb, Marks.ThumbSlots[i].X, Marks.ThumbSlots[i].Y, w[1 + i], ref inexact);
                    break;
                }
                case "TB":
                {
                    string got = string.Join(';', Marks.ThumbBoxes(Need(frame), Template("ref/thumb_off.png")));
                    problem = got == (w.Length > 1 ? w[1] : "") ? null : got;
                    break;
                }
                default:
                    skipped[kind] = skipped.GetValueOrDefault(kind) + 1;
                    continue;
            }
            }
            catch (Exception e) when (e is not FormatException)
            {
                throw new InvalidOperationException($"{file} 의 「{line}」 을 보다가 멈췄어요: {e.GetType().Name} {e.Message}", e);
            }
            total[kind] = total.GetValueOrDefault(kind) + 1;
            if (problem is null) continue;
            wrong[kind] = wrong.GetValueOrDefault(kind) + 1;
            if (shown++ < show) Console.WriteLine($"다름 {file}: 정답지 「{line}」 · 여기 「{problem}」");
        }

        foreach (var (kind, n) in total) Console.WriteLine($"{kind,-3} {n,6}줄 · 다름 {wrong.GetValueOrDefault(kind)}");
        if (skipped.Count > 0) Console.WriteLine("안 본 줄: " + string.Join(" · ", skipped.Select(p => $"{p.Key} {p.Value}")));
        Console.WriteLine($"숫자 꼴만 다른 것(합은 같음): {inexact}");
        Console.WriteLine($"잘려서 안 읽은 화면 {damaged.Count}" + (damaged.Count > 0 ? ": " + string.Join(" · ", damaged) : ""));
        Console.WriteLine($"로비 칸: 맨 위 줄에 칸이 여럿이라 옛 판과 다른 칸을 고른 화면 {ties} (둘 다 맨 위 줄)");
        int bad = wrong.Values.Sum();
        Console.WriteLine(bad == 0 ? "같음" : $"다름 {bad}줄");
        return bad == 0 ? 0 : 1;
    }

    private static Picture Need(Picture? frame) => frame ?? throw new FormatException("정답지에 F 줄보다 먼저 나온 줄이 있어요.");

    private static int[] Ints(string text) => text.Split(',').Select(v => int.Parse(v, Inv)).ToArray();

    /// <summary>
    /// 평균 색 차이가 정답지와 같은가. 색 차이의 합(정수)으로 비교한다 — 옛 .NET 과 새 .NET 이 소수를 글자로 적는 법이 달라서.
    /// 같으면 null, 다르면 여기서 나온 값.
    /// </summary>
    private static string? SameDiff(Picture frame, Picture tpl, int x, int y, string goldenText, ref int inexact)
    {
        double golden = double.Parse(goldenText, Inv);
        long sum = Matcher.DiffSum(frame, tpl, x, y);
        double mine = Matcher.Diff(frame, tpl, x, y);
        if (sum < 0) return golden == Matcher.OutOfBounds ? null : "화면 밖";
        long count = (long)tpl.Width * 3 * tpl.Height;
        if ((long)Math.Round(golden * count) != sum) return mine.ToString("G17", Inv);
        if (golden != mine) inexact++;
        return null;
    }
}
