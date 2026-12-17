using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sxs.Core.Emulators;

/// <summary>맥에 따로 깔린 adb (Homebrew · 안드로이드 SDK). 에뮬레이터 앱 안에서 못 찾았을 때만 쓴다.</summary>
public static class MacAdb
{
    public static IReadOnlyList<string> Candidates(IHost host)
    {
        var list = new List<string> { "/opt/homebrew/bin/adb", "/usr/local/bin/adb" };
        if (host.Env("HOME") is { Length: > 0 } home) list.Add(home.TrimEnd('/') + "/Library/Android/sdk/platform-tools/adb");
        return list;
    }

    public static string? Find(IHost host) => Candidates(host).FirstOrDefault(host.FileExists);

    /// <summary>폴더 경로 잇기 (맥 · 리눅스 시험에서 같은 글자).</summary>
    internal static string Join(string dir, string rest) => dir.TrimEnd('/') + "/" + rest;

    /// <summary>앱 자리 후보: 직접 준 것 → /Applications → ~/Applications (있는 것만 · 같은 것은 한 번).</summary>
    internal static IReadOnlyList<string> Apps(IHost host, string given, params string[] names)
    {
        var all = new List<string>();
        if (given.Trim().Length > 0) all.Add(given.Trim().TrimEnd('/'));
        foreach (var name in names) all.Add("/Applications/" + name);
        if (host.Env("HOME") is { Length: > 0 } home)
            foreach (var name in names) all.Add(home.TrimEnd('/') + "/Applications/" + name);
        return all.Distinct(StringComparer.Ordinal).Where(host.DirectoryExists).ToList();
    }
}

/// <summary>MuMu Pro 의 「mumutool info 번호」 답. 앱이 안 켜져 있으면 json 이 안 온다 (Answered = false).</summary>
/// <param name="State">running · starting · stopped · stopping (없으면 null).</param>
public sealed record MuMuMacInfo(bool Answered, int ErrCode, string? State, int? AdbPort)
{
    public static readonly MuMuMacInfo None = new(false, 0, null, null);

    public bool Running => State == "running";

    /// <summary>{"errcode":0,"return":{"adb_port":16384,"state":"running",…}} — 감싸지 않은 꼴도 읽는다.</summary>
    public static MuMuMacInfo Parse(string? output)
    {
        if (string.IsNullOrWhiteSpace(output)) return None;
        int open = output.IndexOf('{');
        if (open < 0) return None;
        try
        {
            using var doc = JsonDocument.Parse(output[open..]);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return None;
            int err = root.TryGetProperty("errcode", out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out int n) ? n : 0;
            var body = root.TryGetProperty("return", out var r) && r.ValueKind == JsonValueKind.Object ? r : root;
            string? state = body.TryGetProperty("state", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            int? port = null;
            if (body.TryGetProperty("adb_port", out var p))
            {
                if (p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int a)) port = a;
                else if (p.ValueKind == JsonValueKind.String && int.TryParse(p.GetString(), out int b)) port = b;
                if (port is <= 0) port = null;
            }
            return new MuMuMacInfo(true, err, state, port);
        }
        catch (JsonException)
        {
            return None;
        }
    }
}

/// <summary>맥 MuMu 에서 찾은 것: 앱 · 안에 든 adb · mumutool.</summary>
public sealed record MuMuMacTools(string? App, string? Adb, string? Tool);

/// <summary>
/// 맥 MuMu 플레이어 Pro (애플 칩 맥만). 앱 안의 adb 로 넘기고, 포트는 mumutool 에 묻는다 (켤 때마다 바뀔 수 있다).
/// mumutool 이 답을 못 하면 흔한 포트를 차례로 붙여 본다.
/// </summary>
public sealed class MuMuMacEmulator(IHost host, EmulatorOptions options) : AdbEmulator(host, options)
{
    /// <summary>mumutool 이 포트를 못 알려 줄 때 붙여 보는 포트 (0번 기기 기본 · 공식 안내 화면에 나온 것).</summary>
    public static readonly IReadOnlyList<int> GuessPorts = [16384, 16416, 26624, 5555];

