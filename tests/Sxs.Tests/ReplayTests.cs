using Sxs.Core.Run;

namespace Sxs.Tests;

public class ReplayEmulatorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-replay-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _said = [];

    public ReplayEmulatorTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Frame(string name, int seed, int cut = 0)
    {
        byte[] png = Paint.Png(Paint.Noise(90, 160, seed), alpha: true);
        string path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, cut > 0 ? png[..^cut] : png);
        return path;
    }

    [Fact]
    public async Task 한_장을_두_번씩_보여_주고_다_보여_주면_마지막_장에_머문다()
    {
        Frame("f00002.png", 2);
        Frame("f00001.png", 1);
        Frame("f00010.png", 3);
        var files = ReplayEmulator.FilesIn(_dir);
        Assert.Equal(["f00001.png", "f00002.png", "f00010.png"], files.Select(Path.GetFileName));
        var replay = new ReplayEmulator(files, _said.Add);

        var seen = new List<byte>();
        for (int i = 0; i < 6; i++)
        {
            Assert.False(replay.Ended);
            seen.Add((await replay.CaptureAsync()).Picture!.Rgb[0]);
        }
        Assert.Equal((seen[0], seen[2], seen[4]), (seen[1], seen[3], seen[5]));
        Assert.Equal(3, seen.Distinct().Count());

        // 일곱 번째부터: 끝났다고 알리고 마지막 장을 계속 준다
        byte last = (await replay.CaptureAsync()).Picture!.Rgb[0];
        Assert.True(replay.Ended);
        Assert.Equal(seen[5], last);
        Assert.Equal(last, (await replay.CaptureAsync()).Picture!.Rgb[0]);
    }

    [Fact]
    public async Task 누르기는_보내지_않고_어느_화면에서였는지와_함께_적는다()
    {
        var replay = new ReplayEmulator([Frame("a.png", 1), Frame("b.png", 2)], _said.Add);
        Assert.True(await replay.PressAsync(1, 2, 3, 4, 90));       // 아직 안 찍었으면 첫 장
        await replay.CaptureAsync();
        await replay.CaptureAsync();
        Assert.True(await replay.KeyAsync(4));                       // 두 번 찍은 뒤에도 아직 첫 장
        await replay.CaptureAsync();
        Assert.Equal("", await replay.ShellAsync("wm size"));        // 세 번째 찍은 뒤는 둘째 장
        for (int i = 0; i < 5; i++) await replay.CaptureAsync();
        await replay.KeyAsync(4);                                    // 다 보여 준 뒤에는 마지막 장
        Assert.Equal(
            ["  (시험) a.png · input swipe 1 2 3 4 90", "  (시험) a.png · input keyevent 4", "  (시험) b.png · wm size", "  (시험) b.png · input keyevent 4"],
            _said);
    }

    [Fact]
    public async Task 끝이_잘린_그림은_아무_화면도_아닌_그림으로_보여_준다()
    {
        string cut = Frame("a.png", 1, cut: 3000);
        int captures = 0;
        var replay = new ReplayEmulator([cut, Frame("b.png", 2)], _said.Add, () => captures++);
        var shot = await replay.CaptureAsync();
        Assert.True(shot.Ok);
        Assert.Equal((900, 1600), (shot.Picture!.Width, shot.Picture.Height));
        Assert.Equal([cut], replay.Unreadable);
        await replay.CaptureAsync();
        Assert.Equal([cut], replay.Unreadable);
        Assert.Equal(2, captures);
    }

    [Fact]
    public async Task 방금_보여_준_화면의_파일을_알려_준다()
    {
        string a = Frame("f00001.png", seed: 1);
        string b = Frame("f00002.png", seed: 2);
        var replay = new ReplayEmulator([a, b], _ => { });
        Assert.Null(replay.CurrentFile);
        await replay.CaptureAsync();
        Assert.Equal(a, replay.CurrentFile);
        await replay.CaptureAsync();
        Assert.Equal(a, replay.CurrentFile);
        await replay.CaptureAsync();
        Assert.Equal(b, replay.CurrentFile);
        for (int i = 0; i < 5; i++) await replay.CaptureAsync();
        Assert.Equal(b, replay.CurrentFile);        // 다 보여 준 뒤에는 마지막 장
    }

    [Fact]
    public void 화면_파일은_PowerShell_판과_같은_순서로_보여_준다()
    {
        // 윈도우 PowerShell 의 Sort-Object Name 이 낸 순서 (붙임표는 건너뛰고 · 기호 → 숫자 → 글자)
        string[] want =
        [
            "arena_back.png", "arena_back_b.png", "arena_back2.png", "arena_back2_b.png", "c_class.png", "char_a.png",
            "daily-0088.png", "daily-0094.png", "f00001.png", "F00002.png", "f00010.png",
            "list.png", "list2.png", "list-bottom.png", "list-bottom-back.png", "list-open.png", "list-top.png", "list-top2.png", "list-top-back.png",
            "map.png", "map-exit.png", "note2.png", "note-menu.png", "solo-01.png", "solo-11.png", "t-daily.png",
        ];
        var shuffled = want.OrderBy(n => n.GetHashCode(StringComparison.Ordinal)).ThenBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(want, shuffled.OrderBy(n => n, ReplayEmulator.NameOrder));
        Assert.Equal(want, want.Reverse().OrderBy(n => n, ReplayEmulator.NameOrder));
        foreach (var name in want) File.WriteAllBytes(Path.Combine(_dir, name), [1]);
        Assert.Equal(want, ReplayEmulator.FilesIn(_dir).Select(Path.GetFileName));
    }

    [Fact]
    public void 화면이_없으면_만들지_않는다()
    {
        Assert.Throws<ArgumentException>(() => new ReplayEmulator([], _said.Add));
    }

    [Fact]
    public void 기록_줄은_PowerShell_판과_같은_꼴이다()
    {
        var log = new ListRunLog();
        log.Line(new DateTime(2026, 12, 10, 8, 5, 9), "시작해요 (LD플레이어)");
        Assert.Equal(["12-10 08:05:09  시작해요 (LD플레이어)"], log.Lines);
    }
}
