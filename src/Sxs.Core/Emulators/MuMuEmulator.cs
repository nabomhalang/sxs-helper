using System.Text.Json;

namespace Sxs.Core.Emulators;

/// <summary>MuMu 에서 찾은 도구: adb.exe 와 명령줄 도구(MuMuManager.exe · mumu-cli.exe).</summary>
public sealed record MuMuTools(string? Root, string? Adb, string? Cli);

/// <summary>MuMu 명령줄 도구의 「info -v 번호」 답에서 쓰는 것.</summary>
public sealed record MuMuInfo(bool? Started, int? AdbPort, string? AdbHost)
{
    /// <summary>json 이 아니면 null.</summary>
    public static MuMuInfo? Parse(string? output)
    {
        if (string.IsNullOrWhiteSpace(output)) return null;
        try
        {
            using var doc = JsonDocument.Parse(output);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            bool? started = root.TryGetProperty("is_android_started", out var s)
                ? s.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null }
                : null;
            int? port = null;
            if (root.TryGetProperty("adb_port", out var p))
            {
                if (p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int n)) port = n;
                else if (p.ValueKind == JsonValueKind.String && int.TryParse(p.GetString(), out int m)) port = m;
                if (port is <= 0) port = null;
            }
            string? host = root.TryGetProperty("adb_host_ip", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() : null;
            return new MuMuInfo(started, port, string.IsNullOrEmpty(host) ? null : host);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>MuMu 플레이어 12. 함께 깔린 adb.exe 로 넘긴다 (0번 창 = 127.0.0.1:16384, 1번 = 16416 …).</summary>
public sealed class MuMuEmulator(IHost host, EmulatorOptions options) : AdbEmulator(host, options)
{
    private static readonly string[] UninstallKeys =
    [
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
    ];

    public override EmulatorKind Kind => EmulatorKind.MuMu;
    public override string Name => "MuMu 플레이어";

    /// <summary>설치 폴더 후보: 직접 준 폴더 → 프로그램 제거 목록 → 흔한 기본 폴더 (있는 것만 · 같은 것은 한 번).</summary>
    public IReadOnlyList<string> FindRoots()
    {
        var roots = new List<string>();
        if (Options.MuMuDir.Length > 0) roots.Add(Options.MuMuDir);
        foreach (var key in UninstallKeys)
            foreach (var entry in Host.RegistryChildren(key))
            {
                if (!entry.TryGetValue("DisplayName", out var shown) || !shown.Contains("MuMu", StringComparison.OrdinalIgnoreCase)) continue;
                if (entry.TryGetValue("InstallLocation", out var location) && location.Length > 0) roots.Add(location);
                if (entry.TryGetValue("UninstallString", out var uninstall) && uninstall.Trim().Length > 0)
                {
                    string u = uninstall.Trim();
                    int close = u.StartsWith('"') ? u.IndexOf('"', 1) : -1;
                    u = close > 0 ? u[1..close] : u.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[0].Trim('"');
                    roots.Add(WinPath.Parent(u));
                }
            }
        foreach (var programs in new[] { Host.Env("ProgramFiles"), Host.Env("ProgramFiles(x86)"), @"D:\Program Files" })
        {
            if (string.IsNullOrEmpty(programs)) continue;
            foreach (var name in new[] { @"Netease\MuMuPlayer-12.0", @"Netease\MuMu Player 12", @"Netease\MuMuPlayer" }) roots.Add(WinPath.Join(programs, name));
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return roots.Where(r => r.Length > 0).Select(r => r.TrimEnd('\\')).Where(r => seen.Add(r) && Host.DirectoryExists(r)).ToList();
    }

    /// <summary>adb.exe 와 명령줄 도구. 판마다 들어 있는 폴더가 달라서 몇 곳을 본다.</summary>
    public MuMuTools FindTools()
    {
        var roots = FindRoots();
        if (roots.Count == 0) return new MuMuTools(null, null, null);
        string? adb = FirstIn(roots, @"shell\adb.exe", @"nx_main\adb.exe", "adb.exe");
        string? cli = FirstIn(roots, @"shell\MuMuManager.exe", @"nx_main\mumu-cli.exe", @"nx_main\MuMuManager.exe", "MuMuManager.exe", "mumu-cli.exe");
        adb ??= roots.Select(r => Host.FindFile(r, "adb.exe", 3)).FirstOrDefault(found => found is not null);
        return new MuMuTools(roots[0], adb, cli);
    }

    private string? FirstIn(IReadOnlyList<string> roots, params string[] names)
    {
        foreach (var root in roots)
            foreach (var name in names)
            {
                string path = WinPath.Join(root, name);
                if (Host.FileExists(path)) return path;
            }
        return null;
    }

    private async Task<MuMuInfo?> InfoAsync(string? cli, CancellationToken ct) =>
        cli is null ? null : MuMuInfo.Parse(await Host.RunAsync(cli, $"info -v {Options.Index}", 15000, ct));

    public override async Task<bool?> IsRunningAsync(CancellationToken ct = default)
    {
        var tools = FindTools();
        if (tools.Adb is null) return null;
        var info = await InfoAsync(tools.Cli, ct);
        // 명령줄 도구가 없는 판: 켜짐 여부는 화면을 찍어 봐야 안다
        return info?.Started ?? true;
    }

    public override async Task<string?> PrepareAsync(CancellationToken ct = default)
    {
        var tools = FindTools();
        string? adb = Options.AdbPath.Length > 0 ? Options.AdbPath : tools.Adb;
        if (adb is null || !Host.FileExists(adb)) return "MuMu 플레이어의 adb.exe 를 못 찾았어요 (MuMu 설치 폴더를 알려 주세요)";
        string serial = Options.AdbSerial;
        if (serial.Length == 0)
        {
            string ip = "127.0.0.1";
            int port = 16384 + 32 * Options.Index;      // MuMu 12 기본 주소 (0번 16384, 1번 16416 …)
            if (await InfoAsync(tools.Cli, ct) is { } info)
            {
                if (info.Started == false) return "MuMu 플레이어가 꺼져 있어요";
                port = info.AdbPort ?? port;
                ip = info.AdbHost ?? ip;
            }
            serial = $"{ip}:{port}";
        }
        return await ConnectAsync(adb, serial, ct) ? null : $"MuMu 플레이어에 연결하지 못했어요 ({serial})";
    }
}
