namespace Sxs.Core.Emulators;

/// <summary>도우미가 도는 컴퓨터 (고를 수 있는 에뮬레이터가 다르다).</summary>
public enum HostOs
{
    Windows,
    Mac,
}

/// <summary>설정 화면에서 고른 에뮬레이터 (settings.json 의 emulator). 비어 있으면 그 컴퓨터의 첫 칸 (윈도우 LD · 맥 MuMu).</summary>
public sealed record EmulatorSettings
{
    /// <summary>「ld」 · 「mumu」 · 「bluestacks」 · 「nox」. 맥과 윈도우가 같은 글자를 쓴다 (맥 「mumu」 = MuMu 플레이어 Pro).</summary>
    public string? Kind { get; init; }

    /// <summary>에뮬레이터 안의 몇 번째 창 (0 부터).</summary>
    public int Index { get; init; }

    /// <summary>MuMu 가 깔린 곳 (윈도우: 폴더 · 맥: .app). 비면 찾는다.</summary>
    public string? MuMuDir { get; init; }

    /// <summary>블루스택이 깔린 곳 (윈도우: 폴더 · 맥: .app). 비면 찾는다.</summary>
    public string? BlueStacksDir { get; init; }

    /// <summary>녹스가 깔린 폴더. 비면 찾는다.</summary>
    public string? NoxDir { get; init; }
}

/// <summary>설정 → 에뮬레이터 고르기. 고른 글자 · 이 컴퓨터 → 쓸 에뮬레이터.</summary>
public static class EmulatorChoice
{
    public const string Ld = "ld";
    public const string MuMu = "mumu";
    public const string BlueStacks = "bluestacks";
    public const string Nox = "nox";

    public static HostOs Os => OperatingSystem.IsMacOS() ? HostOs.Mac : HostOs.Windows;

    /// <summary>이 컴퓨터에서 고를 수 있는 것 (앞의 것이 기본). LD · 녹스는 애플 칩 맥에서 도는 판이 없다.</summary>
    public static IReadOnlyList<string> Ids(HostOs os) => os == HostOs.Mac ? [MuMu, BlueStacks] : [Ld, MuMu, BlueStacks, Nox];

    /// <summary>고른 것 (모르는 글자 · 이 컴퓨터에 없는 것이면 기본).</summary>
    public static string Id(AppSettings settings, HostOs os)
    {
        var ids = Ids(os);
        string? kind = settings.Emulator?.Kind?.Trim().ToLowerInvariant();
        return kind is not null && ids.Contains(kind) ? kind : ids[0];
    }

    public static EmulatorKind Kind(string id, HostOs os) => (id, os) switch
    {
        (MuMu, HostOs.Mac) => EmulatorKind.MuMuMac,
        (BlueStacks, HostOs.Mac) => EmulatorKind.BlueStacksMac,
        (MuMu, _) => EmulatorKind.MuMu,
        (BlueStacks, _) => EmulatorKind.BlueStacks,
        (Nox, _) => EmulatorKind.Nox,
        _ => EmulatorKind.Ld,
    };

    public static EmulatorOptions Options(AppSettings settings, HostOs os)
    {
        var e = settings.Emulator ?? new EmulatorSettings();
        return new EmulatorOptions
        {
            Kind = Kind(Id(settings, os), os),
            Index = Math.Max(0, e.Index),
            LdDir = settings.LdDirOrDefault,
            MuMuDir = e.MuMuDir?.Trim() ?? "",
            BlueStacksDir = e.BlueStacksDir?.Trim() ?? "",
            NoxDir = e.NoxDir?.Trim() ?? "",
        };
    }

    /// <summary>창에 보이는 이름 (에뮬레이터의 Name 과 같은 글자).</summary>
    public static string Name(EmulatorKind kind) => kind switch
    {
        EmulatorKind.MuMu => "MuMu 플레이어",
        EmulatorKind.BlueStacks => "블루스택",
        EmulatorKind.MuMuMac => "MuMu 플레이어 Pro",
        EmulatorKind.BlueStacksMac => "블루스택 에어",
        EmulatorKind.Nox => "녹스",
        _ => "LD플레이어",
    };

    public static string Name(AppSettings settings, HostOs os) => Name(Kind(Id(settings, os), os));

    /// <summary>제품 이름 그대로 (왼쪽 판 · 설정 화면): 「LD플레이어 9」 · 「MuMu 플레이어 12」 …</summary>
    public static string Product(EmulatorKind kind) => kind switch
    {
        EmulatorKind.MuMu => "MuMu 플레이어 12",
        EmulatorKind.BlueStacks => "블루스택 5",
        EmulatorKind.MuMuMac => "MuMu 플레이어 Pro",
        EmulatorKind.BlueStacksMac => "블루스택 에어",
        EmulatorKind.Nox => "녹스 앱플레이어",
        _ => "LD플레이어 9",
    };

    /// <summary>설정 화면 에뮬레이터 줄 아래 한 줄: 처음 쓸 때 해 둘 것.</summary>
    public static string Setup(EmulatorKind kind) => kind switch
    {
        EmulatorKind.MuMu => "MuMu 플레이어 12 를 해상도 1600 x 900 (DPI 240) 으로 두고 써요. 깔린 곳은 저절로 찾아요.",
        EmulatorKind.BlueStacks => "블루스택 설정 → 고급에서 「Android 디버그 브리지(ADB)」를 켜고, 해상도는 1600 x 900 (DPI 240) 으로 두고 써요.",
        EmulatorKind.MuMuMac => "MuMu 플레이어 Pro 에서 기기 설정 → 화면 크기를 1600 x 900 (DPI 240) 으로 두고 써요. 앱은 응용 프로그램 폴더에서 찾아요.",
        EmulatorKind.BlueStacksMac => "블루스택 에어 설정 → 고급에서 「Android 디버그 브리지(ADB)」를 켜고, 화면은 1600 x 900 (DPI 240) 으로 두고 써요.",
        EmulatorKind.Nox => "녹스를 해상도 1600 x 900 (DPI 240) 으로 두고 써요. 깔린 곳은 저절로 찾아요.",
        _ => "LD플레이어 9 를 해상도 1600 x 900 (DPI 240) 으로 두고 써요.",
    };
}
