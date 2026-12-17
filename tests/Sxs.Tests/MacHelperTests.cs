using Sxs.Core;
using Sxs.Core.Mac;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>맥 일꾼과 주고받기 — 리눅스 · 맥에서 셸 스크립트를 가짜 일꾼으로 쓴다 (윈도우에서는 넘긴다).</summary>
public sealed class MacHelperTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sxs-helper-test").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Fake(string body)
    {
        string path = Path.Combine(_dir, "fake-" + Guid.NewGuid().ToString("N")[..8]);
        File.WriteAllText(path, "#!/bin/sh\n" + body);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    private static Picture Tiny() => new(2, 1, [255, 255, 255, 0, 0, 0]);

    private static bool Until(Func<bool> ok)
    {
        for (int i = 0; i < 200; i++)
        {
            if (ok()) return true;
            Thread.Sleep(20);
        }
        return ok();
    }

    [Fact]
    public void 그림_한_장에_답_한_줄()
    {
        if (OperatingSystem.IsWindows()) return;
        // 받은 글이 PNG 의 base64 인지도 본다 (iVBOR = PNG 머리)
        using var engine = new MacTextEngine(Fake("""
            while IFS= read -r line; do
              case "$line" in
                iVBOR*) echo '{"lines":[{"text":"소드 스태프","x":12.4,"y":30},{"text":"1,250","x":5,"y":80}]}' ;;
                *) echo '{"error":"그림이 아님"}' ;;
              esac
            done
            """));
        var lines = engine.ReadLines(Tiny());
        Assert.Equal(["소드 스태프", "1,250"], lines.Select(l => l.Text));
        Assert.Equal((12, 30), (lines[0].X, lines[0].Y));
        Assert.Equal("", engine.Problem);
        Assert.Equal(2, engine.ReadLines(Tiny()).Count);      // 같은 일꾼으로 또
    }

    [Fact]
    public void 죽은_일꾼은_한_번_다시_켠다()
    {
        if (OperatingSystem.IsWindows()) return;
        string mark = Path.Combine(_dir, "started");
        using var engine = new MacTextEngine(Fake($$"""
            if [ ! -f '{{mark}}' ]; then touch '{{mark}}'; read -r line; exit 3; fi
            while IFS= read -r line; do echo '{"lines":[{"text":"다시","x":1,"y":1}]}'; done
            """));
        Assert.Equal("다시", Assert.Single(engine.ReadLines(Tiny())).Text);
        Assert.Equal("", engine.Problem);
    }

    /// <summary>끝낸 뒤에 온 줄 때문에 앱이 꺼지면 안 된다 (12-17 시험 돌리다 실제로 꺼졌다).</summary>
    [Fact]
    public void 쉬지_않고_답하는_일꾼을_끝내도_앱은_멀쩡하다()
    {
        if (OperatingSystem.IsWindows()) return;
        string chatty = Fake("while :; do echo '{\"lines\":[]}'; done\n");
        for (int i = 0; i < 4; i++)
        {
            var engine = new MacTextEngine(chatty);
            Assert.Empty(engine.ReadLines(Tiny()));
            engine.Dispose();
        }
        Thread.Sleep(200);      // 읽는 스레드가 남은 줄을 다 넣을 때까지
    }

    [Fact]
    public void 계속_죽으면_까닭()
    {
        if (OperatingSystem.IsWindows()) return;
        using var engine = new MacTextEngine(Fake("exit 1\n"));
        Assert.Empty(engine.ReadLines(Tiny()));
        Assert.Contains("답하지 않아요", engine.Problem);
    }

    [Fact]
    public void 파일이_없으면_까닭()
    {
        using var engine = new MacTextEngine(Path.Combine(_dir, "없음"));
        Assert.Contains("못 찾았어요", engine.Problem);
        Assert.Empty(engine.ReadLines(Tiny()));
        using var chat = new MacChat(Path.Combine(_dir, "없음"));
        Assert.Contains("못 찾았어요", chat.Problem);
    }

    [Theory]
    [InlineData("{\"error\":\"그림을 못 풀었어요\"}")]
    [InlineData("[]")]
    [InlineData("쓰레기")]
    [InlineData("{\"lines\":[{\"x\":1},3,null]}")]
    public void 이상한_답은_빈_목록(string json) => Assert.Empty(MacTextEngine.Parse(json));

    private const string StateLine =
        """{"accessibility":true,"asked":false,"bar":true,"barError":"까닭","countdown":2,"enter":true,"ev":"state","last":"21:04:09 · 보냈어요","lastVerdict":"press","pickDone":"","pickError":"","picking":false,"saveError":"","screen":false,"sent":3,"settingsPath":"/x/mac-chat.json","skipped":1,"spots":[{"app":"BlueStacks Air","label":"BlueStacks Air · 16:9 화면","ok":true}]}""";

    [Fact]
    public async Task 채팅_상태와_시킬_일()
    {
        if (OperatingSystem.IsWindows()) return;
        string log = Path.Combine(_dir, "ops");
        using var chat = new MacChat(Fake($$"""
            echo '이상한 줄'
            echo '{{StateLine}}'
            while IFS= read -r line; do
              printf '%s\n' "$line" >> '{{log}}'
              case "$line" in *diag*) echo '{"ev":"diag","text":"진단 글"}' ;; esac
            done
            """));
        int changed = 0;
        chat.Changed += () => Interlocked.Increment(ref changed);
        Assert.True(Until(() => chat.State.EnterSend));
        var s = chat.State;
        Assert.True(s.Accessibility);
        Assert.False(s.Screen);
        Assert.False(s.Permitted);
        Assert.Equal(2, s.Countdown);
        Assert.True(s.KoreanBar);
        Assert.Equal("까닭", s.BarError);
        Assert.True(s.LastSent);
        Assert.Equal((3, 1), (s.Sent, s.Skipped));
        Assert.Equal("BlueStacks Air · 16:9 화면", Assert.Single(s.Spots).Label);

        chat.SetEnterSend(false);
        chat.SetKoreanBar(true);
        chat.Pick();
        chat.AskScreen();
        Assert.Equal("진단 글", await chat.DiagnosticsAsync());
        string[] want = ["""{"op":"enter","on":false}""", """{"op":"bar","on":true}""", """{"op":"pick"}""", """{"op":"ask","what":"screen"}""", """{"op":"diag"}"""];
        Assert.True(Until(() => File.Exists(log) && File.ReadAllLines(log).Length >= 5));
        Assert.Equal(want, File.ReadAllLines(log));
        Assert.Equal("", chat.Problem);
    }

    [Fact]
    public async Task 채팅_일꾼이_꺼지면_한_번만_다시_켠다()
    {
        if (OperatingSystem.IsWindows()) return;
        string count = Path.Combine(_dir, "count");
        using var chat = new MacChat(Fake($"echo x >> '{count}'\nexit 0\n"));
        Assert.True(Until(() => chat.Problem.Length > 0));
        Assert.Contains("껐다 켜", chat.Problem);
        Assert.Equal(2, File.ReadAllLines(count).Length);
        Assert.Equal("", await chat.DiagnosticsAsync());
    }
}
