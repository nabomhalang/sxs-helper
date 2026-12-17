using Sxs.Core;
using Sxs.Core.Chat;

namespace Sxs.Tests;

public sealed class ChatTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-tests-chat-" + Guid.NewGuid().ToString("N"));
    private string File_ => Path.Combine(_dir, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static byte[] Patch(byte value) => Enumerable.Repeat(value, SendGate.PatchBytes).ToArray();

    /// <summary>한 변 side 둘레를 한 색으로 찍은 것.</summary>
    private static byte[] Raw(byte value, int side) => Enumerable.Repeat(value, side * side * 3).ToArray();

    /// <summary>블루스택 창 모드의 게임 그림 (1280×720 → 1077×606).</summary>
    private static readonly WindowBox Window = new(2187, 811, 1077, 606);

    /// <summary>같은 게임을 세로 모니터에서 전체 화면 (1080×1920 · 위아래 검은 띠).</summary>
    private static readonly WindowBox Portrait = new(-1080, -499, 1080, 1920);

    private static SendSpot Calibrated(byte value = 100) =>
        SendGate.Spot(2187 + 1000, 811 + 570, Window, Raw(value, SendGate.RegionSide(606)))!;

    // ───── 에뮬레이터 이름 ─────

    [Theory]
    [InlineData("HD-Player", ChatEmulators.BlueStacks)]
    [InlineData("hd-player.exe", ChatEmulators.BlueStacks)]
    [InlineData("dnplayer", ChatEmulators.Ld)]
    [InlineData("MuMuPlayer", ChatEmulators.MuMu)]
    [InlineData("MuMuNxDevice", ChatEmulators.MuMu)]
    [InlineData("NemuPlayer", ChatEmulators.MuMu)]
    [InlineData("Nox", ChatEmulators.Nox)]
    [InlineData("NoxVMHandle", null)]
    [InlineData("notepad", null)]
    [InlineData("SxsHelper", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void 프로세스_이름으로_에뮬레이터를_안다(string? process, string? want) => Assert.Equal(want, ChatEmulators.FromProcess(process));

    [Fact]
    public void 에뮬레이터_이름은_한국어로() => Assert.Equal("블루스택", ChatEmulators.Label(ChatEmulators.BlueStacks));

    // ───── 게임 그림 자리 ─────

    [Fact]
    public void 비율이_같으면_그리는_창_그대로() => Assert.Equal(Window, GameArea.Fit(Window, 1077.0 / 606));

    [Fact]
    public void 세로_전체_화면이면_위아래_띠를_뺀다()
    {
        var fit = GameArea.Fit(Portrait, 16.0 / 9);
        Assert.Equal(new WindowBox(-1080, -499 + (1920 - 608) / 2, 1080, 608), fit);
    }

    [Fact]
    public void 넓은_전체_화면이면_좌우_띠를_뺀다()
    {
        var fit = GameArea.Fit(new WindowBox(0, 0, 2560, 1080), 16.0 / 9);
        Assert.Equal(new WindowBox((2560 - 1920) / 2, 0, 1920, 1080), fit);
    }

    /// <summary>w×h 를 검게 칠하고 가운데 (l,t,cw,ch) 만 밝게.</summary>
    private static byte[] Letterbox(int w, int h, int l, int t, int cw, int ch, byte light = 90)
    {
        var rgb = new byte[w * h * 3];
        for (int y = t; y < t + ch; y++)
            for (int x = l; x < l + cw; x++)
                rgb[(y * w + x) * 3] = rgb[(y * w + x) * 3 + 1] = rgb[(y * w + x) * 3 + 2] = light;
        return rgb;
    }

    [Fact]
    public void 찍은_그림에서_검은_띠를_찾는다()
    {
        var host = new WindowBox(-1080, -499, 108, 192);
        var found = GameArea.FindContent(host, Letterbox(108, 192, 0, 65, 108, 61));
        Assert.Equal(new WindowBox(-1080, -499 + 65, 108, 61), found);
    }

    [Fact]
    public void 좌우_띠도_찾는다()
    {
        var host = new WindowBox(0, 0, 256, 108);
        Assert.Equal(new WindowBox(32, 0, 192, 108), GameArea.FindContent(host, Letterbox(256, 108, 32, 0, 192, 108)));
    }

    [Fact]
    public void 띠가_없으면_그대로()
    {
        var host = new WindowBox(5, 5, 160, 90);
        Assert.Equal(host, GameArea.FindContent(host, Letterbox(160, 90, 0, 0, 160, 90)));
    }

    [Fact]
    public void 가장자리에_조금만_밝아도_띠가_아니다()
    {
        // 맨 윗줄 가운데 한 점만 밝음 → 그 줄은 띠가 아님 (3 칸마다 보지만 끝 점과 겹치게)
        var host = new WindowBox(0, 0, 160, 90);
        var rgb = Letterbox(160, 90, 0, 10, 160, 70);
        for (int x = 0; x < 160; x++) rgb[x * 3] = 40;
        Assert.Equal(new WindowBox(0, 0, 160, 80), GameArea.FindContent(host, rgb));
    }

    [Fact]
    public void 거의_다_검으면_못_찾은_것()
    {
        var host = new WindowBox(0, 0, 160, 90);
        Assert.Null(GameArea.FindContent(host, Letterbox(160, 90, 70, 40, 10, 10)));
        Assert.Null(GameArea.FindContent(host, new byte[10]));
    }

    [Theory]
    [InlineData(1077.0 / 606, "16:9")]
    [InlineData(1080.0 / 1920, "9:16")]
    [InlineData(1.6, "16:10")]
    [InlineData(1.234, "1.23")]
    public void 비율_이름(double aspect, string want) => Assert.Equal(want, GameArea.AspectLabel(aspect));

    // ───── 그림 줄이기 · 차이 ─────

    [Fact]
    public void 같은_그림은_차이_0() => Assert.Equal(0, SendGate.Diff(Patch(80), Patch(80)));

    [Fact]
    public void 차이는_바이트마다_평균() => Assert.Equal(30, SendGate.Diff(Patch(80), Patch(110)));

    [Fact]
    public void 길이가_다르거나_비면_아주_다름()
    {
        Assert.Equal(999, SendGate.Diff(Patch(80), new byte[10]));
        Assert.Equal(999, SendGate.Diff([], []));
    }

    [Fact]
    public void 찍는_둘레는_게임_그림_높이에_맞춘다()
    {
        Assert.Equal(18, SendGate.RegionSide(606));
        Assert.Equal(SendGate.Grid, SendGate.RegionSide(200));      // 작아도 줄인 그림 한 변보다는
        Assert.Equal(32, SendGate.RegionSide(1080));
    }

    [Fact]
    public void 한_색은_줄여도_그_색()
    {
        Assert.Equal(Patch(77), SendGate.Shrink(Raw(77, 18), 18));
        Assert.Equal(Patch(77), SendGate.Shrink(Raw(77, 32), 32));
        Assert.Equal(Patch(77), SendGate.Shrink(Raw(77, SendGate.Grid), SendGate.Grid));
    }

    [Fact]
    public void 크기가_달라도_같은_모양이면_같은_그림()
    {
        // 왼쪽 반 검정 · 오른쪽 반 흰색 — 18 과 36 으로 찍어도 줄이면 같다
        static byte[] Half(int side)
        {
            var raw = new byte[side * side * 3];
            for (int y = 0; y < side; y++)
                for (int x = side / 2; x < side; x++)
                    raw[(y * side + x) * 3] = raw[(y * side + x) * 3 + 1] = raw[(y * side + x) * 3 + 2] = 255;
            return raw;
        }
        Assert.Equal(0, SendGate.Diff(SendGate.Shrink(Half(18), 18), SendGate.Shrink(Half(36), 36)));
    }

    [Fact]
    public void 줄일_그림_길이가_안_맞으면_빈_것()
    {
        Assert.Empty(SendGate.Shrink(new byte[10], 18));
        Assert.Empty(SendGate.Shrink(Raw(1, 8), 8));
    }

    // ───── 자리 지정 ─────

    [Fact]
    public void 마우스_자리를_게임_그림_안_비율로_저장()
    {
        var spot = Calibrated(7);
        Assert.Equal(1000.0 / 1077, spot.X, 9);
        Assert.Equal(570.0 / 606, spot.Y, 9);
        Assert.Equal(1077, spot.Width);
        Assert.Equal(606, spot.Height);
        Assert.Equal(1077.0 / 606, spot.Aspect, 9);
        Assert.Equal(SendGate.SpotVersion, spot.Version);
        Assert.Equal(Patch(7), spot.PatchBytes());
    }

    [Theory]
    [InlineData(2186, 900)]       // 게임 그림 왼쪽 밖
    [InlineData(2187 + 1077, 900)]
    [InlineData(2500, 810)]       // 위 밖
    [InlineData(2500, 811 + 606)]
    public void 게임_그림_밖이면_저장하지_않는다(int x, int y) => Assert.Null(SendGate.Spot(x, y, Window, Raw(7, 18)));

    [Fact]
    public void 게임_그림이_너무_작거나_찍은_그림이_모자라면_저장하지_않는다()
    {
        Assert.Null(SendGate.Spot(10, 10, new WindowBox(0, 0, 100, 60), Raw(7, SendGate.Grid)));
        Assert.Null(SendGate.Spot(2500, 900, Window, new byte[12]));
    }

    // ───── 누를지 판단 ─────

    [Fact]
    public void 창_모드에서_지정하고_창_모드에서_누른다()
    {
        var spot = Calibrated(100);
        (int X, int Y, int Side)? asked = null;
        var check = SendGate.Check(spot, Window, (x, y, side) => { asked = (x, y, side); return Raw(120, side); });
        Assert.Equal(SendVerdict.Press, check.Verdict);
        Assert.Equal((2187 + 1000, 811 + 570, 18), asked);
        Assert.Equal(20, check.Diff);
    }

    [Fact]
    public void 창_모드에서_지정하고_세로_전체_화면에서도_같은_자리()
    {
        var spot = Calibrated(100);
        (int X, int Y, int Side)? asked = null;
        var check = SendGate.Check(spot, Portrait, (x, y, side) => { asked = (x, y, side); return Raw(100, side); });
        Assert.Equal(SendVerdict.Press, check.Verdict);
        // 게임 그림 = 위아래 띠를 뺀 1080×608 (위 띠 656)
        int top = -499 + 656;
        Assert.Equal((-1080 + (int)Math.Round(1000.0 / 1077 * 1080), top + (int)Math.Round(570.0 / 606 * 608), SendGate.RegionSide(608)), asked);
    }

    [Fact]
    public void 창을_키워도_같은_자리()
    {
        var spot = Calibrated(100);
        var big = new WindowBox(100, 50, 1920, 1080);
        (int X, int Y, int Side)? asked = null;
        Assert.Equal(SendVerdict.Press, SendGate.Check(spot, big, (x, y, side) => { asked = (x, y, side); return Raw(100, side); }).Verdict);
        Assert.Equal((100 + (int)Math.Round(1000.0 / 1077 * 1920), 50 + (int)Math.Round(570.0 / 606 * 1080), 32), asked);
    }

    [Fact]
    public void 허용치_바로_위면_안_누른다()
    {
        var spot = Calibrated(100);
        Assert.Equal(SendVerdict.Press, SendGate.Check(spot, Window, (_, _, side) => Raw(128, side)).Verdict);
        Assert.Equal(SendVerdict.Different, SendGate.Check(spot, Window, (_, _, side) => Raw(129, side)).Verdict);
    }

    [Fact]
    public void 자리가_없으면_찍지도_않는다()
    {
        bool captured = false;
        var check = SendGate.Check(null, Window, (_, _, side) => { captured = true; return Raw(0, side); });
        Assert.Equal(SendVerdict.NoSpot, check.Verdict);
        Assert.False(captured);
    }

    [Fact]
    public void 옛_꼴_자리는_다시_지정()
    {
        bool captured = false;
        var old = new SendSpot(0.93, 0.88, 1600, 900, Convert.ToBase64String(new byte[13 * 13 * 3]));
        var check = SendGate.Check(old, Window, (_, _, side) => { captured = true; return Raw(0, side); });
        Assert.Equal(SendVerdict.Outdated, check.Verdict);
        Assert.False(captured);
    }

    [Fact]
    public void 게임_그림을_못_찾으면_찍지도_않는다()
    {
        bool captured = false;
        Assert.Equal(SendVerdict.NoScreen, SendGate.Check(Calibrated(), null, (_, _, side) => { captured = true; return Raw(0, side); }).Verdict);
        Assert.Equal(SendVerdict.NoScreen, SendGate.Check(Calibrated(), new WindowBox(0, 0, 80, 80), (_, _, side) => { captured = true; return Raw(0, side); }).Verdict);
        Assert.False(captured);
    }

    [Fact]
    public void 저장한_그림이_깨졌으면_안_누른다()
    {
        var spot = Calibrated(100) with { Patch = "이건 base64 가 아님" };
        Assert.Equal(SendVerdict.Different, SendGate.Check(spot, Window, (_, _, side) => Raw(100, side)).Verdict);
    }

    [Fact]
    public void 찍은_그림_길이가_틀리면_안_누른다() =>
        Assert.Equal(SendVerdict.Different, SendGate.Check(Calibrated(100), Window, (_, _, _) => new byte[5]).Verdict);

    [Fact]
    public void 둘레_왼쪽_위() => Assert.Equal((91, 41), SendGate.RegionOrigin(100, 50, 18));

    [Theory]
    [InlineData(SendVerdict.Press, "보냈어요")]
    [InlineData(SendVerdict.NoSpot, "블루스택 발송 버튼을 아직 지정하지 않았어요")]
    [InlineData(SendVerdict.Outdated, "새 판에서 발송 버튼을 한 번 다시 지정해 주세요")]
    [InlineData(SendVerdict.NoScreen, "게임 화면을 못 찾아서 안 눌렀어요")]
    [InlineData(SendVerdict.Different, "채팅창이 안 열려 있어서 안 눌렀어요")]
    [InlineData(SendVerdict.NotFront, "게임 창이 앞에 없어서 안 눌렀어요")]
    public void 판단마다_창에_보일_말(SendVerdict verdict, string want) =>
        Assert.Equal(want, new SendCheck(verdict, 0, 0, 0).Note(ChatEmulators.BlueStacks));

    // ───── 엔터 거르기 ─────

    [Fact]
    public void 사람이_누른_엔터만()
    {
        var f = new EnterFilter();
        Assert.False(f.Accept(0x41, EnterFilter.WmKeyDown, 0, 1000));              // 다른 키
        Assert.False(f.Accept(EnterFilter.VkReturn, 0x0101, 0, 1000));             // 뗄 때
        Assert.False(f.Accept(EnterFilter.VkReturn, 0x0104, 0, 1000));             // Alt+엔터 (WM_SYSKEYDOWN)
        Assert.False(f.Accept(EnterFilter.VkReturn, EnterFilter.WmKeyDown, EnterFilter.FlagInjected, 1000));   // 다른 프로그램이 넣은 키
        Assert.True(f.Accept(EnterFilter.VkReturn, EnterFilter.WmKeyDown, 0, 1000));
    }

    [Fact]
    public void 짧은_사이_반복은_한_번만()
    {
        var f = new EnterFilter();
        Assert.True(f.Accept(EnterFilter.VkReturn, EnterFilter.WmKeyDown, 0, 1000));
        Assert.False(f.Accept(EnterFilter.VkReturn, EnterFilter.WmKeyDown, 0, 1000 + SendGate.RepeatMs - 1));    // 키 반복
        Assert.True(f.Accept(EnterFilter.VkReturn, EnterFilter.WmKeyDown, 0, 1000 + SendGate.RepeatMs));
    }

    [Fact]
    public void 처음_엔터는_시계가_0_근처여도_받는다() => Assert.True(new EnterFilter().Accept(EnterFilter.VkReturn, EnterFilter.WmKeyDown, 0, 5));

    // ───── 이전 버전 입력기 ─────

    [Fact]
    public void 입력기_자리는_한국어_입력기_GUID()
    {
        Assert.Equal(@"Software\Microsoft\Input\TSF\Tsf3Override\{A028AE76-01B1-46C2-99C4-ACD9858AE02F}", OldIme.KeyPath);
        Assert.Equal("NoTsf3Override5", OldIme.ValueName);
    }

    [Fact]
    public void 같은_부팅이면_다시_시작_기다림()
    {
        var boot = new DateTimeOffset(2026, 12, 16, 18, 29, 0, TimeSpan.FromHours(9));
        Assert.True(OldIme.RestartPending(boot, boot));
        Assert.True(OldIme.RestartPending(boot, boot.AddSeconds(40)));       // 재는 때마다 조금씩 흔들림
        Assert.True(OldIme.RestartPending(boot, boot.AddSeconds(-40)));
    }

    [Fact]
    public void 다시_시작했으면_기다림_끝()
    {
        var boot = new DateTimeOffset(2026, 12, 16, 17, 40, 0, TimeSpan.FromHours(9));
        Assert.False(OldIme.RestartPending(boot, boot.AddMinutes(49)));
        Assert.False(OldIme.RestartPending(null, boot));                    // 이 앱에서 바꾼 적 없음
    }

    [Fact]
    public void 부팅_때_값으로_돌아오면_기다림_없음()
    {
        var boot = new DateTimeOffset(2026, 12, 16, 18, 29, 0, TimeSpan.FromHours(9));
        Assert.True(OldIme.RestartPending(boot, boot, before: false, now: true));       // 껐던 것을 켬
        Assert.False(OldIme.RestartPending(boot, boot, before: false, now: false));     // 켰다가 다시 끔
        Assert.False(OldIme.RestartPending(boot, boot, before: true, now: true));       // 껐다가 다시 켬 (12-16 자기야 PC 모습)
        Assert.True(OldIme.RestartPending(boot, boot, before: null, now: true));        // 그 전 값을 모름 → 바뀐 것으로
        Assert.True(OldIme.RestartPending(boot, boot, before: true, now: null));        // 지금 값을 못 읽음 → 바뀐 것으로
        Assert.False(OldIme.RestartPending(boot, boot.AddHours(1), before: false, now: true));   // 다시 시작함
    }

    [Theory]
    [InlineData(26300, true)]
    [InlineData(22000, true)]
    [InlineData(19045, false)]
    public void 윈도우_11_에서만_확인했다(int build, bool want) => Assert.Equal(want, OldIme.CheckedOn(build));

    // ───── 설정 ─────

    [Fact]
    public void 채팅_칸이_없는_옛_설정도_읽힌다()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, """{ "schema": 1, "lastRunVersion": "0.8.0", "dungeon": { "dungeonId": "haesingung" } }""");
        var s = new SettingsStore(File_).Load();
        Assert.False(s.Chat.EnterSend);
        Assert.Empty(s.Chat.Spots);
        Assert.Null(s.Chat.ImeChangedBoot);
    }

    [Fact]
    public void 채팅_칸이_null_이어도_기본값()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, """{ "schema": 1, "chat": null }""");
        Assert.Empty(new SettingsStore(File_).Load().Chat.Spots);
        File.WriteAllText(File_, """{ "schema": 1, "chat": { "enterSend": true, "spots": null } }""");
        var s = new SettingsStore(File_).Load();
        Assert.True(s.Chat.EnterSend);
        Assert.Empty(s.Chat.Spots);
    }

    [Fact]
    public void 채팅_설정을_쓴_그대로_읽는다()
    {
        var spot = Calibrated(42);
        var boot = new DateTimeOffset(2026, 12, 16, 18, 29, 0, TimeSpan.FromHours(9));
        var store = new SettingsStore(File_);
        store.Save(new AppSettings
        {
            Chat = new ChatSettings
            {
                EnterSend = true,
                ImeChangedBoot = boot,
                ImeBefore = true,
                Spots = new Dictionary<string, SendSpot> { [ChatEmulators.BlueStacks] = spot },
            },
        });
        var text = File.ReadAllText(File_);
        Assert.Contains("\"chat\"", text);
        Assert.Contains("\"bluestacks\"", text);       // 에뮬레이터 id 는 그대로 (camelCase 로 안 바뀜)

        var back = new SettingsStore(File_).Load().Chat;
        Assert.True(back.EnterSend);
        Assert.Equal(boot, back.ImeChangedBoot);
        Assert.True(back.ImeBefore);
        Assert.Equal(spot, back.Spots[ChatEmulators.BlueStacks]);
        Assert.Equal(Patch(42), back.Spots[ChatEmulators.BlueStacks].PatchBytes());
    }
    // ───── 한글 입력칸 ─────

    [Theory]
    [InlineData("  안녕하세요 ", "안녕하세요")]
    [InlineData("두 줄\r\n이에요\n", "두 줄 이에요")]
    [InlineData("   ", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void BarTextIsOneTrimmedLine(string? text, string? want) => Assert.Equal(want, KoreanBarPlan.Clean(text));

    private static readonly WindowBox Work = new(0, 0, 1920, 1040);

    [Fact]
    public void BarSitsJustBelowTheGame() => Assert.Equal((300 + (800 - 480) / 2, 100 + 450 + 8), KoreanBarPlan.Origin(new WindowBox(300, 100, 800, 450), Work));

    [Fact]
    public void BarGoesInsideAtTheTopWhenThereIsNoRoomBelow()
    {
        Assert.Equal((720, 83), KoreanBarPlan.Origin(new WindowBox(0, 0, 1920, 1040), Work));            // 전체 화면
        Assert.Equal((460, 600 + 44), KoreanBarPlan.Origin(new WindowBox(300, 600, 800, 450), Work));      // 아래가 막힘 (작은 창은 44 아래)
    }

    [Theory]
    [InlineData(-700, 200)]
    [InlineData(1800, 900)]
    [InlineData(-5000, -5000)]
    [InlineData(5000, 5000)]
    public void BarNeverLeavesTheScreen(int left, int top)
    {
        foreach (double scale in (double[])[1, 1.5, 2])
        {
            var (x, y) = KoreanBarPlan.Origin(new WindowBox(left, top, 800, 450), Work, scale);
            Assert.InRange(x, 8, 1920 - 480 * scale - 8);
            Assert.InRange(y, 8, 1040 - 52 * scale - 8);
        }
    }

    [Fact]
    public void BarNotesCoverEveryVerdictAndKeepTheTextOnlyWhenItDidNotLand()
    {
        foreach (var verdict in Enum.GetValues<SendVerdict>())
        {
            var note = new SendNote(ChatEmulators.BlueStacks, verdict, 0, DateTimeOffset.UnixEpoch, ByBar: true);
            Assert.NotEqual("", note.Text);
            Assert.NotEqual("", (note with { ByBar = false }).Text);
            Assert.Equal(note.Text.StartsWith("붙여 넣었어요", StringComparison.Ordinal) || verdict == SendVerdict.Press, KoreanBarPlan.Landed(verdict));
        }
    }

    [Fact]
    public void BarSwitchIsSavedAndStartsOff()
    {
        Assert.False(new ChatSettings().KoreanBar);
        var store = new SettingsStore(File_);
        store.Save(new AppSettings { Chat = new ChatSettings { KoreanBar = true } });
        Assert.True(new SettingsStore(File_).Load().Chat.KoreanBar);
    }
}
