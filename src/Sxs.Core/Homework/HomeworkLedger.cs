using System.Text;
using System.Text.Json;

namespace Sxs.Core.Homework;

/// <summary>산 것 장부의 한 줄.</summary>
/// <param name="Day">게임 날짜 (매일 reset_hour 에 바뀜 — <see cref="Ledger.GameDay"/>).</param>
/// <param name="Step"><see cref="Ledger.Tap"/> = 사는 단추를 누르기 **직전**에 적음 (누른 것으로 친다) · <see cref="Ledger.Check"/> = 산 뒤 다시 열어 본 횟수.</param>
/// <param name="Done">누르기 전 창의 「n/N」 의 n (Check 면 다시 본 n).</param>
/// <param name="Count">이번에 산 수 (Check 면 0).</param>
/// <param name="Luna">이번에 쓴 루나 (Check 면 0).</param>
public sealed record LedgerEntry(DateOnly Day, DateTime At, string Item, string Step, int Done, int Count, int Luna);

/// <summary>
/// 산 것 장부 = 창의 「n/N」 과 따로 세는 **두 번째 상한**. 값이 같은 구간(60 · 60)에서 n 을 하나 잘못 읽어도
/// 합계 확인을 통과할 수 있어서, 이 앱이 오늘 산 수 + 이번에 살 수 ≤ 고른 횟수 도 같이 본다.
/// </summary>
public interface IHomeworkLedger
{
    /// <summary>적힌 것 전부. 못 읽으면 <see cref="IOException"/> (그러면 사지 않는다).</summary>
    IReadOnlyList<LedgerEntry> Read();

    void Append(LedgerEntry entry);
}

public static class Ledger
{
    public const string Tap = "tap";
    public const string Check = "check";

    /// <summary>게임 날짜: 매일 resetHour 시에 바뀐다 (08시 전이면 어제).</summary>
    public static DateOnly GameDay(DateTime now, int resetHour) => DateOnly.FromDateTime(now.AddHours(-resetHour));

    /// <summary>그날 이 앱이 산 수 (누르기 직전에 적은 것까지).</summary>
    public static int Bought(this IHomeworkLedger ledger, DateOnly day, string item) =>
        ledger.Read().Where(e => e.Day == day && e.Item == item && e.Step == Tap).Sum(e => e.Count);

    /// <summary>그날 이 앱이 그 숙제들에 쓴 루나.</summary>
    public static int Spent(this IHomeworkLedger ledger, DateOnly day, IEnumerable<string> items)
    {
        var set = items.ToHashSet(StringComparer.Ordinal);
        return ledger.Read().Where(e => e.Day == day && set.Contains(e.Item) && e.Step == Tap).Sum(e => e.Luna);
    }
}

/// <summary>메모리에만 두는 장부 (시험 · 열어 보기만 할 때).</summary>
public sealed class MemoryLedger : IHomeworkLedger
{
    public List<LedgerEntry> Entries { get; } = [];

    public IReadOnlyList<LedgerEntry> Read() => Entries;

    public void Append(LedgerEntry entry) => Entries.Add(entry);
}

/// <summary>
/// 파일 장부: 한 줄에 하나씩 JSON (homework.jsonl). 덧붙이기만 한다. 읽다가 이상한 줄이 있으면 IOException — 장부를 못 믿으면 사지 않는다.
/// 이 파일은 사람마다의 기록이라 저장소에 넣지 않는다.
/// </summary>
public sealed class FileLedger(string path) : IHomeworkLedger
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string Path { get; } = path;

    public IReadOnlyList<LedgerEntry> Read()
    {
        if (!File.Exists(Path)) return [];
        var list = new List<LedgerEntry>();
        int line = 0;
        foreach (var text in File.ReadLines(Path, Encoding.UTF8))
        {
            line++;
            if (text.Trim().Length == 0) continue;
            try
            {
                list.Add(JsonSerializer.Deserialize<LedgerEntry>(text, Json) ?? throw new JsonException("빈 줄"));
            }
            catch (JsonException e)
            {
                throw new IOException($"산 것 장부의 {line}번째 줄을 못 읽었어요 ({System.IO.Path.GetFileName(Path)}).", e);
            }
        }
        return list;
    }

    public void Append(LedgerEntry entry)
    {
        if (System.IO.Path.GetDirectoryName(Path) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        using var stream = new FileStream(Path, FileMode.Append, FileAccess.Write, FileShare.Read);
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entry, Json) + "\n");
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }
}
