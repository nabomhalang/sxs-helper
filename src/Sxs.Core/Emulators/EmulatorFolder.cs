namespace Sxs.Core.Emulators;

/// <summary>설정 → 에뮬레이터가 깔린 곳. 저절로 찾은 곳을 보여 주고, 못 찾거나 다른 곳이면 사람이 고른다 (윈도우 = 폴더 · 맥 = 앱).</summary>
public static class EmulatorFolder
{
    public static bool IsMac(EmulatorKind kind) => kind is EmulatorKind.MuMuMac or EmulatorKind.BlueStacksMac;

    /// <summary>줄 이름: 「블루스택 폴더」 · 맥은 「블루스택 에어 앱」.</summary>
    public static string Title(EmulatorKind kind) => EmulatorChoice.Name(kind) + (IsMac(kind) ? " 앱" : " 폴더");

    /// <summary>고르는 창의 제목.</summary>
    public static string Ask(EmulatorKind kind) => IsMac(kind)
        ? $"{Korean.Josa(EmulatorChoice.Product(kind), "을", "를")} 골라 주세요"
        : $"{Korean.Josa(EmulatorChoice.Product(kind), "이", "가")} 깔린 폴더를 골라 주세요";

    /// <summary>그 폴더에 있어야 하는 파일 (잘못 골랐을 때 알려 주는 이름).</summary>
    public static string Mark(EmulatorKind kind) => kind switch
    {
        EmulatorKind.MuMu => "MuMuManager.exe",
        EmulatorKind.BlueStacks => "HD-Adb.exe",
        EmulatorKind.Nox => "nox_adb.exe",
        EmulatorKind.MuMuMac or EmulatorKind.BlueStacksMac => "adb",
        _ => "ld.exe",
    };

    /// <summary>못 쓰는 폴더를 골랐을 때.</summary>
    public static string Wrong(EmulatorKind kind) => IsMac(kind)
        ? $"고른 앱은 {Korean.Josa(EmulatorChoice.Product(kind), "이", "가")} 아니에요. 응용 프로그램 폴더에서 다시 골라 주세요."
        : $"고른 폴더에 {Mark(kind)} 가 없어요. {Korean.Josa(EmulatorChoice.Product(kind), "이", "가")} 깔린 폴더를 골라 주세요.";

    /// <summary>사람이 골라 둔 곳 (없으면 빈 글자 = 저절로 찾기).</summary>
    public static string Given(AppSettings settings, EmulatorKind kind) => (kind switch
    {
        EmulatorKind.Ld => settings.LdDir,
        EmulatorKind.MuMu or EmulatorKind.MuMuMac => settings.Emulator.MuMuDir,
        EmulatorKind.BlueStacks or EmulatorKind.BlueStacksMac => settings.Emulator.BlueStacksDir,
        EmulatorKind.Nox => settings.Emulator.NoxDir,
        _ => null,
    })?.Trim() ?? "";

    /// <summary>고른 곳을 적은 설정 (null = 저절로 찾기).</summary>
    public static AppSettings With(AppSettings settings, EmulatorKind kind, string? dir) => kind switch
    {
        EmulatorKind.Ld => settings with { LdDir = string.Equals(dir, AppSettings.DefaultLdDir, StringComparison.OrdinalIgnoreCase) ? null : dir },
        EmulatorKind.MuMu or EmulatorKind.MuMuMac => settings with { Emulator = settings.Emulator with { MuMuDir = dir } },
        EmulatorKind.BlueStacks or EmulatorKind.BlueStacksMac => settings with { Emulator = settings.Emulator with { BlueStacksDir = dir } },
        EmulatorKind.Nox => settings with { Emulator = settings.Emulator with { NoxDir = dir } },
        _ => settings,
    };

