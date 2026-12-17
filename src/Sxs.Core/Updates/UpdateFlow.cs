namespace Sxs.Core.Updates;

/// <summary>새 버전 하나에 대한 안내.</summary>
/// <param name="Version">새 버전 (예: 0.3.0)</param>
/// <param name="Notes">릴리스에 붙인 바뀐 점 (마크다운)</param>
/// <param name="DownloadBytes">내려받을 크기</param>
public sealed record UpdateOffer(string Version, string Notes, long DownloadBytes);

/// <summary>실제로 확인 · 내려받기 · 바꿔 끼우기를 하는 쪽 (앱에서는 Velopack).</summary>
public interface IUpdater
{
    /// <summary>설치된 앱이라 업데이트할 수 있는가. 개발 빌드는 false.</summary>
    bool CanUpdate { get; }

    string CurrentVersion { get; }

    /// <summary>받아서 바꿔 끼우는 것까지 스스로 할 수 있나. false 면 창이 받는 곳만 열어 준다 (맥에서 앱 폴더에 쓸 수 없을 때).</summary>
    bool CanReplace => true;

    /// <summary>새 버전이 없으면 null.</summary>
    Task<UpdateOffer?> CheckAsync(CancellationToken ct);

    /// <param name="progress">0 ~ 100. 다른 스레드에서 불릴 수 있다.</param>
    Task DownloadAsync(Action<int> progress, CancellationToken ct);

    /// <summary>내려받은 것으로 바꿔 끼우고 앱을 다시 켠다. 부르면 곧 앱이 꺼진다.</summary>
    void ApplyAndRestart();
}

public enum UpdatePhase
{
    /// <summary>아직 확인 안 함</summary>
    Idle,
    /// <summary>개발 빌드라 업데이트가 없음</summary>
    Unavailable,
    Checking,
    UpToDate,
    /// <summary>확인하다 실패 (인터넷 등). 알림 창은 안 띄움</summary>
    CheckFailed,
    /// <summary>새 버전이 있음. 받을지 기다리는 중</summary>
    Offer,
    Downloading,
    /// <summary>내려받다 실패</summary>
    DownloadFailed,
    /// <summary>다 받았는데 앱이 바쁨(매크로가 도는 중). 한가해지면 바꿔 끼움</summary>
    Waiting,
    /// <summary>바꿔 끼우고 다시 켜는 중</summary>
    Applying,
}

/// <summary>
/// 업데이트 알림의 흐름. 화면은 이 상태만 보고 그린다.
/// 규칙: 받으라고 누르기 전에는 아무것도 내려받지 않는다 · 앱이 바쁠 때는 바꿔 끼우지 않는다.
/// </summary>
public sealed class UpdateFlow(IUpdater updater)
{
    private CancellationTokenSource? _download;

    public UpdatePhase Phase { get; private set; } = UpdatePhase.Idle;
    public UpdateOffer? Offer { get; private set; }
    public int Percent { get; private set; }

    /// <summary>실패했을 때 사람에게 보일 까닭 (없으면 null).</summary>
    public string? Error { get; private set; }

    /// <summary>알림 창이 떠 있어야 하는가.</summary>
    public bool SheetOpen { get; private set; }

    public string CurrentVersion => updater.CurrentVersion;

    public bool CanReplace => updater.CanReplace;

    /// <summary>앱이 바쁜가 (매크로가 도는 중). 바쁘면 바꿔 끼우기를 미룬다.</summary>
    public Func<bool> IsBusy { get; set; } = () => false;

    /// <summary>상태가 바뀔 때마다. 내려받는 중에는 다른 스레드에서 불릴 수 있다.</summary>
    public event Action? Changed;

    /// <summary>새 버전 확인. <paramref name="manual"/> = 사람이 버튼을 눌러서.</summary>
    public async Task CheckAsync(bool manual, CancellationToken ct = default)
    {
        if (Phase is UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Waiting or UpdatePhase.Applying) return;
        if (Phase is UpdatePhase.Offer or UpdatePhase.DownloadFailed)
        {
            // 이미 알고 있는 새 버전이 있다. 사람이 눌렀으면 알림 창만 다시 연다
            if (manual) Reopen();
            return;
        }
        if (!updater.CanUpdate) { Set(UpdatePhase.Unavailable); return; }

        Error = null;
        Set(UpdatePhase.Checking);
        try
        {
            var offer = await updater.CheckAsync(ct);
            if (offer is null) { Set(UpdatePhase.UpToDate); return; }
            Offer = offer;
            SheetOpen = true;
            Set(UpdatePhase.Offer);
        }
        catch (OperationCanceledException)
        {
            Set(UpdatePhase.Idle);
        }
        catch (Exception e)
        {
            Error = e.Message;
            Set(UpdatePhase.CheckFailed);
        }
    }

    /// <summary>「지금 업데이트」 (또는 실패 뒤 「다시 시도」).</summary>
    public async Task AcceptAsync()
    {
        if (Offer is null || Phase is not (UpdatePhase.Offer or UpdatePhase.DownloadFailed)) return;

        Error = null;
        Percent = 0;
        SheetOpen = true;
        _download = new CancellationTokenSource();
        Set(UpdatePhase.Downloading);
        try
        {
            await updater.DownloadAsync(OnProgress, _download.Token);
        }
        catch (OperationCanceledException)
        {
            Set(UpdatePhase.Offer);
            return;
        }
        catch (Exception e)
        {
            Error = e.Message;
            Set(UpdatePhase.DownloadFailed);
            return;
        }
        finally
        {
            _download.Dispose();
            _download = null;
        }

        Percent = 100;
        if (IsBusy()) { Set(UpdatePhase.Waiting); return; }
        Apply();
    }

    /// <summary>내려받기 취소.</summary>
    public void Cancel()
    {
        if (Phase == UpdatePhase.Downloading) _download?.Cancel();
    }

    /// <summary>「나중에」 · 「닫기」. 새 버전이 있다는 것은 그대로 기억한다.</summary>
    public void Later()
    {
        if (Phase is UpdatePhase.Downloading or UpdatePhase.Applying) return;
        if (!SheetOpen) return;
        SheetOpen = false;
        Changed?.Invoke();
    }

    /// <summary>닫아 둔 알림 창을 다시 연다.</summary>
    public void Reopen()
    {
        if (SheetOpen) return;
        if (Phase is not (UpdatePhase.Offer or UpdatePhase.DownloadFailed or UpdatePhase.Waiting)) return;
        SheetOpen = true;
        Changed?.Invoke();
    }

    /// <summary>앱이 한가해졌다고 알린다. 받아 둔 업데이트가 있으면 이때 바꿔 끼운다.</summary>
    public void NotifyIdle()
    {
        if (Phase == UpdatePhase.Waiting && !IsBusy()) Apply();
    }

    private void Apply()
    {
        Set(UpdatePhase.Applying);
        try
        {
            updater.ApplyAndRestart();
        }
        catch (Exception e)
        {
            Error = e.Message;
            Set(UpdatePhase.DownloadFailed);
        }
    }

    private void OnProgress(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        if (percent == Percent) return;
        Percent = percent;
        Changed?.Invoke();
    }

    private void Set(UpdatePhase phase)
    {
        Phase = phase;
        Changed?.Invoke();
    }
}
