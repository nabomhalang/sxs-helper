using Sxs.Core;
using Sxs.Core.Emulators;
using Sxs.Core.Homework;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Vision;

namespace Sxs.Tests;

public class EmulatorChoiceTests
{
    [Fact]
    public void 비어_있으면_윈도우는_LD_맥은_MuMu()
    {
        var s = new AppSettings();
        Assert.Equal(EmulatorKind.Ld, EmulatorChoice.Options(s, HostOs.Windows).Kind);
        Assert.Equal(EmulatorKind.MuMuMac, EmulatorChoice.Options(s, HostOs.Mac).Kind);
        Assert.Equal("LD플레이어", EmulatorChoice.Name(s, HostOs.Windows));
        Assert.Equal("MuMu 플레이어 Pro", EmulatorChoice.Name(s, HostOs.Mac));
    }

    [Theory]
    [InlineData("mumu", HostOs.Windows, EmulatorKind.MuMu)]
    [InlineData("bluestacks", HostOs.Windows, EmulatorKind.BlueStacks)]
    [InlineData("MuMu", HostOs.Mac, EmulatorKind.MuMuMac)]
    [InlineData("bluestacks", HostOs.Mac, EmulatorKind.BlueStacksMac)]
    [InlineData("ld", HostOs.Mac, EmulatorKind.MuMuMac)]          // 맥에는 LD 가 없다 → 기본
    [InlineData("nox", HostOs.Mac, EmulatorKind.MuMuMac)]         // 녹스도
    [InlineData("nox", HostOs.Windows, EmulatorKind.Nox)]
    [InlineData("memu", HostOs.Windows, EmulatorKind.Ld)]         // 모르는 글자 → 기본
    public void 고른_글자와_컴퓨터로_종류를_정한다(string id, HostOs os, EmulatorKind want)
    {
        var s = new AppSettings { Emulator = new EmulatorSettings { Kind = id, Index = -3, MuMuDir = " /Apps/MuMu.app " } };
        var options = EmulatorChoice.Options(s, os);
        Assert.Equal(want, options.Kind);
        Assert.Equal(0, options.Index);
        Assert.Equal("/Apps/MuMu.app", options.MuMuDir);
        Assert.Equal(want, EmulatorFactory.Create(options, new FakeHost()).Kind);
    }

    [Fact]
    public void 옛_설정_파일은_에뮬레이터_칸_없이도_읽힌다()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sxs-emu-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "settings.json");
            File.WriteAllText(file, """{"schema":1,"ldDir":"D:\\LD","emulator":null}""");
            var loaded = new SettingsStore(file).Load();
            Assert.NotNull(loaded.Emulator);
            Assert.Equal(EmulatorKind.Ld, EmulatorChoice.Options(loaded, HostOs.Windows).Kind);
            var store = new SettingsStore(file);
            store.Save(loaded with { Emulator = new EmulatorSettings { Kind = "mumu", Index = 1 } });
            Assert.Equal(new EmulatorSettings { Kind = "mumu", Index = 1 }, store.Load().Emulator);
            Assert.Contains("\"emulator\"", File.ReadAllText(file));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void 잠금_이름은_윈도우_맥이_같다()
    {
        Assert.Equal(EmulatorLock.Name(new EmulatorOptions { Kind = EmulatorKind.MuMu, Index = 1 }), EmulatorLock.Name(new EmulatorOptions { Kind = EmulatorKind.MuMuMac, Index = 1 }));
        Assert.Equal(EmulatorLock.Name(new EmulatorOptions { Kind = EmulatorKind.BlueStacks }), EmulatorLock.Name(new EmulatorOptions { Kind = EmulatorKind.BlueStacksMac }));
    }
}

public class MuMuMacEmulatorTests
{
    private const string App = "/Applications/MuMuPlayer Pro.app";
    private const string Adb = App + "/Contents/MacOS/MuMu Android Device.app/Contents/MacOS/tools/adb";
    private const string Tool = App + "/Contents/MacOS/mumutool";
    private const string Running = """{"errcode":0,"message":"","return":{"adb_port":16416,"index":0,"name":"MuMu","pid":29141,"state":"running","state_detail":{"enableScreen":true}}}""";

