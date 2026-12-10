using System.Text.RegularExpressions;

namespace Sxs.Core.Emulators;

/// <summary>블루스택에서 찾은 것: 설치 폴더 · HD-Adb.exe · 설정 파일(bluestacks.conf).</summary>
public sealed record BlueStacksTools(string? Root, string? Adb, string? Conf);

/// <summary>
/// bluestacks.conf 에서 읽은 것: ADB 켜짐 여부와 창(인스턴스)마다 adb 포트 (파일에 나온 순서).
///   bst.enable_adb_access="1"
///   bst.instance.Pie64.adb_port="5555"                ← 정해 둔 포트
///   bst.instance.Tiramisu64.status.adb_port="5556"    ← 지금 실제로 열린 포트 — 있으면 이쪽을 쓴다 (정해 둔 것과 다를 때가 있다)
/// </summary>
public sealed partial record BlueStacksConf(bool? AdbOn, IReadOnlyList<(string Name, int Port)> Ports)
{
    public static BlueStacksConf Parse(IEnumerable<string> lines)
    {
        bool? adbOn = null;
        // 창 이름은 대소문자를 가리지 않는다 (PowerShell 판의 표가 그랬다)
        var order = new List<string>();
        var set = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var live = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            if (AdbAccess().Match(line) is { Success: true } a)
            {
                adbOn = a.Groups[1].Value == "1";
                continue;
            }
            if (AdbPort().Match(line) is not { Success: true } m) continue;
            string name = m.Groups[1].Value;
            if (!order.Contains(name, StringComparer.OrdinalIgnoreCase)) order.Add(name);
            if (!int.TryParse(m.Groups[3].Value, out int port) || port <= 0) continue;
            if (m.Groups[2].Success) live[name] = port;
            else set[name] = port;
        }
        var ports = new List<(string, int)>();
        foreach (var name in order)
            if (live.TryGetValue(name, out int now)) ports.Add((name, now));
            else if (set.TryGetValue(name, out int fixedPort)) ports.Add((name, fixedPort));
        return new BlueStacksConf(adbOn, ports);
    }

    public int? PortOf(string name) =>
        Ports.Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Select(p => (int?)p.Port).FirstOrDefault();

    [GeneratedRegex(@"^\s*bst\.enable_adb_access\s*=\s*""?(\d)""?")]
    private static partial Regex AdbAccess();

    [GeneratedRegex(@"^\s*bst\.instance\.([^.]+)\.(status\.)?adb_port\s*=\s*""?(\d+)""?")]
    private static partial Regex AdbPort();
}

/// <summary>블루스택 5. 함께 깔린 HD-Adb.exe 로 넘긴다. 주소는 bluestacks.conf 에서 (켤 때마다 바뀔 수 있어서 매번 읽는다).</summary>
public sealed partial class BlueStacksEmulator(IHost host, EmulatorOptions options) : AdbEmulator(host, options)
{
    public override EmulatorKind Kind => EmulatorKind.BlueStacks;
    public override string Name => "블루스택";

    /// <summary>설치 폴더(HD-Adb.exe)와 설정 파일. 직접 준 폴더 → 레지스트리 → 흔한 기본 폴더 순.</summary>
    public BlueStacksTools FindTools()
    {
        var roots = new List<string?>();
        var data = new List<string?>();
        if (Options.BlueStacksDir.Length > 0) roots.Add(Options.BlueStacksDir);
        foreach (var key in new[] { @"HKLM\SOFTWARE\BlueStacks_nxt", @"HKLM\SOFTWARE\WOW6432Node\BlueStacks_nxt" })
        {
            roots.Add(Host.RegistryValue(key, "InstallDir"));
            data.Add(Host.RegistryValue(key, "UserDefinedDir"));
        }
        foreach (var programs in new[] { Host.Env("ProgramFiles"), Host.Env("ProgramFiles(x86)"), @"D:\Program Files" })
            if (!string.IsNullOrEmpty(programs)) roots.Add(WinPath.Join(programs, "BlueStacks_nxt"));
        if (Host.Env("ProgramData") is { Length: > 0 } programData) data.Add(WinPath.Join(programData, "BlueStacks_nxt"));

        string? root = null, adb = null, conf = null;
        foreach (var r in roots)
        {
            if (string.IsNullOrEmpty(r)) continue;
            string candidate = WinPath.Join(r, "HD-Adb.exe");
            if (!Host.FileExists(candidate)) continue;
            root = r.TrimEnd('\\');
            adb = candidate;
            break;
        }
        if (root is not null) data.Add(root);
        foreach (var d in data)
        {
            if (string.IsNullOrEmpty(d)) continue;
            string candidate = WinPath.Join(d, "bluestacks.conf");
            if (!Host.FileExists(candidate)) continue;
            conf = candidate;
            break;
        }
        return new BlueStacksTools(root, adb, conf);
    }

    /// <summary>지금 켜져 있는 블루스택 창 이름들 (HD-Player.exe --instance 이름). 이름을 못 읽은 창은 빈 글자.</summary>
    public IReadOnlyList<string> RunningInstances() =>
        Host.CommandLines("HD-Player.exe").Select(line => InstanceName().Match(line) is { Success: true } m ? m.Groups[1].Value : "").ToList();

    /// <summary>쓸 adb 주소: 켜진 창 중 번호째 → 없으면 설정 파일 순서로 번호째 → 없으면 127.0.0.1:5555.</summary>
    public string PickSerial(BlueStacksConf? conf)
    {
        int port = 5555;
        if (conf is { Ports.Count: > 0 })
        {
            var running = RunningInstances().Where(name => name.Length > 0 && conf.PortOf(name) is not null).ToList();
            if (running.Count > Options.Index) port = conf.PortOf(running[Options.Index])!.Value;
            else if (conf.Ports.Count > Options.Index) port = conf.Ports[Options.Index].Port;
        }
        return $"127.0.0.1:{port}";
    }

    private BlueStacksConf? ReadConf(string? path) =>
        path is not null && Host.ReadLines(path) is { } lines ? BlueStacksConf.Parse(lines) : null;

    public override Task<bool?> IsRunningAsync(CancellationToken ct = default) =>
        Task.FromResult<bool?>(FindTools().Adb is null ? null : RunningInstances().Count > 0);

    public override async Task<string?> PrepareAsync(CancellationToken ct = default)
    {
        var tools = FindTools();
        string? adb = Options.AdbPath.Length > 0 ? Options.AdbPath : tools.Adb;
        if (adb is null || !Host.FileExists(adb)) return "블루스택의 HD-Adb.exe 를 못 찾았어요 (블루스택 설치 폴더를 알려 주세요)";
        string serial = Options.AdbSerial;
        if (serial.Length == 0)
        {
            var conf = ReadConf(tools.Conf);
            if (RunningInstances().Count == 0) return "블루스택이 꺼져 있어요";
            if (conf?.AdbOn == false) return "블루스택 설정 → 고급에서 「Android 디버그 브리지(ADB)」를 켜 주세요";
            serial = PickSerial(conf);
        }
        return await ConnectAsync(adb, serial, ct)
            ? null
            : $"블루스택에 연결하지 못했어요 ({serial}) · 설정 → 고급의 「Android 디버그 브리지(ADB)」가 켜져 있는지 봐 주세요";
    }

    [GeneratedRegex(@"--instance\s+""?([^""\s]+)")]
    private static partial Regex InstanceName();
}
