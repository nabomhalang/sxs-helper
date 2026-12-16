using Sxs.Core.Vision;

namespace Sxs.Core.Emulators;

public enum EmulatorKind
{
    /// <summary>LD플레이어 9: ld.exe 로 안드로이드 셸 명령을 넘긴다 (ADB 디버깅을 안 켜도 됨).</summary>
    Ld,
    /// <summary>MuMu 플레이어 12: 함께 깔린 adb.exe (0번 창 = 127.0.0.1:16384, 1번 = 16416 …).</summary>
    MuMu,
    /// <summary>블루스택 5: 함께 깔린 HD-Adb.exe. 블루스택 설정 → 고급 → Android 디버그 브리지(ADB) 를 켜야 한다.</summary>
    BlueStacks,
    /// <summary>맥 MuMu 플레이어 Pro: 앱 안의 adb · mumutool 로 포트를 묻는다 (애플 칩 맥만).</summary>
    MuMuMac,
    /// <summary>맥 블루스택 에어: 앱 안의 hd-adb. 설정 → 고급 → Android 디버그 브리지(ADB) 를 켜야 한다 (애플 칩 맥만).</summary>
    BlueStacksMac,
    /// <summary>녹스 앱플레이어: 함께 깔린 nox_adb.exe. 주소는 창마다 있는 .vbox 파일에서 (보통 127.0.0.1:62001).</summary>
    Nox,
}

/// <summary>어느 에뮬레이터의 몇 번째 창을 쓸지. 폴더 · adb 는 비워 두면 찾는다.</summary>
public sealed record EmulatorOptions
{
    public EmulatorKind Kind { get; init; } = EmulatorKind.Ld;
    public int Index { get; init; }
    public string LdDir { get; init; } = @"C:\LDPlayer\LDPlayer9";
    public string MuMuDir { get; init; } = "";
    public string BlueStacksDir { get; init; } = "";
    public string NoxDir { get; init; } = "";
    public string AdbPath { get; init; } = "";
    public string AdbSerial { get; init; } = "";
}

/// <summary>에뮬레이터 화면 설정 (폭 · 높이 · dpi).</summary>
public sealed record ScreenSetting(int Width, int Height, int Dpi);

/// <summary>화면 한 번 찍은 것. 못 찍었으면 Picture 가 없고 Problem 에 까닭.</summary>
/// <param name="Png">받은 그대로의 PNG (화면을 파일로 남길 때).</param>
public sealed record Shot(Picture? Picture, byte[]? Png, string Problem)
{
    public bool Ok => Picture is not null;
}

/// <summary>에뮬레이터 하나: 찍기 · 누르기 · 키 · 화면 설정 읽기. PowerShell 판의 lib/emu.ps1 자리.</summary>
public interface IEmulator
{
    EmulatorKind Kind { get; }

    /// <summary>창에 보이는 이름.</summary>
    string Name { get; }

    /// <summary>준비 (도구 찾기 · adb 연결). 문제가 있으면 사람이 읽을 말, 없으면 null. 다른 일을 부르기 전에 먼저.</summary>
    Task<string?> PrepareAsync(CancellationToken ct = default);

    /// <summary>켜져 있나: true · false · null (모름 — 도구를 못 찾음).</summary>
    Task<bool?> IsRunningAsync(CancellationToken ct = default);

    /// <summary>안드로이드 셸 명령 하나. 한 번에 하나만 나간다. 시간이 넘으면 null.</summary>
    Task<string?> ShellAsync(string command, int timeoutMs = 20000, CancellationToken ct = default);

    /// <summary>
    /// 화면 찍기. 받은 그림이 끝까지 오지 않았으면(잘림) 바로 한 번 더 찍고, 그래도 안 되면 못 찍은 것으로 친다
    /// — 부르는 쪽의 「연달아 못 찍으면 멈추기」 에는 한 번으로 센다.
    /// </summary>
    Task<Shot> CaptureAsync(CancellationToken ct = default);

    /// <summary>누르기: (x, y) 에서 (x2, y2) 로 durationMs 동안 — 손가락이 살짝 밀리며 눌리는 꼴. 명령이 나갔으면 true.</summary>
    Task<bool> PressAsync(int x, int y, int x2, int y2, int durationMs, CancellationToken ct = default);

    /// <summary>안드로이드 키 (4 = 뒤로).</summary>
    Task<bool> KeyAsync(int key, CancellationToken ct = default);

    /// <summary>화면 설정 읽기. 못 읽으면 null.</summary>
    Task<ScreenSetting?> ReadScreenAsync(CancellationToken ct = default);
}

/// <summary>고른 종류에 맞는 에뮬레이터를 만든다.</summary>
public static class EmulatorFactory
{
    public static IEmulator Create(EmulatorOptions options, IHost host) => options.Kind switch
    {
        EmulatorKind.MuMu => new MuMuEmulator(host, options),
        EmulatorKind.BlueStacks => new BlueStacksEmulator(host, options),
        EmulatorKind.MuMuMac => new MuMuMacEmulator(host, options),
        EmulatorKind.BlueStacksMac => new BlueStacksMacEmulator(host, options),
        EmulatorKind.Nox => new NoxEmulator(host, options),
        _ => new LdEmulator(host, options),
    };
}
