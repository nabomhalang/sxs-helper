using Sxs.Core;

namespace Sxs.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-tests-" + Guid.NewGuid().ToString("N"));
    private string File_ => Path.Combine(_dir, "nested", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void 파일이_없으면_기본값()
    {
        var s = new SettingsStore(File_).Load();
        Assert.Equal(1, s.Schema);
        Assert.Null(s.LastRunVersion);
        Assert.Null(s.LastUpdateCheck);
        Assert.True(s.CheckUpdatesOnStart);
    }

    [Fact]
    public void 쓴_것을_그대로_읽는다()
    {
        var store = new SettingsStore(File_);
        var when = new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.FromHours(9));
        store.Save(new AppSettings { LastRunVersion = "0.0.1", LastUpdateCheck = when, CheckUpdatesOnStart = false });

        var back = new SettingsStore(File_).Load();
        Assert.False(back.CheckUpdatesOnStart);
        Assert.Equal("0.0.1", back.LastRunVersion);
        Assert.Equal(when, back.LastUpdateCheck);
    }

    [Fact]
    public void 이어서_도는_채집에서_고른_것이_남는다()
    {
        Assert.False(new SettingsStore(File_).Load().GatherChain);
        Assert.Equal(Sxs.Core.Gather.GatherRoutes.Default, new SettingsStore(File_).Load().GatherRoute);

        new SettingsStore(File_).Save(new AppSettings { GatherChain = true, GatherRoute = "" });        // 빈 글 = 다 끔 (처음 값으로 돌아가면 안 된다)
        var back = new SettingsStore(File_).Load();
        Assert.True(back.GatherChain);
        Assert.Equal("", back.GatherRoute);

        File.WriteAllText(File_, """{ "schema": 1, "gatherOff": "rare" }""");        // 이 칸이 없던 옛 설정
        Assert.Equal(Sxs.Core.Gather.GatherRoutes.Default, new SettingsStore(File_).Load().GatherRoute);
    }

    [Fact]
    public void 저장하면_폴더를_만들고_임시_파일을_안_남긴다()
    {
        new SettingsStore(File_).Save(new AppSettings { LastRunVersion = "0.0.2" });
        Assert.True(File.Exists(File_));
        Assert.Equal(["settings.json"], Directory.GetFiles(Path.GetDirectoryName(File_)!).Select(Path.GetFileName));
    }

    [Fact]
    public void 깨진_파일이면_기본값으로_켜지고_옆에_옮겨_둔다()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, "{ 이건 json 이 아니에요");

        var store = new SettingsStore(File_);
        var s = store.Load();

        Assert.Null(s.LastRunVersion);
        Assert.Equal(File_ + ".bad", store.QuarantinedFile);
        Assert.True(File.Exists(File_ + ".bad"));
        Assert.False(File.Exists(File_));
    }

    [Fact]
    public void 모르는_칸이_있어도_읽는다()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, """{ "schema": 1, "lastRunVersion": "0.0.1", "나중에_생길_칸": true }""");
        var s = new SettingsStore(File_).Load();
        Assert.Equal("0.0.1", s.LastRunVersion);
        Assert.True(s.CheckUpdatesOnStart);   // 옛 파일에 없는 칸은 기본값
    }

    [Fact]
    public void 자료_폴더는_환경_변수로_돌릴_수_있다()
    {
        var before = Environment.GetEnvironmentVariable(AppPaths.DataDirVariable);
        try
        {
            Environment.SetEnvironmentVariable(AppPaths.DataDirVariable, _dir);
            Assert.Equal(Path.GetFullPath(_dir), AppPaths.DataRoot);
            Assert.Equal(Path.Combine(Path.GetFullPath(_dir), "settings.json"), AppPaths.SettingsFile);

            Environment.SetEnvironmentVariable(AppPaths.DataDirVariable, null);
            Assert.EndsWith(AppPaths.AppId, AppPaths.DataRoot);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppPaths.DataDirVariable, before);
        }
    }

    [Fact]
    public void 옛_버전이_적은_파일도_그대로_읽힌다()
    {
        // 0.0.8 이 적던 꼴 (던전 칸 · LD 폴더 칸이 없다)
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, """
            {
              "schema": 1,
              "lastRunVersion": "0.0.8",
              "checkUpdatesOnStart": false,
              "lastUpdateCheck": "2026-12-10T12:40:11.5+09:00"
            }
            """);
        var store = new SettingsStore(File_);
        var s = store.Load();
        Assert.Null(store.QuarantinedFile);
        Assert.Equal("0.0.8", s.LastRunVersion);
        Assert.False(s.CheckUpdatesOnStart);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 12, 40, 11, 500, TimeSpan.FromHours(9)), s.LastUpdateCheck);
        Assert.Equal(new DungeonSettings(), s.Dungeon);
        Assert.Null(s.LdDir);
        Assert.Equal(AppSettings.DefaultLdDir, s.LdDirOrDefault);
    }

    [Fact]
    public void 던전_설정과_LD_폴더를_적고_읽는다()
    {
        var store = new SettingsStore(File_);
        var dungeon = new DungeonSettings { DungeonId = "gisinsan", DifficultyId = "normal", MaxHours = 0, MaxCycles = 50, Breaks = false, ClaimReward = true };
        store.Save(new AppSettings { Dungeon = dungeon, LdDir = @"D:\LDPlayer\LDPlayer9" });
        var back = new SettingsStore(File_).Load();
        Assert.Equal(dungeon, back.Dungeon);
        Assert.Equal(@"D:\LDPlayer\LDPlayer9", back.LdDirOrDefault);
    }

    [Theory]
    [InlineData("""{ "dungeon": null }""")]
    [InlineData("""{ "dungeon": {} }""")]
    [InlineData("""{ "dungeon": { "claimReward": false, "모르는칸": 1 }, "나중에_생길_칸": true, "ldDir": "  " }""")]
    public void 던전_칸이_비었거나_모르는_칸이_있어도_기본값으로_읽힌다(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, json);
        var store = new SettingsStore(File_);
        var s = store.Load();
        Assert.Null(store.QuarantinedFile);
        Assert.Equal(new DungeonSettings(), s.Dungeon);
        Assert.Equal(AppSettings.DefaultLdDir, s.LdDirOrDefault);
    }
}
