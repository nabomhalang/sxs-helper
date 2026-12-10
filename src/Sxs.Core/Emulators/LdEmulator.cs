using System.Globalization;

namespace Sxs.Core.Emulators;

/// <summary>ldconsole list2 의 한 줄: 번호,이름,창,창,켜짐(0/1),pid,pid,폭,높이,dpi.</summary>
public sealed record LdInstance(int Index, string Title, bool Running, ScreenSetting? Screen)
{
    public static IReadOnlyList<LdInstance> ParseList(string output)
    {
        var list = new List<LdInstance>();
        foreach (var line in output.Split('\n'))
        {
            var f = line.TrimEnd('\r').Split(',');
            if (f.Length < 5 || !int.TryParse(f[0], NumberStyles.None, CultureInfo.InvariantCulture, out int index)) continue;
            ScreenSetting? screen = null;
            if (f.Length >= 10 && int.TryParse(f[7], out int w) && int.TryParse(f[8], out int h) && int.TryParse(f[9], out int dpi) && w > 0 && h > 0)
                screen = new ScreenSetting(w, h, dpi);
            list.Add(new LdInstance(index, f[1], f[4] == "1", screen));
        }
        return list;
    }
}

/// <summary>LD플레이어 9. 셸 명령은 ld.exe -s 번호 "명령", 켜짐 · 화면 설정은 ldconsole.exe list2.</summary>
public sealed class LdEmulator(IHost host, EmulatorOptions options) : ShellEmulator(host, options)
{
    public override EmulatorKind Kind => EmulatorKind.Ld;
    public override string Name => "LD플레이어";

    public override Task<string?> PrepareAsync(CancellationToken ct = default)
    {
        string exe = WinPath.Join(Options.LdDir, "ld.exe");
        if (!Host.FileExists(exe)) return Task.FromResult<string?>($"ld.exe 를 못 찾았어요: {exe}");
        ShellExe = exe;
        ShellPrefix = $"-s {Options.Index}";
        return Task.FromResult<string?>(null);
    }

    public override async Task<bool?> IsRunningAsync(CancellationToken ct = default)
    {
        var all = await ListAsync(ct);
        if (all is null) return null;
        return all.FirstOrDefault(i => i.Index == Options.Index)?.Running ?? false;
    }

    /// <summary>
    /// LD 에 적어 둔 설정값 (꺼져 있어도 읽힌다). 게임이 화면을 세로로 돌리므로 1600 x 900 으로 적혀 있어도 찍히는 화면은 900 x 1600 이다.
    /// </summary>
    public override async Task<ScreenSetting?> ReadScreenAsync(CancellationToken ct = default) =>
        (await ListAsync(ct))?.FirstOrDefault(i => i.Index == Options.Index)?.Screen;

    private async Task<IReadOnlyList<LdInstance>?> ListAsync(CancellationToken ct)
    {
        string console = WinPath.Join(Options.LdDir, "ldconsole.exe");
        if (!Host.FileExists(console)) return null;
        return LdInstance.ParseList(await Host.RunAsync(console, "list2", 10000, ct) ?? "");
    }
}
