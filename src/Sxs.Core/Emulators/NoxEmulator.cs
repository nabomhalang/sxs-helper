using System.Globalization;
using System.Text.RegularExpressions;

namespace Sxs.Core.Emulators;

/// <summary>녹스에서 찾은 것: bin 폴더(Nox.exe 가 있는 곳) · nox_adb.exe.</summary>
public sealed record NoxTools(string? Bin, string? Adb);

/// <summary>
/// 녹스 앱플레이어 (윈도우). 함께 깔린 nox_adb.exe 로 넘긴다.
/// 주소는 창마다 있는 설정 파일(bin\BignoxVMS\이름\이름.vbox)의 5555 넘김에서 읽는다 —
///   &lt;Forwarding name="port2" proto="1" hostip="127.0.0.1" hostport="62001" guestport="5555"/&gt;
/// 첫 창의 이름은 nox, 더 만든 창은 Nox_1 · Nox_2 … (명령줄에 -clone:Nox_1).
/// </summary>
public sealed partial class NoxEmulator(IHost host, EmulatorOptions options) : AdbEmulator(host, options)
{
    private const string FirstName = "nox";

    private static readonly string[] UninstallKeys =
    [
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
    ];

    public override EmulatorKind Kind => EmulatorKind.Nox;
    public override string Name => "녹스";

    /// <summary>bin 폴더와 nox_adb.exe. 직접 준 폴더 → 켜진 녹스 → 프로그램 제거 목록 → 흔한 기본 폴더 순.</summary>
    public NoxTools FindTools()
    {
        foreach (var bin in Bins())
        {
            string adb = WinPath.Join(bin, "nox_adb.exe");
            if (Host.FileExists(adb)) return new NoxTools(bin.TrimEnd('\\'), adb);
        }
        return new NoxTools(null, null);
    }

    private IEnumerable<string> Bins()
    {
        // 고른 폴더가 설치 폴더든 그 안의 bin 이든
        IEnumerable<string> Around(string dir) => dir.Length == 0 ? [] : [WinPath.Join(dir, "bin"), dir];

        foreach (var bin in Around(Options.NoxDir)) yield return bin;
        foreach (var line in Host.CommandLines("Nox.exe"))
            if (ExePath().Match(line) is { Success: true } m) yield return WinPath.Parent(m.Groups[1].Value);
        foreach (var key in UninstallKeys)
            foreach (var name in new[] { "Nox", "Nox64" })
            {
                string child = key + "\\" + name;
                if (Host.RegistryValue(child, "InstallLocation") is { Length: > 0 } location)
                    foreach (var bin in Around(location)) yield return bin;
                if (Host.RegistryValue(child, "UninstallString") is not { Length: > 0 } uninstall) continue;
                // 지우는 프로그램은 bin 안이거나 그 아래 폴더다 → 위로 세 단계까지 본다
                string dir = WinPath.Parent(ExePath().Match(uninstall) is { Success: true } u ? u.Groups[1].Value : uninstall.Trim('"'));
                for (int up = 0; up < 3 && dir.Length > 0; up++, dir = WinPath.Parent(dir))
                    foreach (var bin in Around(dir)) yield return bin;
            }
        foreach (var programs in new[] { Host.Env("ProgramFiles(x86)"), Host.Env("ProgramFiles"), @"D:\Program Files (x86)", @"D:\Program Files", Host.Env("APPDATA") })
        {
            if (string.IsNullOrEmpty(programs)) continue;
            yield return WinPath.Join(programs, @"Nox\bin");
            yield return WinPath.Join(programs, @"Nox64\bin");
        }
    }

    /// <summary>켜진 녹스 창의 이름들 (명령줄을 못 읽은 창은 빈 글자).</summary>
    private List<string> RunningNames() => Host.CommandLines("Nox.exe").Select(InstanceOf).ToList();

    /// <summary>명령줄 → 창 이름. -clone 이 없으면 첫 창.</summary>
    public static string InstanceOf(string commandLine) =>
        commandLine.Length == 0 ? "" : Clone().Match(commandLine) is { Success: true } m ? m.Groups[1].Value : FirstName;

    /// <summary>설정 파일에서 안드로이드 5555 로 이어지는 컴퓨터 쪽 포트 (없으면 null).</summary>
    public static int? PortFrom(IEnumerable<string>? lines)
    {
        foreach (var line in lines ?? [])
            foreach (Match f in Forwarding().Matches(line))
            {
                if (GuestPort().Match(f.Value) is not { Success: true } guest || guest.Groups[1].Value != "5555") continue;
                if (HostPort().Match(f.Value) is { Success: true } h
                    && int.TryParse(h.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int port) && port is > 0 and < 65536) return port;
            }
        return null;
    }

    /// <summary>붙여 볼 포트들: 그 창 설정 파일에 적힌 것 하나 → 못 읽으면 녹스가 흔히 쓰는 것.</summary>
    private IReadOnlyList<int> Ports(string bin)
    {
        var running = RunningNames();
        var names = new List<string>();
        if (running.Count > Options.Index && running[Options.Index].Length > 0) names.Add(running[Options.Index]);
        names.Add(Options.Index == 0 ? FirstName : $"Nox_{Options.Index}");
        string vms = WinPath.Join(bin, "BignoxVMS");
        foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string file = WinPath.Join(vms, $@"{name}\{name}.vbox");
            if (!Host.FileExists(file)) continue;
            if (PortFrom(Host.ReadLines(file)) is { } port) return [port];
        }
        return Options.Index == 0 ? [62001, 59865] : [62024 + Options.Index];
    }

    public override Task<bool?> IsRunningAsync(CancellationToken ct = default) =>
        Task.FromResult<bool?>(FindTools().Adb is null && Options.AdbSerial.Length == 0 ? null : Host.CommandLines("Nox.exe").Count > 0);

    public override async Task<string?> PrepareAsync(CancellationToken ct = default)
    {
        var tools = FindTools();
        string? adb = Options.AdbPath.Length > 0 ? Options.AdbPath : tools.Adb;
        if (adb is null || !Host.FileExists(adb)) return "녹스의 nox_adb.exe 를 못 찾았어요 (녹스를 켠 채로 다시 해 주세요)";
        if (Options.AdbSerial.Length > 0)
            return await ConnectAsync(adb, Options.AdbSerial, ct) ? null : $"녹스에 연결하지 못했어요 ({Options.AdbSerial})";
        int count = Host.CommandLines("Nox.exe").Count;
        if (count == 0) return "녹스가 꺼져 있어요";
        if (count <= Options.Index) return $"녹스 {Options.Index}번 창이 꺼져 있어요";
        var ports = tools.Bin is null ? [62001] : Ports(tools.Bin);
        foreach (int port in ports)
            if (await ConnectAsync(adb, $"127.0.0.1:{port}", ct)) return null;
        return $"녹스에 연결하지 못했어요 ({string.Join(" · ", ports)})";
    }

    [GeneratedRegex(@"^\s*""?([A-Za-z]:\\[^""]*?\.exe)""?", RegexOptions.IgnoreCase)]
    private static partial Regex ExePath();

    [GeneratedRegex(@"-clone:""?([A-Za-z0-9_]+)", RegexOptions.IgnoreCase)]
    private static partial Regex Clone();

    [GeneratedRegex("<Forwarding\\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Forwarding();

    [GeneratedRegex("\\bguestport=\"(\\d+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex GuestPort();

    [GeneratedRegex("\\bhostport=\"(\\d+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex HostPort();
}
