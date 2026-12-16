using Sxs.Core.Emulators;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Cli;

/// <summary>sxs-cli probe: 실제 에뮬레이터를 읽기만 하며 점검한다 (누르지 않는다).</summary>
internal static class Probe
{
    /// <summary>「--emulator ld|mumu|bluestacks|nox --index 0 …」 → 어느 에뮬레이터의 몇 번째 창인지.</summary>
    public static EmulatorOptions EmulatorFrom(Args a)
    {
        var options = new EmulatorOptions
        {
            Kind = (a.Get("emulator") ?? "ld") switch
            {
                "ld" => EmulatorKind.Ld,
                "mumu" => EmulatorKind.MuMu,
                "bluestacks" => EmulatorKind.BlueStacks,
                "nox" => EmulatorKind.Nox,
                var other => throw new ArgumentException($"--emulator 는 ld · mumu · bluestacks · nox 중 하나예요 (받은 것: {other})"),
            },
            Index = a.Int("index", 0),
            MuMuDir = a.Get("mumu-dir") ?? "",
            BlueStacksDir = a.Get("bluestacks-dir") ?? "",
            NoxDir = a.Get("nox-dir") ?? "",
            AdbPath = a.Get("adb") ?? "",
            AdbSerial = a.Get("serial") ?? "",
        };
        if (a.Get("ld-dir") is { } ldDir) options = options with { LdDir = ldDir };
        return options;
    }

    public static int Run(Args a)
    {
        var options = EmulatorFrom(a);
        Func<Picture, IEnumerable<string>>? describe = null;
        if (a.Get("data") is { } dataDir)
        {
            // 자료는 에뮬레이터를 건드리기 전에 읽는다 (자료가 잘못됐으면 아무것도 안 하고 끝나게)
            var data = GameData.Load(dataDir);
            var table = data.Table(a.Get("dungeon") ?? data.Dungeons[0].Id, a.Get("difficulty") ?? "hard", a.Get("opt") is { } opt ? [opt] : []);
            var atlas = Atlas.Load(Path.Combine(dataDir, "atlas"));
            describe = frame => Describe(frame, table, atlas);
        }

        var emulator = EmulatorFactory.Create(options, new SystemHost());
        var report = EmulatorProbe.RunAsync(emulator, () => EmulatorLock.TryTake(options), describe).GetAwaiter().GetResult();
        foreach (var line in report.Lines) Console.WriteLine(line);
        if (report.Shot?.Png is { } png && a.Get("save") is { } save)
        {
            File.WriteAllBytes(save, png);
            Console.WriteLine($"찍은 화면을 적었어요: {save}");
        }
        return report.Result switch
        {
            ProbeResult.Ok => 0,
            ProbeResult.Busy => 3,
            _ => 1,
        };
    }

    private static IEnumerable<string> Describe(Picture frame, ScreenTable table, Atlas atlas)
    {
        yield return table.Find(frame) is { } found
            ? $"던전 흐름 ({table.Target.Shown}): {found.Row.Name} · 할 일 = {found.Row.Do}"
            : $"던전 흐름 ({table.Target.Shown}): 모르는 화면";
        if (table.FindCombo(frame) is { } combo) yield return $"던전 화면 제목: {combo.Shown}";
        yield return atlas.Find(frame) is { } screen
            ? $"화면 지도: {screen.Name} ({screen.Id} · {screen.ZoneName})"
            : "화면 지도: 모르는 화면";
    }
}
