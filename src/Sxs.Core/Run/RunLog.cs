namespace Sxs.Core.Run;

/// <summary>창이 보여 주는 지금 상태. PowerShell 판의 status.json 자리.</summary>
/// <param name="State">화면 이름 · starting · unknown · claim_confirm · break · stopped.</param>
/// <param name="Screen">던전 흐름 밖이면 화면 지도의 id, 아니면 빈칸.</param>
/// <param name="NextBreak">몇 바퀴째에 쉬는지.</param>
public sealed record RunStatus(
    string State, string Screen, int Cycles, int NextBreak, bool Breaks, DateTime? BreakUntil, DateTime Started, DateTime Updated);

/// <summary>매크로가 남기는 기록과 상태를 받는 쪽 (창 · 파일 · 시험).</summary>
public interface IRunLog
{
    void Line(DateTime at, string message);

    void Status(RunStatus status);
}

/// <summary>기록을 줄 목록으로 모은다. 줄 꼴은 PowerShell 판의 macro.log 와 같다: 「MM-dd HH:mm:ss  말」.</summary>
public sealed class ListRunLog : IRunLog
{
    public List<string> Lines { get; } = [];

    public List<RunStatus> Statuses { get; } = [];

    /// <summary>줄이 생길 때마다 (화면에 바로 적을 때).</summary>
    public Action<string>? OnLine { get; init; }

    public void Line(DateTime at, string message)
    {
        string line = Format(at, message);
        Lines.Add(line);
        OnLine?.Invoke(line);
    }

    public void Status(RunStatus status) => Statuses.Add(status);

    public static string Format(DateTime at, string message) =>
        at.ToString("MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "  " + message;
}