    private static (MuMuMacEmulator Emulator, FakeHost Host) Make(string? info = Running, bool tool = true)
    {
        var host = new FakeHost();
        host.Dirs.Add(App);
        host.File(Adb);
        if (tool) host.File(Tool);
        host.Answer = (exe, args) => exe == Tool && args == "info 0" ? info : exe == Adb && args.StartsWith("connect ", StringComparison.Ordinal) ? "connected to " + args[8..] : "";
        return (new MuMuMacEmulator(host, new EmulatorOptions { Kind = EmulatorKind.MuMuMac }), host);
    }

    [Fact]
    public void mumutool_답을_읽는다()
    {
        Assert.Equal(new MuMuMacInfo(true, 0, "running", 16416), MuMuMacInfo.Parse(Running));
        Assert.Equal(new MuMuMacInfo(true, 0, "stopped", null), MuMuMacInfo.Parse("""{"errcode":0,"return":{"index":0,"state":"stopped"}}"""));
        Assert.Equal(new MuMuMacInfo(true, 42001, null, null), MuMuMacInfo.Parse("""{"errcode":42001,"message":"RemoteWebServerError.invalidParams"}"""));
        Assert.Equal(new MuMuMacInfo(true, 0, "running", 5555), MuMuMacInfo.Parse("""{"adb_port":"5555","state":"running"}"""));
        Assert.Equal(MuMuMacInfo.None, MuMuMacInfo.Parse("Error: invalidPort"));
        Assert.Equal(MuMuMacInfo.None, MuMuMacInfo.Parse(""));
        Assert.Equal(MuMuMacInfo.None, MuMuMacInfo.Parse("[1]"));
        // 앞에 다른 글이 붙어 와도 json 부터 읽는다
        Assert.Equal(16384, MuMuMacInfo.Parse("warning\n{\"return\":{\"adb_port\":16384,\"state\":\"running\"}}").AdbPort);
    }

    [Fact]
    public void 앱_안의_adb_와_mumutool_을_찾는다()
    {
        var (emulator, _) = Make();
        Assert.Equal(new MuMuMacTools(App, Adb, Tool), emulator.FindTools());

        // 다른 판(중국판): 앱 이름 · 안쪽 앱 이름이 다르다
        var host = new FakeHost();
        const string other = "/Applications/MuMuPlayer.app";
        host.Dirs.Add(other);
        host.File(other + "/Contents/MacOS/MuMuEmulator.app/Contents/MacOS/tools/adb");
        Assert.Equal(other + "/Contents/MacOS/MuMuEmulator.app/Contents/MacOS/tools/adb", new MuMuMacEmulator(host, new EmulatorOptions()).FindTools().Adb);

        // 어디에도 없으면 앞이 비어 있다
        Assert.Equal(new MuMuMacTools(null, null, null), new MuMuMacEmulator(new FakeHost(), new EmulatorOptions()).FindTools());
    }

    [Fact]
    public async Task 포트를_mumutool_에서_받아_붙는다()
    {
        var (emulator, host) = Make();
        Assert.True(await emulator.IsRunningAsync());
        Assert.Null(await emulator.PrepareAsync());
        Assert.Contains($"{Adb} connect 127.0.0.1:16416", host.Runs);
        await emulator.KeyAsync(4);
        Assert.Contains($"{Adb} -s 127.0.0.1:16416 shell \"input keyevent 4\"", host.Runs);
    }

    [Theory]
    [InlineData(null, "MuMu 플레이어 Pro 가 꺼져 있어요")]
    [InlineData("""{"errcode":42001,"message":"x"}""", "MuMu 플레이어 Pro 에 0번 기기가 없어요")]
    [InlineData("""{"errcode":0,"return":{"state":"stopped"}}""", "MuMu 플레이어 Pro 에서 기기를 켜 주세요")]
    public async Task 꺼져_있으면_까닭을_말한다(string? info, string want)
    {
        var (emulator, host) = Make(info);
        Assert.False(await emulator.IsRunningAsync());
        Assert.Equal(want, await emulator.PrepareAsync());
        Assert.DoesNotContain(host.Runs, r => r.Contains("connect", StringComparison.Ordinal));
    }

    [Fact]
    public async Task mumutool_이_없으면_흔한_포트를_차례로_붙여_본다()
    {
        var (emulator, host) = Make(tool: false);
        host.Answer = (exe, args) => args == "connect 127.0.0.1:26624" ? "connected to 127.0.0.1:26624" : args.StartsWith("connect", StringComparison.Ordinal) ? "failed to connect to " + args[8..] : "";
        Assert.True(await emulator.IsRunningAsync());       // 모름 → 찍어 보고 안다
        Assert.Null(await emulator.PrepareAsync());
        Assert.Equal(["connect 127.0.0.1:16384", "connect 127.0.0.1:16416", "connect 127.0.0.1:26624"],
            host.Runs.Where(r => r.Contains("connect", StringComparison.Ordinal)).Select(r => r[(Adb.Length + 1)..]));
    }