    /// <summary>지금 쓰게 되는 곳 (고른 곳 → 저절로 찾은 곳). 못 찾으면 null. 레지스트리 · 프로세스를 보므로 뒤 스레드에서.</summary>
    public static string? Locate(IHost host, EmulatorOptions options)
    {
        switch (options.Kind)
        {
            case EmulatorKind.MuMu:
            {
                var mumu = new MuMuEmulator(host, options);
                string? adb = mumu.FindTools().Adb;
                return adb is null ? null : mumu.FindRoots().FirstOrDefault(r => adb.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase));
            }
            case EmulatorKind.BlueStacks:
                return new BlueStacksEmulator(host, options).FindTools().Root;
            case EmulatorKind.Nox:
                return new NoxEmulator(host, options).FindTools().Bin is { } bin ? Install(bin) : null;
            case EmulatorKind.MuMuMac:
                return new MuMuMacEmulator(host, options).FindTools().App;
            case EmulatorKind.BlueStacksMac:
                return new BlueStacksMacEmulator(host, options).FindTools().App;
            default:
                return host.FileExists(WinPath.Join(options.LdDir, "ld.exe")) ? options.LdDir.TrimEnd('\\') : null;
        }
    }

    /// <summary>사람이 고른 곳 → 쓸 곳. 한 단계 위 · 아래를 골랐어도 맞춰 준다 (「MuMuPlayer-12.0\shell」 · 「C:\LDPlayer」). 아니면 null.</summary>
    public static string? Fix(IHost host, EmulatorKind kind, string picked)
    {
        if (string.IsNullOrWhiteSpace(picked)) return null;
        if (IsMac(kind))
        {
            string app = picked.Trim().TrimEnd('/');
            if (!host.DirectoryExists(app)) return null;
            // 준 앱에서 찾은 것만 (응용 프로그램 폴더의 것으로 넘어가면 잘못 고른 것)
            var options = new EmulatorOptions { Kind = kind, MuMuDir = app, BlueStacksDir = app };
            (string? found, string? adb) = kind == EmulatorKind.MuMuMac
                ? (new MuMuMacEmulator(host, options).FindTools() is var m ? (m.App, m.Adb) : default)
                : (new BlueStacksMacEmulator(host, options).FindTools() is var b ? (b.App, b.Adb) : default);
            return found == app && adb is not null ? app : null;
        }
        string dir = picked.Trim().TrimEnd('\\');
        for (int up = 0; up < 3 && dir.Length > 2; up++, dir = WinPath.Parent(dir))
            if (Has(host, kind, dir)) return dir;
        // 한두 단계 위를 골랐을 때: 아래에서 찾는다
        dir = picked.Trim().TrimEnd('\\');
        foreach (var name in Marks(kind))
            if (host.FindFile(dir, name, 3) is { } file)
                for (string at = WinPath.Parent(file); at.Length >= dir.Length && at.Length > 2; at = WinPath.Parent(at))
                    if (Has(host, kind, at)) return at;
        return null;
    }

    private static string[] Marks(EmulatorKind kind) => kind == EmulatorKind.MuMu ? ["MuMuManager.exe", "mumu-cli.exe"] : [Mark(kind)];

    private static bool Has(IHost host, EmulatorKind kind, string dir)
    {
        bool File(string rest) => host.FileExists(WinPath.Join(dir, rest));
        return kind switch
        {
            // adb.exe 는 다른 프로그램에도 있다 → MuMu 만의 도구가 같이 있어야
            EmulatorKind.MuMu => (File(@"shell\adb.exe") && File(@"shell\MuMuManager.exe"))
                || (File(@"nx_main\adb.exe") && (File(@"nx_main\mumu-cli.exe") || File(@"nx_main\MuMuManager.exe"))),
            EmulatorKind.Nox => File(@"bin\nox_adb.exe"),
            _ => File(Mark(kind)),
        };
    }

    /// <summary>녹스의 bin → 깔린 폴더.</summary>
    private static string Install(string bin) => bin.EndsWith(@"\bin", StringComparison.OrdinalIgnoreCase) ? WinPath.Parent(bin) : bin;
}
