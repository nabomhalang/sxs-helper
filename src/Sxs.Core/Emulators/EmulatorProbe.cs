using Sxs.Core.Vision;

namespace Sxs.Core.Emulators;

public enum ProbeResult
{
    /// <summary>화면까지 찍었다.</summary>
    Ok,
    /// <summary>다른 프로그램(매크로)이 에뮬레이터를 쓰고 있어서 아무것도 하지 않았다.</summary>
    Busy,
    /// <summary>에뮬레이터를 못 찾았거나 꺼져 있다.</summary>
    NotReady,
    /// <summary>화면을 못 찍었다.</summary>
    NoCapture,
}

/// <summary>점검 결과: 사람이 읽을 줄들과 찍은 화면 (못 찍었으면 없음).</summary>
public sealed record ProbeReport(ProbeResult Result, IReadOnlyList<string> Lines, Shot? Shot);

/// <summary>
/// 읽기만 하는 점검: 에뮬레이터를 찾고 · 켜져 있는지 보고 · 화면 설정을 읽고 · 한 장 찍는다. **누르지 않는다.**
/// 잠금을 먼저 잡고, 못 잡으면 (매크로가 도는 중) 에뮬레이터에 아무 명령도 보내지 않는다.
/// </summary>
public static class EmulatorProbe
{
    /// <param name="takeLock">잠금 잡기 (못 잡으면 null). 보통 <see cref="EmulatorLock.TryTake"/>.</param>
    /// <param name="describe">찍은 화면을 보고 덧붙일 줄들 (화면 이름 따위).</param>
    public static async Task<ProbeReport> RunAsync(
        IEmulator emulator, Func<IDisposable?> takeLock, Func<Picture, IEnumerable<string>>? describe = null, CancellationToken ct = default)
    {
        var lines = new List<string>();
        using var held = takeLock();
        if (held is null)
        {
            lines.Add($"다른 프로그램(매크로)이 {emulator.Name}에 명령을 보내는 중이에요. 아무것도 하지 않았어요.");
            return new ProbeReport(ProbeResult.Busy, lines, null);
        }

        if (await emulator.PrepareAsync(ct) is { } problem)
        {
            lines.Add(problem);
            return new ProbeReport(ProbeResult.NotReady, lines, null);
        }

        bool? running = await emulator.IsRunningAsync(ct);
        lines.Add(running switch
        {
            true => $"{emulator.Name}: 켜져 있어요",
            false => $"{emulator.Name}: 꺼져 있어요",
            null => $"{emulator.Name}: 켜져 있는지 알 수 없어요 (확인하는 도구를 못 찾음) — 찍어 볼게요",
        });
        if (running == false) return new ProbeReport(ProbeResult.NotReady, lines, null);

        lines.Add(await emulator.ReadScreenAsync(ct) is { } setting
            ? $"화면 설정: {setting.Width} x {setting.Height} · {setting.Dpi} dpi"
            : "화면 설정: 못 읽었어요");

        var shot = await emulator.CaptureAsync(ct);
        if (shot.Picture is not { } picture)
        {
            lines.Add($"화면 찍기: 실패 — {shot.Problem}");
            return new ProbeReport(ProbeResult.NoCapture, lines, shot);
        }
        lines.Add($"화면 찍기: {picture.Width} x {picture.Height}" + (shot.Png is { } png ? $" ({png.Length / 1024} KB)" : ""));
        if (picture.Width != ExpectedWidth || picture.Height != ExpectedHeight)
            lines.Add($"  찍힌 화면이 {ExpectedWidth} x {ExpectedHeight} 이 아니에요 — 이 크기가 아니면 화면을 알아보지 못해요");
        if (describe is not null) lines.AddRange(describe(picture));
        return new ProbeReport(ProbeResult.Ok, lines, shot);
    }

    /// <summary>화면 자료(기준 그림 · 누를 자리)가 맞춰져 있는 크기.</summary>
    public const int ExpectedWidth = 900;
    public const int ExpectedHeight = 1600;
}
