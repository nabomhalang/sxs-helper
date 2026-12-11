using Sxs.Core;
using Sxs.Core.Emulators;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>남기라는 화면을 적어 두기만 하는 가짜 (파일 없음). Fail 이 있으면 그 예외를 낸다.</summary>
internal sealed class RecordingUnknown : IUnknownScreens
{
    public List<Picture> Saved { get; } = [];
    public Exception? Fail { get; init; }
    public int Calls { get; private set; }

    public string? Save(Picture frame)
    {
        Calls++;
        if (Fail is not null) throw Fail;
        Saved.Add(frame);
        return $"u-{Saved.Count}.png";
    }
}

/// <summary>모르는 화면 모으기: 몸통이 언제 남기는지 (PowerShell 판 lib/runner.ps1 과 같게).</summary>
public class UnknownCollectTests
{
    private static readonly GameData Data = GameData.Load(Paint.DataDir);
    private static readonly ScreenTable Table = Data.Table("haesingung");
    private static readonly Atlas Map = Atlas.Load(Path.Combine(Paint.DataDir, "atlas"));
    private static readonly DateTime Start = new(2026, 1, 1, 9, 0, 0);

    private static Picture Screen(params string[] refs)
    {
        var frame = Paint.Blank();
        foreach (var name in refs) frame = frame.With(Table.Templates[name], Table.Pos[name].X, Table.Pos[name].Y);
        return frame;
    }

    private static Picture AtlasScreen(string id)
    {
        var frame = Paint.Blank();
        foreach (var piece in Map.Get(id)!.Need) frame = frame.With(piece.Picture, piece.X, piece.Y);
        return frame;
    }

    /// <summary>수락 화면 (내 노란 이름이 1번 칸에 보임 → 블랙리스트 없이 바로 수락).</summary>
    private static readonly Picture Accept = Screen("accept_btn", "decline_btn").WithRect(4 + 225, 1118, 217, 108, 245, 200, 60);
    private static readonly Picture Result = Screen("result_btn", "back_btn");
    private static readonly Picture Dark = Paint.Blank();
    private static readonly Picture Light = Paint.Blank(r: 210, g: 205, b: 190);

    private sealed class Rig
    {
        public ScriptEmulator Emulator { get; } = new();
        public VirtualClock Clock { get; } = new(Start);
        public ListRunLog Log { get; } = new();
        public IUnknownScreens? Unknown { get; init; }
        public Atlas? Atlas { get; init; } = Map;

        /// <summary>시작부터 지난 초 → 그때 화면.</summary>
        public Func<double, Picture> Show { get; init; } = _ => Dark;

        /// <summary>이만큼(초) 지나면 멈춰 달라고 한다.</summary>
        public double StopAt { get; init; } = 45;

        public List<(double At, string Line)> Saves { get; } = [];

        public async Task Run(RunOptions options)
        {
            Emulator.BeforeCapture = _ => Emulator.Now = Show((Clock.Now - Start).TotalSeconds);
            await DungeonRunner.Create(Data, "haesingung", "hard", options, new RunParts
            {
                Emulator = Emulator,
                Clock = Clock,
                Random = new SystemRandom(1),
                Log = Log,
                StopRequested = () => (Clock.Now - Start).TotalSeconds >= StopAt,
                Atlas = Atlas,
                Unknown = Unknown,
            }).RunAsync();
        }

        public List<string> Said => Log.Lines.Select(l => l[16..]).ToList();
    }

    private static readonly RunOptions Collect = new() { CollectAfterSec = 30 };

    [Fact]
    public async Task 판_밖에서_모르는_화면이_30초_그대로면_한_장_남긴다()
    {
        var unknown = new RecordingUnknown();
        var rig = new Rig { Unknown = unknown };
        await rig.Run(Collect);

        Assert.Single(unknown.Saved);
        Assert.Same(Dark, unknown.Saved[0]);
        Assert.Contains("모르는 화면이 30초째 그대로라 한 장 남겼어요: u-1.png", rig.Said);
        Assert.Equal("멈춰 달라는 요청이 와서 멈춰요", rig.Said[^1]);
    }