    [Fact]
    public async Task 앱이_없으면_못_찾았다고_한다()
    {
        var emulator = new MuMuMacEmulator(new FakeHost(), new EmulatorOptions());
        Assert.Null(await emulator.IsRunningAsync());
        Assert.Equal("MuMu 플레이어 Pro 를 못 찾았어요 (응용 프로그램 폴더에 깔아 주세요)", await emulator.PrepareAsync());
    }

    [Fact]
    public async Task 앱_안에_adb_가_없으면_Homebrew_adb_를_쓴다()
    {
        var host = new FakeHost();
        host.Dirs.Add(App);
        host.File(Tool, "/opt/homebrew/bin/adb");
        host.Answer = (exe, args) => exe == Tool ? Running : "";
        var emulator = new MuMuMacEmulator(host, new EmulatorOptions());
        Assert.Null(await emulator.PrepareAsync());
        Assert.Contains("/opt/homebrew/bin/adb connect 127.0.0.1:16416", host.Runs);
    }
}

public class BlueStacksMacEmulatorTests
{
    private const string App = "/Applications/BlueStacks.app";
    private const string Adb = App + "/Contents/MacOS/hd-adb";
    private const string Ps = """
        /sbin/launchd
        /Applications/BlueStacks.app/Contents/MacOS/BlueStacks --instance Tiramisu64_1
        /Applications/BlueStacks.app/Contents/MacOS/hd-adb -s 127.0.0.1:5555 shell
        /Applications/BlueStacks.app/Contents/MacOS/BlueStacksHelper
        /Applications/BlueStacks.app/Contents/MacOS/BlueStacks
        """;

    private static (BlueStacksMacEmulator Emulator, FakeHost Host) Make(string ps = Ps, string[]? conf = null)
    {
        var host = new FakeHost();
        host.Dirs.Add(App);
        host.File(Adb);
        if (conf is not null) host.Texts[BlueStacksMacEmulator.ConfPath] = conf;
        host.Answer = (exe, args) => exe == "/bin/ps" ? ps : args.StartsWith("connect", StringComparison.Ordinal) ? "connected" : "";
        return (new BlueStacksMacEmulator(host, new EmulatorOptions { Kind = EmulatorKind.BlueStacksMac }), host);
    }

    [Fact]
    public void ps_에서_본체만_골라_창_이름을_꺼낸다()
    {
        Assert.Equal(["Tiramisu64_1", ""], BlueStacksMacEmulator.ParseInstances(Ps));
        Assert.Empty(BlueStacksMacEmulator.ParseInstances(""));
        Assert.Empty(BlueStacksMacEmulator.ParseInstances(null));
    }

    [Fact]
    public async Task 설정_파일의_포트로_붙는다()
    {
        string[] conf = ["bst.enable_adb_access=\"1\"", "bst.instance.Tiramisu64.adb_port=\"5555\"", "bst.instance.Tiramisu64_1.status.adb_port=\"5565\""];
        var (emulator, host) = Make(conf: conf);
        Assert.Equal(new BlueStacksMacTools(App, Adb, BlueStacksMacEmulator.ConfPath), emulator.FindTools());
        Assert.True(await emulator.IsRunningAsync());
        Assert.Null(await emulator.PrepareAsync());
        Assert.Contains($"{Adb} connect 127.0.0.1:5565", host.Runs);
    }

    [Fact]
    public async Task 설정_파일이_없으면_5555()
    {
        var (emulator, host) = Make();
        Assert.Null(await emulator.PrepareAsync());
        Assert.Contains($"{Adb} connect 127.0.0.1:5555", host.Runs);
    }

    [Fact]
    public async Task ADB_를_꺼_두었으면_켜라고_한다()
    {
        var (emulator, _) = Make(conf: ["bst.enable_adb_access=\"0\""]);
        Assert.Equal("블루스택 에어 설정 → 고급에서 「Android 디버그 브리지(ADB)」를 켜 주세요", await emulator.PrepareAsync());
    }

    [Fact]
    public async Task 꺼져_있으면_붙지_않는다()
    {
        var (emulator, host) = Make(ps: "/sbin/launchd\n");
        Assert.False(await emulator.IsRunningAsync());
        Assert.Equal("블루스택 에어가 꺼져 있어요", await emulator.PrepareAsync());
        Assert.DoesNotContain(host.Runs, r => r.Contains("connect", StringComparison.Ordinal));
    }

