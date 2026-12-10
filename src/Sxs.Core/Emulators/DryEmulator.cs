namespace Sxs.Core.Emulators;

/// <summary>
/// 보기만 하는 에뮬레이터: 찍기 · 화면 설정 읽기는 진짜에게 넘기고, **누르기 · 키 · 셸 명령은 보내지 않고** 기록에 「(누르지 않음)」 으로만 남긴다.
/// 실제 화면에서 매크로가 무엇을 누르려 하는지 미리 볼 때 쓴다.
/// </summary>
public sealed class DryEmulator(IEmulator real, Action<string> say) : IEmulator
{
    public EmulatorKind Kind => real.Kind;

    public string Name => real.Name;

    /// <summary>보내지 않은 명령 수.</summary>
    public int Held { get; private set; }

    public Task<string?> PrepareAsync(CancellationToken ct = default) => real.PrepareAsync(ct);

    public Task<bool?> IsRunningAsync(CancellationToken ct = default) => real.IsRunningAsync(ct);

    public Task<ScreenSetting?> ReadScreenAsync(CancellationToken ct = default) => real.ReadScreenAsync(ct);

    public Task<Shot> CaptureAsync(CancellationToken ct = default) => real.CaptureAsync(ct);

    public Task<string?> ShellAsync(string command, int timeoutMs = 20000, CancellationToken ct = default)
    {
        Held++;
        say($"  (누르지 않음) {command}");
        return Task.FromResult<string?>("");
    }

    public async Task<bool> PressAsync(int x, int y, int x2, int y2, int durationMs, CancellationToken ct = default) =>
        await ShellAsync($"input swipe {x} {y} {x2} {y2} {durationMs}", ct: ct) is not null;

    public async Task<bool> KeyAsync(int key, CancellationToken ct = default) =>
        await ShellAsync($"input keyevent {key}", ct: ct) is not null;
}