    public override EmulatorKind Kind => EmulatorKind.MuMuMac;
    public override string Name => "MuMu 플레이어 Pro";

    public MuMuMacTools FindTools()
    {
        foreach (var app in MacAdb.Apps(Host, Options.MuMuDir, "MuMuPlayer Pro.app", "MuMuPlayer.app"))
        {
            string macos = MacAdb.Join(app, "Contents/MacOS");
            string? adb = new[]
            {
                "MuMu Android Device.app/Contents/MacOS/tools/adb",
                "MuMuEmulator.app/Contents/MacOS/tools/adb",
                "tools/adb",
            }.Select(rest => MacAdb.Join(macos, rest)).FirstOrDefault(Host.FileExists) ?? Host.FindFile(macos, "adb", 5);
            string tool = MacAdb.Join(macos, "mumutool");
            return new MuMuMacTools(app, adb, Host.FileExists(tool) ? tool : null);
        }
        return new MuMuMacTools(null, null, null);
    }

    private async Task<MuMuMacInfo> InfoAsync(string? tool, CancellationToken ct) =>
        tool is null ? MuMuMacInfo.None : MuMuMacInfo.Parse(await Host.RunAsync(tool, $"info {Options.Index}", 15000, ct));

    public override async Task<bool?> IsRunningAsync(CancellationToken ct = default)
    {
        var tools = FindTools();
        if (tools.App is null && Options.AdbSerial.Length == 0) return null;
        // mumutool 이 없는 판: 켜짐 여부는 화면을 찍어 봐야 안다
        if (tools.Tool is null) return true;
        var info = await InfoAsync(tools.Tool, ct);
        return info.Answered && info.ErrCode == 0 && info.Running;
    }

    public override async Task<string?> PrepareAsync(CancellationToken ct = default)
    {
        var tools = FindTools();
        string? adb = Options.AdbPath.Length > 0 ? Options.AdbPath : tools.Adb ?? MacAdb.Find(Host);
        if (adb is null || !Host.FileExists(adb))
            return tools.App is null ? "MuMu 플레이어 Pro 를 못 찾았어요 (응용 프로그램 폴더에 깔아 주세요)" : "MuMu 플레이어 Pro 안의 adb 를 못 찾았어요";
        if (Options.AdbSerial.Length > 0)
            return await ConnectAsync(adb, Options.AdbSerial, ct) ? null : $"MuMu 플레이어 Pro 에 연결하지 못했어요 ({Options.AdbSerial})";

        var info = await InfoAsync(tools.Tool, ct);
        if (tools.Tool is not null)
        {
            if (!info.Answered) return "MuMu 플레이어 Pro 가 꺼져 있어요";
            if (info.ErrCode != 0) return $"MuMu 플레이어 Pro 에 {Options.Index}번 기기가 없어요";
            if (!info.Running) return "MuMu 플레이어 Pro 에서 기기를 켜 주세요";
        }
        var ports = info.AdbPort is { } known ? [known] : GuessPorts;
        foreach (int port in ports)
            if (await ConnectAsync(adb, $"127.0.0.1:{port}", ct)) return null;
        return $"MuMu 플레이어 Pro 에 연결하지 못했어요 ({string.Join(" · ", ports)})";
    }
}

/// <summary>맥 블루스택 에어에서 찾은 것: 앱 · 안에 든 hd-adb · 설정 파일.</summary>
public sealed record BlueStacksMacTools(string? App, string? Adb, string? Conf);

/// <summary>
/// 맥 블루스택 에어 (애플 칩 맥만). 앱 안의 hd-adb 로 넘긴다. 설정 파일은 윈도우 판과 같은 꼴(bluestacks.conf)이라 같이 읽는다.
/// 켜진 창은 프로세스 목록(ps)에서 「BlueStacks.app/Contents/MacOS/BlueStacks --instance 이름」 을 찾는다.
/// </summary>
public sealed partial class BlueStacksMacEmulator(IHost host, EmulatorOptions options) : AdbEmulator(host, options)
{
    public const string ConfPath = "/Users/Shared/Library/Application Support/BlueStacks/bluestacks.conf";