    [Fact]
    public void 몇_번째_창의_포트를_고른다()
    {
        var conf = BlueStacksConf.Parse(["bst.instance.A.adb_port=\"5555\"", "bst.instance.B.adb_port=\"5565\"", "bst.instance.C.adb_port=\"5575\""]);
        Assert.Equal(5575, BlueStacksMacEmulator.PickPort(conf, ["C", "A"], 0));
        Assert.Equal(5555, BlueStacksMacEmulator.PickPort(conf, ["C", "A"], 1));
        Assert.Equal(5565, BlueStacksMacEmulator.PickPort(conf, [], 1));
        Assert.Equal(5555, BlueStacksMacEmulator.PickPort(null, ["A"], 0));
    }
}

public class OcrImagesTests
{
    /// <summary>글자를 읽는 대신 받은 그림 크기를 적어 두는 가짜 엔진.</summary>
    private sealed class SizeEngine(string problem = "") : ITextEngine
    {
        public List<(int W, int H)> Seen { get; } = [];
        public string Problem { get; } = problem;

        public IReadOnlyList<TextLine> ReadLines(Picture image)
        {
            Seen.Add((image.Width, image.Height));
            return [new TextLine($"{image.Width}", 1, 2), new TextLine(" x ", 3, 4), new TextLine("", 5, 6)];
        }
    }

    [Fact]
    public void 키운_그림은_배율_더하기_여백()
    {
        var gray = new byte[] { 0, 255, 255, 0 };
        var big = OcrImages.Grow(2, 2, gray, 3);
        Assert.Equal((2 * 3 + 40, 2 * 3 + 40), (big.Width, big.Height));
        // 여백은 흰색 · 안쪽 왼쪽 위 칸은 검정 쪽
        Assert.Equal(255, big.Rgb[0]);
        int inner = (OcrImages.Pad * big.Width + OcrImages.Pad) * 3;
        Assert.True(big.Rgb[inner] < 80);
        Assert.Equal(big.Rgb[inner], big.Rgb[inner + 1]);
    }

    [Fact]
    public void 한_색_그림은_키워도_같은_색()
    {
        var frame = new Picture(900, 1600, Enumerable.Repeat((byte)90, 900 * 1600 * 3).ToArray());
        var claim = OcrImages.Claim(frame, 2);
        Assert.Equal((ClaimRules.Area.W * 2, ClaimRules.Area.H * 2), (claim.Width, claim.Height));
        Assert.All(claim.Rgb.Take(3000), v => Assert.Equal(90, v));
    }

    [Fact]
    public void 엔진_판_읽기는_윈도우_판과_같은_차례로_읽는다()
    {
        var frame = new Picture(900, 1600, new byte[900 * 1600 * 3]);
        var engine = new SizeEngine();
        var names = new EngineNameTextReader(engine).Read(frame, new Area(100, 200, 50, 20));
        Assert.Equal(5, names.Count);
        Assert.All(names, n => Assert.Matches(@"^\d+ x$", n));
        // 배율 3 · 2 · 4 · 2 · 4 (+ 둘레 6점 · 여백 40)
        Assert.Equal([62 * 3 + 40, 62 * 2 + 40, 62 * 4 + 40, 62 * 2 + 40, 62 * 4 + 40], engine.Seen.Select(s => s.W));

        engine.Seen.Clear();
        var field = new ShopField(new Area(10, 20, 30, 12), ShopInk.Dark);
        Assert.Equal(3, new EngineShopTextReader(engine).Read(frame, field).Count);
        Assert.Equal([30 * 3 + 40, 30 * 2 + 40, 30 * 4 + 40], engine.Seen.Select(s => s.W));
    }

    [Fact]
    public void 못_쓰는_엔진이면_읽지_않는다()
    {
        var frame = new Picture(900, 1600, new byte[900 * 1600 * 3]);
        var engine = new SizeEngine("글자 읽기를 못 켰어요");
        Assert.Empty(new EngineNameTextReader(engine).Read(frame, new Area(0, 0, 10, 10)));
        Assert.Null(new EngineClaimConfirmFinder(engine).Find(frame));
        Assert.Empty(engine.Seen);
        Assert.Equal("글자 읽기를 못 켰어요", new NoTextEngine("글자 읽기를 못 켰어요").Problem);
    }
}
