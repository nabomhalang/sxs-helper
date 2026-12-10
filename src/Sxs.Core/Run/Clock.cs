namespace Sxs.Core.Run;

/// <summary>지금 몇 시인지 · 기다리기. 시험과 재생에서는 실제로 기다리지 않는 시계로 바꾼다.</summary>
public interface IClock
{
    DateTime Now { get; }

    Task Delay(int milliseconds, CancellationToken ct = default);
}

/// <summary>진짜 시계.</summary>
public sealed class SystemClock : IClock
{
    public DateTime Now => DateTime.Now;

    public Task Delay(int milliseconds, CancellationToken ct = default) =>
        milliseconds <= 0 ? Task.CompletedTask : Task.Delay(milliseconds, ct);
}

/// <summary>가짜 시계: 기다리면 시각만 그만큼 간다 (재생 시험이 몇 분씩 걸리지 않게).</summary>
public sealed class VirtualClock(DateTime start) : IClock
{
    public DateTime Now { get; private set; } = start;

    /// <summary>지금까지 기다린 시간들 (시험에서 들여다본다).</summary>
    public List<int> Delays { get; } = [];

    public Task Delay(int milliseconds, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        Advance(milliseconds);
        Delays.Add(milliseconds);
        return Task.CompletedTask;
    }

    public void Advance(int milliseconds)
    {
        if (milliseconds > 0) Now = Now.AddMilliseconds(milliseconds);
    }
}
