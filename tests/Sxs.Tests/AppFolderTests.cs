using Sxs.Core;

namespace Sxs.Tests;

/// <summary>앱이 띄운 프로그램(adb 서버)은 앱의 작업 폴더를 이어받고 앱보다 오래 산다 → 앱 폴더 안에 서 있으면 다시 깔기가 막힌다.</summary>
public sealed class AppFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("sxs-app-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Dir(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    [Fact]
    public void 앱_폴더_안에_서_있으면_나가야_한다()
    {
        string app = Dir("current");
        Assert.True(AppFolder.Holds(app, app));
        Assert.True(AppFolder.Holds(app + Path.DirectorySeparatorChar, app));
        Assert.True(AppFolder.Holds(Dir(Path.Combine("current", "data")), app + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void 깔린_앱은_한_칸_위도_앱_폴더다()
    {
        string app = Dir("current");
        Assert.False(AppFolder.Holds(_root, app));                  // 묶어만 둔 것 — 위 폴더는 남의 것
        File.WriteAllText(Path.Combine(_root, "Update.exe"), "");
        Assert.True(AppFolder.Holds(_root, app));
        Assert.True(AppFolder.Holds(Dir("packages"), app));
    }

    [Fact]
    public void 다른_곳에_서_있으면_그대로_둔다()
    {
        string app = Dir("current");
        Assert.False(AppFolder.Holds(Dir("current-2"), app));       // 이름이 앞만 같은 옆 폴더
        Assert.False(AppFolder.Holds(Path.GetTempPath(), app));
    }
}