    [Fact]
    public async Task 판_안의_모르는_화면은_남기지_않고_판이_끝나면_다시_모은다()
    {
        // 수락 → 40초 전투(모르는 화면) → 결과 → 다시 모르는 화면 48초
        var unknown = new RecordingUnknown();
        var rig = new Rig
        {
            Unknown = unknown,
            Show = t => t < 1 ? Accept : t < 41 ? Dark : t < 44 ? Result : Light,
            StopAt = 92,
        };
        await rig.Run(Collect);

        Assert.Same(Light, Assert.Single(unknown.Saved));
        int accept = rig.Said.FindIndex(l => l.StartsWith("매칭 성공", StringComparison.Ordinal));
        int saved = rig.Said.FindIndex(l => l.StartsWith("모르는 화면이 30초째", StringComparison.Ordinal));
        Assert.True(accept >= 0 && saved > accept, string.Join(" / ", rig.Said));
        Assert.Contains(rig.Said, l => l.StartsWith("결과 화면", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 같은_화면은_한_번만_남기고_바뀌면_다시_센다()
    {
        var unknown = new RecordingUnknown();
        var rig = new Rig { Unknown = unknown, Show = t => t < 40 ? Dark : Light, StopAt = 85 };
        await rig.Run(Collect);

        Assert.Equal(2, unknown.Saved.Count);
        Assert.Same(Dark, unknown.Saved[0]);
        Assert.Same(Light, unknown.Saved[1]);
    }

    [Fact]
    public async Task 바뀐_화면은_처음부터_다시_센다()
    {
        // 20초마다 바뀌면 30초를 못 채운다
        var unknown = new RecordingUnknown();
        var rig = new Rig { Unknown = unknown, Show = t => (int)(t / 20) % 2 == 0 ? Dark : Light, StopAt = 100 };
        await rig.Run(Collect);
        Assert.Empty(unknown.Saved);
    }

    [Fact]
    public async Task 지도에_있는_화면은_남기지_않는다()
    {
        var unknown = new RecordingUnknown();
        var rig = new Rig { Unknown = unknown, Atlas = Map, Show = _ => AtlasScreen("notice") };
        await rig.Run(Collect);

        Assert.Empty(unknown.Saved);
        Assert.Contains("지금 화면: 공지 · 던전 매크로가 쓰는 화면이 아니라 기다려요", rig.Said);
    }

    [Fact]
    public async Task 아는_화면이_안_나와서_멈출_때_그_화면을_남긴다()
    {
        var unknown = new RecordingUnknown();
        var rig = new Rig { Unknown = unknown, StopAt = 999 };
        await rig.Run(Collect with { IdleLimitMin = 1 });

        Assert.Equal(
            [
                "모르는 화면이 30초째 그대로라 한 장 남겼어요: u-1.png",
                "멈추게 한 화면을 남겼어요: u-2.png",
                "아는 화면이 1분 동안 안 나와서 멈춰요",
            ],
            rig.Said.Skip(rig.Said.Count - 3));
    }

    [Fact]
    public async Task 화면_지도가_없으면_모으지_않는다()
    {
        // 지도가 없으면 퀘스트 · 길드 같은 아는 화면까지 모르는 화면이 된다
        var unknown = new RecordingUnknown();
        var rig = new Rig { Unknown = unknown, Atlas = null, StopAt = 999 };
        await rig.Run(Collect with { IdleLimitMin = 1 });

        Assert.Equal(0, unknown.Calls);
        Assert.Contains("  (화면 지도가 없어서 모르는 화면은 안 모아요)", rig.Said);
    }

    [Fact]
    public async Task 끄면_아무것도_남기지_않는다()
    {
        var unknown = new RecordingUnknown();
        var rig = new Rig { Unknown = unknown, StopAt = 999 };
        await rig.Run(new RunOptions { IdleLimitMin = 1 });

        Assert.Equal(0, unknown.Calls);
        Assert.Equal("아는 화면이 1분 동안 안 나와서 멈춰요", rig.Said[^1]);
    }

    [Fact]
    public async Task 남기다_오류가_나도_매크로는_계속_돈다()
    {
        var unknown = new RecordingUnknown { Fail = new IOException("디스크가 꽉 찼어요") };
        var rig = new Rig { Unknown = unknown, Show = t => t < 40 ? Dark : Light, StopAt = 85 };
        await rig.Run(Collect);

        Assert.Equal(1, unknown.Calls);      // 한 번 실패하면 이번 판에는 더 안 모은다
        Assert.Single(rig.Said, "모르는 화면을 남기지 못해서 이번엔 더 안 모아요 (디스크가 꽉 찼어요)");
        Assert.Equal("멈춰 달라는 요청이 와서 멈춰요", rig.Said[^1]);
    }

    [Fact]
    public async Task 진짜로_남기면_멈출_때의_같은_화면은_다시_안_남긴다()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sxs-unknown-" + Guid.NewGuid().ToString("N"));
        try
        {
            var rig = new Rig { StopAt = 999, Unknown = new UnknownScreens(dir, new VirtualClock(Start)) };
            await rig.Run(Collect with { IdleLimitMin = 1 });

            Assert.Contains("모르는 화면이 30초째 그대로라 한 장 남겼어요: u-20260101-090000.png", rig.Said);
            Assert.DoesNotContain(rig.Said, l => l.StartsWith("멈추게 한 화면", StringComparison.Ordinal));
            Assert.Equal(["u-20260101-090000.png", "u-20260101-090000.thumb.png"], Directory.GetFiles(dir).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}

/// <summary>모르는 화면을 파일로 남기는 쪽.</summary>
public sealed class UnknownScreensTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-unknown-" + Guid.NewGuid().ToString("N"));
    private readonly VirtualClock _clock = new(new DateTime(2026, 12, 11, 9, 30, 0));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private UnknownScreens Store() => new(_dir, _clock);

    private void Later(int seconds) => _clock.Advance(seconds * 1000);

    [Fact]
    public void 줄인_그림은_칸마다_평균_색()
    {
        // 왼쪽 절반 흰색 · 오른쪽 절반 검은색, 맨 위 10줄은 빨강
        var frame = Paint.Blank(r: 0, g: 0, b: 0).WithRect(0, 0, 450, 1600, 255, 255, 255).WithRect(0, 0, 900, 10, 200, 0, 0);
        var thumb = UnknownScreens.Thumb(frame);

        Assert.Equal((90, 160), (thumb.Width, thumb.Height));
        byte[] Px(int x, int y) => thumb.Rgb.AsSpan((y * 90 + x) * 3, 3).ToArray();
        Assert.Equal([255, 255, 255], Px(0, 80));
        Assert.Equal([0, 0, 0], Px(89, 80));
        Assert.Equal([200, 0, 0], Px(50, 0));
        Assert.True(UnknownScreens.Alike(thumb, UnknownScreens.Thumb(frame.WithRect(400, 700, 20, 20, 0, 0, 0))));      // 작은 점 하나는 같은 화면
        Assert.False(UnknownScreens.Alike(thumb, UnknownScreens.Thumb(Paint.Blank())));
    }

    [Fact]
    public void 같은_화면은_한_장만_남기고_다시_켜도_기억한다()
    {
        var store = Store();
        var dark = Paint.Blank();
        Assert.Equal(0, store.Count());
        Assert.Equal("u-20261211-093000.png", store.Save(dark));
        Later(5);
        Assert.Null(store.Save(dark.WithRect(100, 100, 10, 10, 255, 255, 255)));
        Assert.Null(Store().Save(dark));     // 새로 켜도 남겨 둔 줄인 그림을 읽는다

        var light = Paint.Blank(r: 210, g: 205, b: 190);
        Assert.Equal("u-20261211-093005.png", Store().Save(light));
        Assert.Equal(2, store.Count());

        var back = Picture.Load(Path.Combine(_dir, "u-20261211-093000.png"));
        Assert.Equal(dark.Rgb, back.Rgb);
        Assert.True(File.Exists(Path.Combine(_dir, "u-20261211-093000.thumb.png")));
    }

    [Fact]
    public void 하루_한도를_넘으면_남기지_않고_다음_날엔_다시_남긴다()
    {
        Directory.CreateDirectory(_dir);
        for (int i = 0; i < UnknownScreens.PerDay; i++) File.WriteAllBytes(Path.Combine(_dir, $"u-20261211-08{i / 60:D2}{i % 60:D2}.png"), []);
        var store = Store();
        Assert.Null(store.Save(Paint.Noise(900, 1600, 1)));
        Assert.Equal(UnknownScreens.PerDay, store.Count());

        Later(24 * 3600);
        Assert.Equal("u-20261212-093000.png", store.Save(Paint.Noise(900, 1600, 1)));
    }

    [Fact]
    public void 전체_한도를_넘으면_남기지_않는다()
    {
        Directory.CreateDirectory(_dir);
        for (int i = 0; i < UnknownScreens.Total; i++) File.WriteAllBytes(Path.Combine(_dir, $"u-202611{1 + i / 40:D2}-0000{i % 40:D2}.png"), []);
        Assert.Null(Store().Save(Paint.Noise(900, 1600, 2)));
    }

    [Fact]
    public void 못_읽는_줄인_그림은_건너뛰고_폴더가_없으면_0장()
    {
        Assert.Equal(0, Store().Count());
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "u-20261210-000000.thumb.png"), "not png");
        Assert.NotNull(Store().Save(Paint.Blank()));
    }
}
