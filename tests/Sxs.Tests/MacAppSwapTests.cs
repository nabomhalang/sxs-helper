using Sxs.Core.Updates;

namespace Sxs.Tests;

/// <summary>맥 앱 바꿔 끼우기의 파일 부분: 바뀌거나, 아니면 옛것이 그대로 남는다.</summary>
public sealed class MacAppSwapTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-tests-swap-" + Guid.NewGuid().ToString("N"));
    private readonly string _bundle;

    public MacAppSwapTests()
    {
        _bundle = Path.Combine(_dir, "소드 x 스태프 도우미.app");
        Make(_bundle, "옛것");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static void Make(string bundle, string text)
    {
        Directory.CreateDirectory(Path.Combine(bundle, "Contents"));
        File.WriteAllText(Path.Combine(bundle, "Contents", "Info.plist"), text);
    }

    private static string Read(string bundle) => File.ReadAllText(Path.Combine(bundle, "Contents", "Info.plist"));

    private string[] Stages() => Directory.GetDirectories(_dir, MacAppSwap.StagePrefix + "*");

    [Fact]
    public void NewOneTakesThePlaceAndTheOldOneIsKeptUntilRemoved()
    {
        string stage = MacAppSwap.NewStage(_bundle), fresh = Path.Combine(stage, "new", "a.app");
        Make(fresh, "새것");
        MacAppSwap.Swap(_bundle, fresh, stage);
        Assert.Equal("새것", Read(_bundle));
        Assert.Equal("옛것", Read(Path.Combine(stage, MacAppSwap.OldName)));
        MacAppSwap.Remove(stage);
        Assert.Empty(Stages());
        Assert.Equal("새것", Read(_bundle));
    }

    [Fact]
    public void WhenTheNewOneIsMissingTheOldOneComesBack()
    {
        string stage = MacAppSwap.NewStage(_bundle);
        Assert.ThrowsAny<IOException>(() => MacAppSwap.Swap(_bundle, Path.Combine(stage, "없음.app"), stage));
        Assert.Equal("옛것", Read(_bundle));
    }

    [Fact]
    public void AskingWhetherItCanLeavesNothingBehind()
    {
        Assert.Null(MacAppSwap.WhyNot(_bundle));
        Assert.Empty(Stages());
        Assert.NotNull(MacAppSwap.WhyNot(null));
        Assert.NotNull(MacAppSwap.WhyNot("/private/var/folders/x/AppTranslocation/ABC/d/a.app"));
        Assert.NotNull(MacAppSwap.WhyNot(Path.Combine(_bundle, "Contents", "Info.plist", "a.app")));      // 폴더를 만들 수 없는 곳 (파일 속)
    }

    [Fact]
    public void OnlyOldLeftoversOfOursAreSwept()
    {
        string old = MacAppSwap.NewStage(_bundle), recent = MacAppSwap.NewStage(_bundle), other = Path.Combine(_dir, ".다른것");
        Directory.CreateDirectory(other);
        var now = DateTime.UtcNow;
        Directory.SetLastWriteTimeUtc(old, now.AddHours(-2));
        Directory.SetLastWriteTimeUtc(other, now.AddHours(-2));
        MacAppSwap.Sweep(_bundle, now);
        Assert.False(Directory.Exists(old));
        Assert.True(Directory.Exists(recent) && Directory.Exists(other) && Directory.Exists(_bundle));
        MacAppSwap.Remove(other);        // 우리 이름이 아니면 안 지운다
        Assert.True(Directory.Exists(other));
        MacAppSwap.Sweep(null, now);
    }
}
