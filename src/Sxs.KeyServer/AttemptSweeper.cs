namespace Sxs.KeyServer;

/// <summary>
/// 오래된 거절 기록(sxs_attempts)을 하루 한 번 지운다 — 관리 화면은 최근 <see cref="KeyDesk.AttemptsShown"/> 만 보이므로
/// <see cref="KeepFor"/> 보다 오래된 것은 쓸 데가 없다. 켜자마자 한 번 · 그 뒤로 하루마다.
/// </summary>
public sealed class AttemptSweeper(IKeyStore store, TimeProvider time, ILogger<AttemptSweeper> log) : BackgroundService
{
    /// <summary>이만큼 지난 거절 기록은 지운다.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1), time);
        do
        {
            try
            {
                int gone = await store.TrimAttemptsAsync(time.GetUtcNow() - KeepFor, stoppingToken);
                if (gone > 0) log.LogInformation("오래된 거절 기록 {Count}줄을 지웠어요", gone);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogWarning(e, "오래된 거절 기록을 지우지 못했어요 (내일 다시 해요)");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
