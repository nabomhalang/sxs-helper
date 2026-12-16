using Sxs.Core;
using Sxs.Core.Emulators;
using Xunit;

namespace Sxs.Tests;

/// <summary>설정의 「… 폴더」 줄: 에뮬레이터마다 고르기 · 한 단계 위아래도 맞춰 주기 · 엉뚱한 곳은 안 받기.</summary>
public sealed class EmulatorFolderTests
{
    private const string Ld = @"D:\Games\LDPlayer9", MuMu = @"D:\MuMuPlayer-12.0", Blue = @"D:\BlueStacks_nxt", Nox = @"D:\Nox";

    private static FakeHost Host()
    {
        var host = new FakeHost().File(Ld + @"\ld.exe", MuMu + @"\shell\adb.exe", MuMu + @"\shell\MuMuManager.exe", Blue + @"\HD-Adb.exe", Nox + @"\bin\nox_adb.exe");
        host.Dirs.UnionWith([Ld, MuMu, Blue, Nox]);
        return host;
    }

    [Theory]
    [InlineData(EmulatorKind.Ld, Ld, Ld)]
    [InlineData(EmulatorKind.Ld, Ld + @"\", Ld)]
    [InlineData(EmulatorKind.MuMu, MuMu, MuMu)]
    [InlineData(EmulatorKind.MuMu, MuMu + @"\shell", MuMu)]
    [InlineData(EmulatorKind.BlueStacks, Blue, Blue)]
    [InlineData(EmulatorKind.Nox, Nox, Nox)]
    [InlineData(EmulatorKind.Nox, Nox + @"\bin", Nox)]
    public void 고른_폴더를_쓸_폴더로_맞춘다(EmulatorKind kind, string picked, string want) => Assert.Equal(want, EmulatorFolder.Fix(Host(), kind, picked));

    [Theory]
    [InlineData(EmulatorKind.Ld, MuMu)]
    [InlineData(EmulatorKind.MuMu, Blue)]
    [InlineData(EmulatorKind.BlueStacks, Nox)]
    [InlineData(EmulatorKind.Nox, Ld)]
    [InlineData(EmulatorKind.BlueStacks, @"D:\")]
    [InlineData(EmulatorKind.BlueStacks, " ")]
    public void 다른_프로그램의_폴더는_안_받는다(EmulatorKind kind, string picked) => Assert.Null(EmulatorFolder.Fix(Host(), kind, picked));

    [Fact]
    public void 한_단계_위를_골라도_아래에서_찾는다()
    {
        var host = Host();
        host.Found[@"D:\Games|ld.exe"] = Ld + @"\ld.exe";
        Assert.Equal(Ld, EmulatorFolder.Fix(host, EmulatorKind.Ld, @"D:\Games"));
    }

    [Theory]
    [InlineData(EmulatorKind.Ld)]
    [InlineData(EmulatorKind.MuMu)]
    [InlineData(EmulatorKind.BlueStacks)]
    [InlineData(EmulatorKind.Nox)]
    [InlineData(EmulatorKind.MuMuMac)]
    [InlineData(EmulatorKind.BlueStacksMac)]
    public void 고른_곳은_그_에뮬레이터_칸에만_적히고_비우면_저절로_찾기로_돌아간다(EmulatorKind kind)
    {
        var settings = EmulatorFolder.With(new AppSettings(), kind, "/고른/곳");
        Assert.Equal("/고른/곳", EmulatorFolder.Given(settings, kind));
        EmulatorKind[] same = kind switch
        {
            EmulatorKind.MuMu or EmulatorKind.MuMuMac => [EmulatorKind.MuMu, EmulatorKind.MuMuMac],
            EmulatorKind.BlueStacks or EmulatorKind.BlueStacksMac => [EmulatorKind.BlueStacks, EmulatorKind.BlueStacksMac],
            _ => [kind],
        };
        Assert.All(Enum.GetValues<EmulatorKind>().Except(same), other => Assert.Equal("", EmulatorFolder.Given(settings, other)));
        Assert.Equal("", EmulatorFolder.Given(EmulatorFolder.With(settings, kind, null), kind));
    }

    [Fact]
    public void 고른_곳을_실제로_쓴다()
    {
        var options = new EmulatorOptions { LdDir = Ld, MuMuDir = MuMu, BlueStacksDir = Blue, NoxDir = Nox };
        Assert.Equal(Ld, EmulatorFolder.Locate(Host(), options with { Kind = EmulatorKind.Ld }));
        Assert.Equal(MuMu, EmulatorFolder.Locate(Host(), options with { Kind = EmulatorKind.MuMu }));
        Assert.Equal(Blue, EmulatorFolder.Locate(Host(), options with { Kind = EmulatorKind.BlueStacks }));
        Assert.Equal(Nox, EmulatorFolder.Locate(Host(), options with { Kind = EmulatorKind.Nox }));
        Assert.Null(EmulatorFolder.Locate(new FakeHost(), options with { Kind = EmulatorKind.Ld }));
    }
}
