using System.Diagnostics;
using Sxs.Core.Emulators;

namespace Sxs.Tests;

/// <summary>가짜 컴퓨터: 있는 파일 · 레지스트리 · 켜진 프로세스를 정해 두고, 돌린 프로그램을 적어 둔다.</summary>
internal sealed class FakeHost : IHost
{
    public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Dirs { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string[]> Texts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Envs { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<Dictionary<string, string>>> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string[]> Processes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Found { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>돌린 것들 (프로그램 · 인자) — 띄우기만 한 것은 앞에 「start:」.</summary>
    public List<string> Runs { get; } = [];

    /// <summary>프로그램이 낼 답 (기본은 빈 글자).</summary>
    public Func<string, string, string?> Answer { get; set; } = (_, _) => "";

    public int Busy;
    public int MaxBusy;
    public int RunDelayMs;

    public FakeHost File(params string[] paths)
    {
        foreach (var path in paths) Files.Add(path);
        return this;
    }

    public bool FileExists(string path) => Files.Contains(path) || Texts.ContainsKey(path);
    public bool DirectoryExists(string path) => Dirs.Contains(path);
    public IReadOnlyList<string>? ReadLines(string path) => Texts.GetValueOrDefault(path);
    public string? FindFile(string dir, string fileName, int depth) => Found.GetValueOrDefault(dir + "|" + fileName);
    public string? Env(string name) => Envs.GetValueOrDefault(name);
    public string? RegistryValue(string key, string name) => Values.GetValueOrDefault(key + "|" + name);

    public IReadOnlyList<IReadOnlyDictionary<string, string>> RegistryChildren(string key) =>
        Children.TryGetValue(key, out var list) ? list : [];

    public IReadOnlyList<string> CommandLines(string processName) => Processes.GetValueOrDefault(processName) ?? [];

    public async Task<string?> RunAsync(string exe, string arguments, int timeoutMs, CancellationToken ct = default)
    {
        int now = Interlocked.Increment(ref Busy);
        MaxBusy = Math.Max(MaxBusy, now);
        try
        {
            lock (Runs) Runs.Add($"{exe} {arguments}");
            if (RunDelayMs > 0) await Task.Delay(RunDelayMs, ct);
            return Answer(exe, arguments);
        }
        finally
        {
            Interlocked.Decrement(ref Busy);
        }
    }

    public Task StartAsync(string exe, string arguments, int waitMs, CancellationToken ct = default)
    {
        lock (Runs) Runs.Add($"start:{exe} {arguments}");
        return Task.CompletedTask;
    }
}

public class LdEmulatorTests
{
    private const string Dir = @"C:\LDPlayer\LDPlayer9";
    private const string List = "0,LDPlayer,1234,5678,1,8584,7712,1600,900,240\r\n1,LDPlayer-1,0,0,0,-1,-1,1280,720,240\r\n";

    private static (LdEmulator Emulator, FakeHost Host) Make(int index = 0, bool installed = true)
    {
        var host = new FakeHost();
        if (installed) host.File(Dir + @"\ld.exe", Dir + @"\ldconsole.exe");
        host.Answer = (exe, args) => exe.EndsWith("ldconsole.exe", StringComparison.Ordinal) && args == "list2" ? List : "";
        return (new LdEmulator(host, new EmulatorOptions { Index = index }), host);
    }

    [Fact]
    public void 목록의_한_줄에서_켜짐과_화면_설정을_읽는다()
    {
        var all = LdInstance.ParseList(List);
        Assert.Equal(2, all.Count);
        Assert.Equal((0, "LDPlayer", true, new ScreenSetting(1600, 900, 240)), (all[0].Index, all[0].Title, all[0].Running, all[0].Screen));
        Assert.Equal((1, false, new ScreenSetting(1280, 720, 240)), (all[1].Index, all[1].Running, all[1].Screen));
    }

    [Fact]
    public void 목록이_옛_꼴이거나_딴_글이면_읽을_수_있는_만큼만_읽는다()
    {
        Assert.Empty(LdInstance.ParseList(""));
        Assert.Empty(LdInstance.ParseList("not running\r\n"));
        var old = Assert.Single(LdInstance.ParseList("0,LDPlayer,1,2,1,3,4"));
        Assert.True(old.Running);
        Assert.Null(old.Screen);
    }

    [Fact]
    public async Task ld_exe_가_없으면_어디를_봤는지_알려_준다()
    {
        var (emulator, _) = Make(installed: false);
        Assert.Equal(@"ld.exe 를 못 찾았어요: C:\LDPlayer\LDPlayer9\ld.exe", await emulator.PrepareAsync());
        Assert.Null(await emulator.IsRunningAsync());       // 모름
        await Assert.ThrowsAsync<InvalidOperationException>(() => emulator.ShellAsync("echo"));
    }

    [Fact]
    public async Task 셸_명령은_ld_exe_에_창_번호와_함께_넘긴다()
    {
        var (emulator, host) = Make(index: 1);
        Assert.Null(await emulator.PrepareAsync());
        await emulator.KeyAsync(4);
        await emulator.PressAsync(100, 200, 101, 199, 95);
        Assert.Equal(
            [@"C:\LDPlayer\LDPlayer9\ld.exe -s 1 ""input keyevent 4""", @"C:\LDPlayer\LDPlayer9\ld.exe -s 1 ""input swipe 100 200 101 199 95"""],
            host.Runs);
    }

    [Fact]
    public async Task 켜짐은_목록에서_내_번호_줄로_본다()
    {
        Assert.True(await Make(index: 0).Emulator.IsRunningAsync());
        Assert.False(await Make(index: 1).Emulator.IsRunningAsync());
        Assert.False(await Make(index: 5).Emulator.IsRunningAsync());      // 목록에 없는 번호
    }

    [Fact]
    public async Task 화면_설정은_목록에서_읽는다()
    {
        Assert.Equal(new ScreenSetting(1600, 900, 240), await Make(index: 0).Emulator.ReadScreenAsync());
        Assert.Null(await Make(index: 5).Emulator.ReadScreenAsync());
    }

    [Fact]
    public async Task 명령은_한_번에_하나만_나간다()
    {
        var (emulator, host) = Make();
        host.RunDelayMs = 30;
        await emulator.PrepareAsync();
        await Task.WhenAll(Enumerable.Range(0, 6).Select(i => emulator.KeyAsync(i)));
        Assert.Equal(6, host.Runs.Count);
        Assert.Equal(1, host.MaxBusy);
    }

    [Fact]
    public async Task 답이_없으면_누르기는_실패다()
    {
        var (emulator, host) = Make();
        host.Answer = (_, _) => null;       // 시간이 넘음
        await emulator.PrepareAsync();
        Assert.False(await emulator.KeyAsync(4));
        Assert.False(await emulator.PressAsync(1, 2, 3, 4, 90));
    }
}

public class CaptureTests
{
    private static string Base64(byte[] png) => string.Join("\r\n", Convert.ToBase64String(png).Chunk(76).Select(c => new string(c))) + "\r\n";

    private static async Task<(Shot Shot, int Calls)> Capture(params string?[] answers)
    {
        var host = new FakeHost().File(@"C:\LDPlayer\LDPlayer9\ld.exe");
        int call = 0;
        host.Answer = (_, _) => answers[Math.Min(call++, answers.Length - 1)];
        var emulator = new LdEmulator(host, new EmulatorOptions());
        await emulator.PrepareAsync();
        var shot = await emulator.CaptureAsync();
        Assert.All(host.Runs, run => Assert.Contains(ShellEmulator.CaptureCommand, run));
        return (shot, host.Runs.Count);
    }

    private static readonly byte[] Png = Paint.Png(Paint.Noise(90, 160, seed: 7), alpha: true);

    [Fact]
    public async Task 받은_글자에서_화면을_꺼낸다()
    {
        var (shot, calls) = await Capture(Base64(Png));
        Assert.True(shot.Ok);
        Assert.Equal((90, 160), (shot.Picture!.Width, shot.Picture.Height));
        Assert.Equal(Png, shot.Png);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void 줄바꿈과_끝의_채움_글자가_달라도_꺼낸다()
    {
        string text = Convert.ToBase64String(Png);
        Assert.Equal(Png, ShellEmulator.DecodeCapture(text));
        Assert.Equal(Png, ShellEmulator.DecodeCapture(text.TrimEnd('=') + "\r\n"));
        Assert.Equal(Png, ShellEmulator.DecodeCapture(" " + string.Join("\n", text.Chunk(60).Select(c => new string(c))) + "\n\n"));
    }

    [Fact]
    public void 화면_그림이_아닌_답은_버린다()
    {
        Assert.Null(ShellEmulator.DecodeCapture("error: device offline"));                    // 너무 작음
        Assert.Null(ShellEmulator.DecodeCapture(Convert.ToBase64String(new byte[9999])));
        Assert.NotNull(ShellEmulator.DecodeCapture(Convert.ToBase64String(new byte[10000])));
        Assert.Null(ShellEmulator.DecodeCapture(new string('A', 10000) + "=" + new string('A', 10000)));     // 가운데에 채움 글자
    }

    [Fact]
    public async Task 답이_없거나_그림이_아니면_못_찍은_것이다()
    {
        var (none, calls) = await Capture((string?)null);
        Assert.False(none.Ok);
        Assert.Equal(1, calls);
        Assert.NotEqual("", none.Problem);

        var (junk, _) = await Capture("error: closed");
        Assert.False(junk.Ok);
    }

    [Fact]
    public async Task 끝이_잘린_화면은_바로_한_번_더_찍는다()
    {
        string cut = Base64(Png[..(Png.Length - 3000)]);
        var (shot, calls) = await Capture(cut, Base64(Png));
        Assert.True(shot.Ok);
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task 글자가_어디서_끊겼든_잘린_화면이면_다시_찍는다(int extra)
    {
        // 네 글자 묶음의 어느 자리에서 끊겨도 (남는 글자 0 · 1 · 2 · 3 개) 같은 규칙으로 간다
        string all = Convert.ToBase64String(Png);
        string cut = all[..(all.Length / 2 / 4 * 4 + extra)];
        var (shot, calls) = await Capture(cut, Base64(Png));
        Assert.True(shot.Ok);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task 두_번_다_잘리면_못_찍은_것이다()
    {
        string cut = Base64(Png[..(Png.Length - 3000)]);
        var (shot, calls) = await Capture(cut, cut, Base64(Png));
        Assert.False(shot.Ok);
        Assert.Null(shot.Picture);
        Assert.Equal(2, calls);
        Assert.Contains("끝까지", shot.Problem);
    }

    [Theory]
    [InlineData("Physical size: 1600x900\nPhysical density: 240\n", 1600, 900, 240)]
    [InlineData("Physical size: 1600x900\r\nOverride size: 900x1600\r\nPhysical density: 240\r\nOverride density: 320\r\n", 900, 1600, 320)]
    public void wm_의_답에서_화면_설정을_읽는다(string output, int width, int height, int dpi)
    {
        Assert.Equal(new ScreenSetting(width, height, dpi), ShellEmulator.ParseWm(output));
    }

    [Fact]
    public void wm_의_답이_이상하면_모른다()
    {
        Assert.Null(ShellEmulator.ParseWm(""));
        Assert.Null(ShellEmulator.ParseWm("Physical size: 1600x900"));        // dpi 가 없음
    }
}

public class MuMuEmulatorTests
{
    private const string Root = @"C:\Program Files\Netease\MuMuPlayer-12.0";
    private const string Adb = Root + @"\shell\adb.exe";
    private const string Cli = Root + @"\shell\MuMuManager.exe";

    private static FakeHost Installed(string? info = null)
    {
        var host = new FakeHost().File(Adb, Cli);
        host.Envs["ProgramFiles"] = @"C:\Program Files";
        host.Dirs.Add(Root);
        host.Answer = (exe, args) => exe == Cli ? info : args.StartsWith("connect ", StringComparison.Ordinal) ? "connected to " + args[8..] : "";
        return host;
    }

    [Fact]
    public void 정보에서_켜짐과_주소를_읽는다()
    {
        var info = MuMuInfo.Parse("""{"index":"0","is_android_started":true,"adb_port":16416,"adb_host_ip":"127.0.0.1","name":"MuMu"}""");
        Assert.Equal(new MuMuInfo(true, 16416, "127.0.0.1"), info);
        Assert.Equal(new MuMuInfo(false, null, null), MuMuInfo.Parse("""{"is_android_started":false}"""));
        Assert.Equal(16500, MuMuInfo.Parse("""{"adb_port":"16500"}""")!.AdbPort);
        Assert.Null(MuMuInfo.Parse("not json"));
        Assert.Null(MuMuInfo.Parse(""));
        Assert.Null(MuMuInfo.Parse("[1,2]"));
    }

    [Fact]
    public void 설치_폴더는_준_폴더_제거_목록_기본_폴더_순으로_찾는다()
    {
        var host = Installed();
        host.Dirs.Add(@"D:\Games\MuMu");
        host.Dirs.Add(@"E:\MuMu12");
        host.Children[@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"] =
        [
            new() { ["DisplayName"] = "Other App", ["InstallLocation"] = @"C:\Other" },
            new() { ["DisplayName"] = "MuMu Player 12", ["UninstallString"] = @"""E:\MuMu12\uninstall.exe"" /S" },
        ];
        var emulator = new MuMuEmulator(host, new EmulatorOptions { Kind = EmulatorKind.MuMu, MuMuDir = @"D:\Games\MuMu\" });
        Assert.Equal([@"D:\Games\MuMu", @"E:\MuMu12", Root], emulator.FindRoots());
    }

    [Fact]
    public void 판마다_다른_자리에서_도구를_찾는다()
    {
        var host = new FakeHost().File(Root + @"\nx_main\adb.exe", Root + @"\nx_main\mumu-cli.exe");
        host.Envs["ProgramFiles"] = @"C:\Program Files";
        host.Dirs.Add(Root);
        var tools = new MuMuEmulator(host, new EmulatorOptions { Kind = EmulatorKind.MuMu }).FindTools();
        Assert.Equal(new MuMuTools(Root, Root + @"\nx_main\adb.exe", Root + @"\nx_main\mumu-cli.exe"), tools);

        // 아는 자리에 없으면 폴더 아래를 뒤진다
        var deep = new FakeHost();
        deep.Envs["ProgramFiles"] = @"C:\Program Files";
        deep.Dirs.Add(Root);
        deep.Found[Root + "|adb.exe"] = Root + @"\vmonitor\bin\adb.exe";
        Assert.Equal(Root + @"\vmonitor\bin\adb.exe", new MuMuEmulator(deep, new EmulatorOptions { Kind = EmulatorKind.MuMu }).FindTools().Adb);
    }

    [Fact]
    public async Task 못_찾으면_알려_주고_켜짐은_모른다()
    {
        var emulator = new MuMuEmulator(new FakeHost(), new EmulatorOptions { Kind = EmulatorKind.MuMu });
        Assert.Contains("adb.exe", await emulator.PrepareAsync());
        Assert.Null(await emulator.IsRunningAsync());
    }

    [Theory]
    [InlineData(0, "127.0.0.1:16384")]
    [InlineData(1, "127.0.0.1:16416")]
    [InlineData(3, "127.0.0.1:16480")]
    public async Task 주소를_모르면_창_번호로_기본_주소를_쓴다(int index, string serial)
    {
        var host = Installed();
        var emulator = new MuMuEmulator(host, new EmulatorOptions { Kind = EmulatorKind.MuMu, Index = index });
        Assert.Null(await emulator.PrepareAsync());
        // 서버를 먼저 따로 띄우고 → 연결
        Assert.Equal([$"{Cli} info -v {index}", $"start:{Adb} start-server", $"{Adb} connect {serial}"], host.Runs);
        await emulator.KeyAsync(4);
        Assert.Equal($@"{Adb} -s {serial} shell ""input keyevent 4""", host.Runs[^1]);
    }

    [Fact]
    public async Task 정보에_주소가_있으면_그_주소를_쓴다()
    {
        var host = Installed("""{"is_android_started":true,"adb_port":16512,"adb_host_ip":"127.0.0.2"}""");
        var emulator = new MuMuEmulator(host, new EmulatorOptions { Kind = EmulatorKind.MuMu });
        Assert.Null(await emulator.PrepareAsync());
        Assert.Contains($"{Adb} connect 127.0.0.2:16512", host.Runs);
        Assert.True(await emulator.IsRunningAsync());
    }

    [Fact]
    public async Task 꺼져_있으면_연결하지_않고_알려_준다()
    {
        var host = Installed("""{"is_android_started":false}""");
        var emulator = new MuMuEmulator(host, new EmulatorOptions { Kind = EmulatorKind.MuMu });
        Assert.Equal("MuMu 플레이어가 꺼져 있어요", await emulator.PrepareAsync());
        Assert.DoesNotContain(host.Runs, run => run.Contains("connect"));
        Assert.False(await emulator.IsRunningAsync());
    }

    [Fact]
    public async Task 명령줄_도구가_없는_판은_켜져_있다고_보고_찍어_봐야_안다()
    {
        var host = new FakeHost().File(Adb);
        host.Envs["ProgramFiles"] = @"C:\Program Files";
        host.Dirs.Add(Root);
        Assert.True(await new MuMuEmulator(host, new EmulatorOptions { Kind = EmulatorKind.MuMu }).IsRunningAsync());
    }

    [Fact]
    public async Task 연결이_안_되면_주소와_함께_알려_준다()
    {
        var host = Installed();
        host.Answer = (_, args) => args.StartsWith("connect ", StringComparison.Ordinal) ? "cannot connect to 127.0.0.1:16384: refused" : "";
        Assert.Equal("MuMu 플레이어에 연결하지 못했어요 (127.0.0.1:16384)", await new MuMuEmulator(host, new EmulatorOptions { Kind = EmulatorKind.MuMu }).PrepareAsync());
    }

    [Fact]
    public async Task 직접_준_adb_와_주소가_먼저다()
    {
        var host = new FakeHost().File(@"D:\tools\adb.exe");
        var emulator = new MuMuEmulator(host, new EmulatorOptions { Kind = EmulatorKind.MuMu, AdbPath = @"D:\tools\adb.exe", AdbSerial = "10.0.0.5:5555" });
        Assert.Null(await emulator.PrepareAsync());
        Assert.Equal([@"start:D:\tools\adb.exe start-server", @"D:\tools\adb.exe connect 10.0.0.5:5555"], host.Runs);
    }
}

public class BlueStacksEmulatorTests
{
    private const string Root = @"C:\Program Files\BlueStacks_nxt";
    private const string Adb = Root + @"\HD-Adb.exe";
    private const string Conf = @"C:\ProgramData\BlueStacks_nxt\bluestacks.conf";

    private static readonly string[] ConfLines =
    [
        "bst.enable_adb_access=\"1\"",
        "bst.feature.macros=\"1\"",
        "bst.instance.Pie64.adb_port=\"5555\"",
        "bst.instance.Tiramisu64.adb_port=\"5555\"",
        "bst.instance.Tiramisu64.status.adb_port=\"5556\"",
        "bst.instance.Tiramisu64.display_name=\"BlueStacks App Player 1\"",
        "bst.instance.Rvc64.adb_port=\"0\"",
    ];

    private static FakeHost Installed(string[]? conf = null, params string[] running)
    {
        var host = new FakeHost().File(Adb);
        host.Envs["ProgramFiles"] = @"C:\Program Files";
        host.Envs["ProgramData"] = @"C:\ProgramData";
        host.Texts[Conf] = conf ?? ConfLines;
        host.Processes["HD-Player.exe"] = running;
        host.Answer = (_, args) => args.StartsWith("connect ", StringComparison.Ordinal) ? "connected to " + args[8..] : "";
        return host;
    }

    private static BlueStacksEmulator Make(FakeHost host, int index = 0) => new(host, new EmulatorOptions { Kind = EmulatorKind.BlueStacks, Index = index });

    [Fact]
    public void 설정_파일에서_ADB_켜짐과_창마다_포트를_읽는다()
    {
        var conf = BlueStacksConf.Parse(ConfLines);
        Assert.True(conf.AdbOn);
        // 파일에 나온 순서 · 지금 열린 포트(status)가 있으면 그쪽 · 포트가 0 인 창은 뺀다
        Assert.Equal([("Pie64", 5555), ("Tiramisu64", 5556)], conf.Ports);
        Assert.Equal(5556, conf.PortOf("tiramisu64"));      // 창 이름은 대소문자를 가리지 않는다
        Assert.Null(conf.PortOf("Rvc64"));
        Assert.False(BlueStacksConf.Parse(["bst.enable_adb_access=\"0\""]).AdbOn);
        Assert.Null(BlueStacksConf.Parse([]).AdbOn);
    }

    [Fact]
    public void 설치_폴더와_설정_파일을_찾는다()
    {
        Assert.Equal(new BlueStacksTools(Root, Adb, Conf), Make(Installed()).FindTools());

        // 레지스트리에 적힌 폴더가 먼저
        var host = new FakeHost().File(@"E:\BS\HD-Adb.exe");
        host.Values[@"HKLM\SOFTWARE\BlueStacks_nxt|InstallDir"] = @"E:\BS\";
        host.Values[@"HKLM\SOFTWARE\BlueStacks_nxt|UserDefinedDir"] = @"E:\BSData";
        host.Texts[@"E:\BSData\bluestacks.conf"] = ConfLines;
        Assert.Equal(new BlueStacksTools(@"E:\BS", @"E:\BS\HD-Adb.exe", @"E:\BSData\bluestacks.conf"), Make(host).FindTools());
    }

    [Fact]
    public void 켜진_창_이름은_명령줄에서_읽는다()
    {
        var host = Installed(null, @"""C:\Program Files\BlueStacks_nxt\HD-Player.exe"" --instance Tiramisu64 --cmd launchApp", @"""C:\...\HD-Player.exe"" --instance ""Pie64""", "");
        Assert.Equal(["Tiramisu64", "Pie64", ""], Make(host).RunningInstances());
    }

    [Fact]
    public void 주소는_켜진_창_가운데_번호째를_쓴다()
    {
        var conf = BlueStacksConf.Parse(ConfLines);
        var running = Installed(null, "HD-Player.exe --instance Tiramisu64");
        Assert.Equal("127.0.0.1:5556", Make(running, 0).PickSerial(conf));
        // 켜진 창이 그만큼 없으면 설정 파일 순서로
        Assert.Equal("127.0.0.1:5556", Make(running, 1).PickSerial(conf));
        Assert.Equal("127.0.0.1:5555", Make(Installed(), 0).PickSerial(conf));
        // 아무것도 모르면 기본 주소
        Assert.Equal("127.0.0.1:5555", Make(running, 0).PickSerial(null));
        Assert.Equal("127.0.0.1:5555", Make(running, 7).PickSerial(conf));
    }

    [Fact]
    public async Task 켜져_있으면_연결한다()
    {
        var host = Installed(null, "HD-Player.exe --instance Tiramisu64");
        var emulator = Make(host);
        Assert.True(await emulator.IsRunningAsync());
        Assert.Null(await emulator.PrepareAsync());
        Assert.Equal([$"start:{Adb} start-server", $"{Adb} connect 127.0.0.1:5556"], host.Runs);
        await emulator.KeyAsync(4);
        Assert.Equal($@"{Adb} -s 127.0.0.1:5556 shell ""input keyevent 4""", host.Runs[^1]);
    }

    [Fact]
    public async Task 꺼져_있으면_알려_준다()
    {
        var emulator = Make(Installed());
        Assert.False(await emulator.IsRunningAsync());
        Assert.Equal("블루스택이 꺼져 있어요", await emulator.PrepareAsync());
    }

    [Fact]
    public async Task ADB_가_꺼져_있으면_켜는_법을_알려_준다()
    {
        var host = Installed(["bst.enable_adb_access=\"0\"", "bst.instance.Pie64.adb_port=\"5555\""], "HD-Player.exe --instance Pie64");
        Assert.Contains("Android 디버그 브리지(ADB)", await Make(host).PrepareAsync());
        Assert.DoesNotContain(host.Runs, run => run.Contains("connect"));
    }

    [Fact]
    public async Task 못_찾으면_알려_주고_켜짐은_모른다()
    {
        var emulator = Make(new FakeHost());
        Assert.Contains("HD-Adb.exe", await emulator.PrepareAsync());
        Assert.Null(await emulator.IsRunningAsync());
    }

    [Fact]
    public async Task 연결이_안_되면_주소와_함께_알려_준다()
    {
        var host = Installed(null, "HD-Player.exe --instance Pie64");
        host.Answer = (_, _) => "failed to connect to 127.0.0.1:5555";
        string? message = await Make(host).PrepareAsync();
        Assert.Contains("127.0.0.1:5555", message);
        Assert.Contains("연결하지 못했어요", message);
    }
}

public class EmulatorFactoryTests
{
    [Fact]
    public void 종류에_맞는_것을_만든다()
    {
        var host = new FakeHost();
        Assert.IsType<LdEmulator>(EmulatorFactory.Create(new EmulatorOptions(), host));
        Assert.IsType<MuMuEmulator>(EmulatorFactory.Create(new EmulatorOptions { Kind = EmulatorKind.MuMu }, host));
        Assert.IsType<BlueStacksEmulator>(EmulatorFactory.Create(new EmulatorOptions { Kind = EmulatorKind.BlueStacks }, host));
    }
}

public class EmulatorLockTests
{
    // 시험끼리 · 진짜 매크로와 안 부딪히게 없는 창 번호의 이름을 쓴다
    private static EmulatorOptions Unused(int offset) =>
        new() { Kind = EmulatorKind.MuMu, Index = 900000 + Environment.ProcessId % 50000 * 10 + offset };

    [Fact]
    public void 잠금_이름은_PowerShell_판과_같다()
    {
        // macro.ps1: 'Global\sxs-macro-ld' · LD 가 아니면 'Global\sxs-macro-' + 에뮬레이터 + '-' + 번호
        Assert.Equal(@"Global\sxs-macro-ld", EmulatorLock.Name(new EmulatorOptions { Index = 2 }));
        Assert.Equal(@"Global\sxs-macro-mumu-1", EmulatorLock.Name(new EmulatorOptions { Kind = EmulatorKind.MuMu, Index = 1 }));
        Assert.Equal(@"Global\sxs-macro-bluestacks-0", EmulatorLock.Name(new EmulatorOptions { Kind = EmulatorKind.BlueStacks }));
    }

    [Fact]
    public void 잡고_있는_동안에는_같은_스레드에서도_다시_안_잡힌다()
    {
        var options = Unused(1);
        using var first = EmulatorLock.TryTake(options);
        Assert.NotNull(first);
        Assert.Null(EmulatorLock.TryTake(options));
        IDisposable? other = first;
        var thread = new Thread(() => other = EmulatorLock.TryTake(options));
        thread.Start();
        thread.Join();
        Assert.Null(other);
    }

    [Fact]
    public async Task 잡은_곳과_다른_스레드에서_풀어도_풀린다()
    {
        var options = Unused(2);
        var first = EmulatorLock.TryTake(options);
        Assert.NotNull(first);
        // await 를 지나 다른 스레드에서 푼다 (창의 버튼 → 비동기 흐름이 이렇게 된다)
        int here = Environment.CurrentManagedThreadId;
        var release = new Thread(() =>
        {
            Assert.NotEqual(here, Environment.CurrentManagedThreadId);
            first.Dispose();
        });
        release.Start();
        release.Join();
        await Task.Yield();
        using var again = EmulatorLock.TryTake(options);
        Assert.NotNull(again);
    }

    [Fact]
    public void 두_번_풀어도_괜찮다()
    {
        var taken = EmulatorLock.TryTake(Unused(3));
        Assert.NotNull(taken);
        taken.Dispose();
        taken.Dispose();
    }

    // macro.ps1 이 잠금을 잡는 세 줄 그대로 (Windows PowerShell 5.1 = .NET Framework)
    private static string OldMacroLock(string name, string after) =>
        $"$m = New-Object Threading.Mutex($false, '{name}'); $got = $false; " +
        "try { $got = $m.WaitOne(0) } catch [Threading.AbandonedMutexException] { $got = $true }; " +
        "[Console]::Out.WriteLine($got); [Console]::Out.Flush(); " + after;

    private static Process StartPowerShell(string script)
    {
        var info = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", script }) info.ArgumentList.Add(argument);
        return Process.Start(info)!;
    }

    [Fact]
    public async Task 윈도우에서는_PowerShell_판과_같은_잠금을_본다()
    {
        // 이름 글자가 같은 것만으로는 모자라다: 옛 판(.NET Framework)과 새 판(.NET 10)이 실제로 같은 잠금을 보는지 윈도우 빌드에서 본다
        if (!OperatingSystem.IsWindows()) return;
        var options = Unused(6);
        string name = EmulatorLock.Name(options);
        var wait = TimeSpan.FromSeconds(90);

        // 1) 옛 매크로가 잡고 있으면 나는 못 잡는다
        using var keep = new Mutex(false, name);      // 손잡이만 쥐어 둔다 (잡지는 않음) — 매크로가 죽은 뒤에도 잠금이 「버려진」 채로 남게
        using (var macro = StartPowerShell(OldMacroLock(name, "Start-Sleep -Seconds 120")))
        {
            try
            {
                Assert.Equal("True", await macro.StandardOutput.ReadLineAsync().WaitAsync(wait));
                Assert.Null(EmulatorLock.TryTake(options));
            }
            finally
            {
                macro.Kill();
                await macro.WaitForExitAsync().WaitAsync(wait);
            }
        }

        // 2) 매크로가 풀지 않고 죽었으면 (버려진 잠금) 내가 잡을 수 있다
        //    프로그램이 끝났다는 신호가 온 직후에는 잠금이 아직 안 풀려 있을 때가 있어서 (빌드에서 한 번 그랬다) 잠깐 다시 잡아 본다
        IDisposable? taken = null;
        for (var until = DateTime.UtcNow.AddSeconds(10); taken is null && DateTime.UtcNow < until; )
        {
            taken = EmulatorLock.TryTake(options);
            if (taken is null) await Task.Delay(50);
        }
        using var mine = taken;
        Assert.NotNull(mine);

        // 3) 거꾸로: 내가 잡고 있으면 옛 매크로는 못 잡는다
        using var late = StartPowerShell(OldMacroLock(name, ""));
        Assert.Equal("False", await late.StandardOutput.ReadLineAsync().WaitAsync(wait));
        await late.WaitForExitAsync().WaitAsync(wait);

        // 4) 내가 풀면 옛 매크로가 잡는다
        mine.Dispose();
        using var next = StartPowerShell(OldMacroLock(name, ""));
        Assert.Equal("True", await next.StandardOutput.ReadLineAsync().WaitAsync(wait));
        await next.WaitForExitAsync().WaitAsync(wait);
    }

    [Fact]
    public void 다른_창은_따로_잡힌다()
    {
        using var a = EmulatorLock.TryTake(Unused(4));
        using var b = EmulatorLock.TryTake(Unused(5));
        Assert.NotNull(a);
        Assert.NotNull(b);
    }
}

public class EmulatorProbeTests
{
    private const string Dir = @"C:\LDPlayer\LDPlayer9";
    private static readonly byte[] Png = Paint.Png(Paint.Noise(900, 1600, seed: 3), alpha: true);

    private sealed class FakeLock : IDisposable
    {
        public int Released;
        public void Dispose() => Released++;
    }

    private static (LdEmulator Emulator, FakeHost Host) Ld(string list, byte[]? png)
    {
        var host = new FakeHost().File(Dir + @"\ld.exe", Dir + @"\ldconsole.exe");
        host.Answer = (exe, args) =>
            exe.EndsWith("ldconsole.exe", StringComparison.Ordinal) ? list
            : args.Contains("screencap", StringComparison.Ordinal) ? (png is null ? null : Convert.ToBase64String(png))
            : "";
        return (new LdEmulator(host, new EmulatorOptions()), host);
    }

    [Fact]
    public async Task 매크로가_쓰는_중이면_에뮬레이터에_아무것도_보내지_않는다()
    {
        var (emulator, host) = Ld("0,LDPlayer,1,2,1,3,4,1600,900,240", Png);
        var report = await EmulatorProbe.RunAsync(emulator, () => null);
        Assert.Equal(ProbeResult.Busy, report.Result);
        Assert.Empty(host.Runs);
        Assert.Contains("아무것도 하지 않았어요", Assert.Single(report.Lines));
    }

    [Fact]
    public async Task 켜져_있으면_설정을_읽고_한_장_찍고_잠금을_푼다()
    {
        var (emulator, host) = Ld("0,LDPlayer,1,2,1,3,4,1600,900,240", Png);
        var held = new FakeLock();
        var report = await EmulatorProbe.RunAsync(emulator, () => held, frame => [$"본 화면: {frame.Width}"]);
        Assert.Equal(ProbeResult.Ok, report.Result);
        Assert.Equal(
            ["LD플레이어: 켜져 있어요", "화면 설정: 1600 x 900 · 240 dpi", $"화면 찍기: 900 x 1600 ({Png.Length / 1024} KB)", "본 화면: 900"],
            report.Lines);
        Assert.Equal(Png, report.Shot!.Png);
        Assert.Equal(1, held.Released);
        // 읽기만 한다: 누르기 · 키 명령은 하나도 안 나간다
        Assert.DoesNotContain(host.Runs, run => run.Contains("input ", StringComparison.Ordinal));
        Assert.Single(host.Runs, run => run.Contains("screencap", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 꺼져_있으면_찍지_않는다()
    {
        var (emulator, host) = Ld("0,LDPlayer,0,0,0,-1,-1,1600,900,240", Png);
        var held = new FakeLock();
        var report = await EmulatorProbe.RunAsync(emulator, () => held);
        Assert.Equal(ProbeResult.NotReady, report.Result);
        Assert.Equal(["LD플레이어: 꺼져 있어요"], report.Lines);
        Assert.DoesNotContain(host.Runs, run => run.Contains("screencap", StringComparison.Ordinal));
        Assert.Equal(1, held.Released);
    }

    [Fact]
    public async Task 못_찾으면_까닭을_알려_준다()
    {
        var emulator = new LdEmulator(new FakeHost(), new EmulatorOptions());
        var report = await EmulatorProbe.RunAsync(emulator, () => new FakeLock());
        Assert.Equal(ProbeResult.NotReady, report.Result);
        Assert.Contains("ld.exe 를 못 찾았어요", Assert.Single(report.Lines));
    }

    [Fact]
    public async Task 못_찍으면_까닭을_알려_준다()
    {
        var (emulator, _) = Ld("0,LDPlayer,1,2,1,3,4,1600,900,240", null);
        var report = await EmulatorProbe.RunAsync(emulator, () => new FakeLock(), _ => ["안 불려야 함"]);
        Assert.Equal(ProbeResult.NoCapture, report.Result);
        Assert.StartsWith("화면 찍기: 실패", report.Lines[^1]);
        Assert.DoesNotContain("안 불려야 함", report.Lines);
    }

    [Fact]
    public async Task 크기가_다르면_알려_준다()
    {
        var wide = Paint.Png(Paint.Noise(1600, 900, seed: 5), alpha: true);
        var (emulator, _) = Ld("0,LDPlayer,1,2,1,3,4,1600,900,240", wide);
        var report = await EmulatorProbe.RunAsync(emulator, () => new FakeLock());
        Assert.Equal(ProbeResult.Ok, report.Result);
        Assert.Contains(report.Lines, line => line.Contains("900 x 1600 이 아니에요", StringComparison.Ordinal));
    }
}

public class SystemHostTests
{
    [Fact]
    public async Task 프로그램을_돌려_답을_받는다()
    {
        // 시험을 돌리는 곳이면 어디든 dotnet 은 있다
        string? output = await new SystemHost().RunAsync("dotnet", "--version", 60000);
        Assert.Matches(@"^\d+\.\d+", output!.Trim());
    }

    [Fact]
    public async Task 없는_프로그램은_답이_없다()
    {
        var host = new SystemHost();
        Assert.Null(await host.RunAsync("sxs-no-such-program-" + Guid.NewGuid().ToString("N"), "", 5000));
        await host.StartAsync("sxs-no-such-program-" + Guid.NewGuid().ToString("N"), "", 1000);      // 던지지 않는다
    }

    [Fact]
    public async Task 시간이_넘으면_끄고_답이_없다()
    {
        var (exe, arguments) = OperatingSystem.IsWindows() ? ("ping.exe", "-n 30 127.0.0.1") : ("sleep", "30");
        var watch = Stopwatch.StartNew();
        Assert.Null(await new SystemHost().RunAsync(exe, arguments, 300));
        Assert.True(watch.ElapsedMilliseconds < 10000, $"{watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void 있는_파일은_읽고_폴더_아래에서_찾는다()
    {
        var host = new SystemHost();
        string dir = Path.Combine(Path.GetTempPath(), "sxs-host-" + Guid.NewGuid().ToString("N"));
        string deep = Path.Combine(dir, "a", "b");
        Directory.CreateDirectory(deep);
        try
        {
            string file = Path.Combine(deep, "adb.exe");
            File.WriteAllLines(file, ["one", "two"]);
            Assert.True(host.DirectoryExists(dir));
            Assert.True(host.FileExists(file));
            Assert.Equal(["one", "two"], host.ReadLines(file));
            Assert.Equal(file, host.FindFile(dir, "adb.exe", 3));
            Assert.Null(host.FindFile(dir, "adb.exe", 1));       // 그만큼 깊이는 안 본다
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void 윈도우에서는_레지스트리와_프로세스_명령줄이_실제로_읽힌다()
    {
        // 다른 곳에서는 「없음」 이 맞는 답이라 볼 것이 없다. 윈도우 빌드에서 진짜로 읽히는지를 여기서 본다
        if (!OperatingSystem.IsWindows()) return;
        var host = new SystemHost();
        Assert.False(string.IsNullOrEmpty(host.RegistryValue(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild")));
        Assert.NotEmpty(host.RegistryChildren(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"));
        Assert.Contains(host.RegistryChildren(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"), entry => entry.ContainsKey("DisplayName"));
        using var me = Process.GetCurrentProcess();
        Assert.Contains(host.CommandLines(me.ProcessName + ".exe"), line => line.Length > 0);
    }

    [Fact]
    public void 없는_것을_물으면_없다고_한다()
    {
        var host = new SystemHost();
        string nowhere = Path.Combine(Path.GetTempPath(), "sxs-none-" + Guid.NewGuid().ToString("N"));
        Assert.False(host.FileExists(nowhere));
        Assert.Null(host.ReadLines(nowhere));
        Assert.Null(host.FindFile(nowhere, "adb.exe", 3));
        Assert.Null(host.RegistryValue(@"HKLM\SOFTWARE\SxsNoSuchKey", "Nothing"));
        Assert.Empty(host.RegistryChildren(@"HKLM\SOFTWARE\SxsNoSuchKey"));
        Assert.Empty(host.CommandLines("sxs-no-such-process.exe"));
    }
}

public class NoxEmulatorTests
{
    private const string Bin = @"C:\Program Files (x86)\Nox\bin";
    private const string Adb = Bin + @"\nox_adb.exe";

    private static string[] Vbox(int port) =>
    [
        "<VirtualBox>",
        "  <Forwarding name=\"port1\" proto=\"1\" hostip=\"127.0.0.1\" hostport=\"52001\" guestport=\"9000\"/>",
        $"  <Forwarding name=\"port2\" proto=\"1\" hostip=\"127.0.0.1\" hostport=\"{port}\" guestport=\"5555\"/>",
        "</VirtualBox>",
    ];

    private static FakeHost Installed(params string[] running)
    {
        var host = new FakeHost().File(Adb);
        host.Envs["ProgramFiles(x86)"] = @"C:\Program Files (x86)";
        if (running.Length > 0) host.Processes["Nox.exe"] = running;
        host.Answer = (_, args) => args.StartsWith("connect ", StringComparison.Ordinal) ? "connected to " + args[8..] : "";
        return host;
    }

    private static NoxEmulator Nox(FakeHost host, int index = 0, string dir = "") =>
        new(host, new EmulatorOptions { Kind = EmulatorKind.Nox, Index = index, NoxDir = dir });

    [Fact]
    public void 설정_파일에서_안드로이드로_가는_포트를_읽는다()
    {
        Assert.Equal(62026, NoxEmulator.PortFrom(Vbox(62026)));
        // 순서가 바뀌거나 한 줄에 몰려 있어도
        Assert.Equal(62030, NoxEmulator.PortFrom(["<A/><Forwarding guestport=\"5555\" hostport=\"62030\"/><Forwarding guestport=\"6666\" hostport=\"1\"/>"]));
        Assert.Null(NoxEmulator.PortFrom(["<Forwarding hostport=\"62001\" guestport=\"55555\"/>"]));
        Assert.Null(NoxEmulator.PortFrom(["<Forwarding hostport=\"99999\" guestport=\"5555\"/>"]));
        Assert.Null(NoxEmulator.PortFrom(null));
        Assert.Null(NoxEmulator.PortFrom([]));
    }

    [Theory]
    [InlineData(@"""C:\Nox\bin\Nox.exe"" ", "nox")]
    [InlineData(@"""C:\Nox\bin\Nox.exe"" -clone:Nox_2 -quit", "Nox_2")]
    [InlineData(@"C:\Nox\bin\Nox.exe ""-clone:nox""", "nox")]
    [InlineData("", "")]
    public void 명령줄에서_어느_창인지_안다(string line, string name) => Assert.Equal(name, NoxEmulator.InstanceOf(line));

    [Fact]
    public void 설치_폴더는_고른_폴더_켜진_녹스_제거_목록_기본_폴더_순으로_찾는다()
    {
        // 기본 폴더
        Assert.Equal(new NoxTools(Bin, Adb), Nox(Installed()).FindTools());

        // 제거 목록 (bin 밖의 지우는 프로그램에서 위로 올라가며)
        var host = Installed();
        host.File(@"E:\Nox\bin\nox_adb.exe");
        host.Values[@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Nox|UninstallString"] = @"""E:\Nox\bin\uninst\uninst.exe"" /x";
        Assert.Equal(@"E:\Nox\bin", Nox(host).FindTools().Bin);

        // 켜져 있는 녹스가 그보다 먼저
        host.File(@"F:\App Player\Nox\bin\nox_adb.exe");
        host.Processes["Nox.exe"] = [@"""F:\App Player\Nox\bin\Nox.exe"" -clone:nox"];
        Assert.Equal(@"F:\App Player\Nox\bin", Nox(host).FindTools().Bin);

        // 직접 고른 폴더가 가장 먼저 (설치 폴더든 그 안의 bin 이든)
        host.File(@"G:\Nox\bin\nox_adb.exe");
        Assert.Equal(@"G:\Nox\bin", Nox(host, dir: @"G:\Nox\").FindTools().Bin);
        Assert.Equal(@"G:\Nox\bin", Nox(host, dir: @"G:\Nox\bin").FindTools().Bin);

        Assert.Equal(new NoxTools(null, null), Nox(new FakeHost()).FindTools());
    }

    [Fact]
    public async Task 설정_파일의_주소로_붙는다()
    {
        var host = Installed($@"""{Bin}\Nox.exe""");
        host.Texts[Bin + @"\BignoxVMS\nox\nox.vbox"] = Vbox(62003);
        var emulator = Nox(host);
        Assert.Null(await emulator.PrepareAsync());
        Assert.Equal([$"start:{Adb} start-server", $"{Adb} connect 127.0.0.1:62003"], host.Runs);
        Assert.True(await emulator.IsRunningAsync());
        await emulator.KeyAsync(4);
        Assert.Equal($@"{Adb} -s 127.0.0.1:62003 shell ""input keyevent 4""", host.Runs[^1]);
    }

    [Fact]
    public async Task 더_만든_창만_켜져_있으면_그_창의_파일을_읽는다()
    {
        var host = Installed($@"""{Bin}\Nox.exe"" -clone:Nox_3");
        host.Texts[Bin + @"\BignoxVMS\nox\nox.vbox"] = Vbox(62001);
        host.Texts[Bin + @"\BignoxVMS\Nox_3\Nox_3.vbox"] = Vbox(62027);
        Assert.Null(await Nox(host).PrepareAsync());
        Assert.Contains($"{Adb} connect 127.0.0.1:62027", host.Runs);
        Assert.DoesNotContain(host.Runs, run => run.EndsWith(":62001", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 파일을_못_읽으면_흔히_쓰는_주소로_해_본다()
    {
        var host = Installed("");      // 명령줄을 못 읽은 창
        host.Answer = (_, args) => args == "connect 127.0.0.1:59865" ? "connected to 127.0.0.1:59865" : args.StartsWith("connect ", StringComparison.Ordinal) ? "cannot connect" : "";
        Assert.Null(await Nox(host).PrepareAsync());
        Assert.Equal($"{Adb} connect 127.0.0.1:62001", host.Runs.First(r => r.Contains(" connect ")));

        var second = Installed("", "");
        Assert.Null(await Nox(second, index: 1).PrepareAsync());
        Assert.Contains($"{Adb} connect 127.0.0.1:62025", second.Runs);
    }

    [Fact]
    public async Task 꺼져_있거나_못_찾거나_안_붙으면_알려_준다()
    {
        Assert.Contains("nox_adb.exe", await Nox(new FakeHost()).PrepareAsync());
        Assert.Null(await Nox(new FakeHost()).IsRunningAsync());

        var off = Installed();
        Assert.Equal("녹스가 꺼져 있어요", await Nox(off).PrepareAsync());
        Assert.False(await Nox(off).IsRunningAsync());
        Assert.Empty(off.Runs);

        Assert.Equal("녹스 1번 창이 꺼져 있어요", await Nox(Installed($@"""{Bin}\Nox.exe"""), index: 1).PrepareAsync());

        var refused = Installed($@"""{Bin}\Nox.exe""");
        refused.Texts[Bin + @"\BignoxVMS\nox\nox.vbox"] = Vbox(62001);
        refused.Answer = (_, args) => args.StartsWith("connect ", StringComparison.Ordinal) ? "cannot connect to 127.0.0.1:62001" : "";
        Assert.Equal("녹스에 연결하지 못했어요 (62001)", await Nox(refused).PrepareAsync());
    }
}