    public override EmulatorKind Kind => EmulatorKind.BlueStacksMac;
    public override string Name => "블루스택 에어";

    public BlueStacksMacTools FindTools()
    {
        string? app = MacAdb.Apps(Host, Options.BlueStacksDir, "BlueStacks.app").FirstOrDefault();
        string? adb = app is null ? null : MacAdb.Join(app, "Contents/MacOS/hd-adb");
        if (adb is not null && !Host.FileExists(adb)) adb = null;
        return new BlueStacksMacTools(app, adb, Host.FileExists(ConfPath) ? ConfPath : null);
    }

    /// <summary>ps 의 한 줄마다 (명령줄). 블루스택 본체만 골라 창 이름을 꺼낸다 (이름이 없으면 빈 글자).</summary>
    public static IReadOnlyList<string> ParseInstances(string? ps)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(ps)) return list;
        foreach (var raw in ps.Split('\n'))
        {
            string line = raw.Trim();
            if (!Player().IsMatch(line)) continue;
            list.Add(InstanceName().Match(line) is { Success: true } m ? m.Groups[1].Value : "");
        }
        return list;
    }

    private async Task<IReadOnlyList<string>> RunningInstancesAsync(CancellationToken ct) =>
        ParseInstances(await Host.RunAsync("/bin/ps", "-axww -o command=", 5000, ct));

    public override async Task<bool?> IsRunningAsync(CancellationToken ct = default)
    {
        var tools = FindTools();
        if (tools.App is null && Options.AdbSerial.Length == 0) return null;
        return (await RunningInstancesAsync(ct)).Count > 0;
    }

    public override async Task<string?> PrepareAsync(CancellationToken ct = default)
    {
        var tools = FindTools();
        string? adb = Options.AdbPath.Length > 0 ? Options.AdbPath : tools.Adb ?? MacAdb.Find(Host);
        if (adb is null || !Host.FileExists(adb))
            return tools.App is null ? "블루스택 에어를 못 찾았어요 (응용 프로그램 폴더에 깔아 주세요)" : "블루스택 에어 안의 hd-adb 를 못 찾았어요";
        string serial = Options.AdbSerial;
        if (serial.Length == 0)
        {
            var running = await RunningInstancesAsync(ct);
            if (running.Count == 0) return "블루스택 에어가 꺼져 있어요";
            var conf = tools.Conf is not null && Host.ReadLines(tools.Conf) is { } lines ? BlueStacksConf.Parse(lines) : null;
            if (conf?.AdbOn == false) return "블루스택 에어 설정 → 고급에서 「Android 디버그 브리지(ADB)」를 켜 주세요";
            serial = $"127.0.0.1:{PickPort(conf, running, Options.Index)}";
        }
        return await ConnectAsync(adb, serial, ct)
            ? null
            : $"블루스택 에어에 연결하지 못했어요 ({serial}) · 설정 → 고급의 「Android 디버그 브리지(ADB)」가 켜져 있는지 봐 주세요";
    }

    /// <summary>켜진 창 중 번호째 → 없으면 설정 파일 순서로 번호째 → 없으면 5555 (윈도우 판과 같은 차례).</summary>
    public static int PickPort(BlueStacksConf? conf, IReadOnlyList<string> running, int index)
    {
        if (conf is not { Ports.Count: > 0 }) return 5555;
        var named = running.Where(name => name.Length > 0 && conf.PortOf(name) is not null).ToList();
        if (named.Count > index) return conf.PortOf(named[index])!.Value;
        return conf.Ports.Count > index ? conf.Ports[index].Port : 5555;
    }

    [GeneratedRegex(@"/BlueStacks\.app/Contents/MacOS/BlueStacks(\s|$)")]
    private static partial Regex Player();

    [GeneratedRegex(@"--instance\s+""?([^""\s]+)")]
    private static partial Regex InstanceName();
}
