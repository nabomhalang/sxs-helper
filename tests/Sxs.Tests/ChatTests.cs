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

    private static readonly WindowBox Window = new(100, 50, 1600, 900);

    // ───── 에뮬레이터 이름 ─────

    [Theory]
    [InlineData("HD-Player", ChatEmulators.BlueStacks)]
    [InlineData("hd-player.exe", ChatEmulators.BlueStacks)]
    [InlineData("dnplayer", ChatEmulators.Ld)]
    [InlineData("MuMuPlayer", ChatEmulators.MuMu)]
    [InlineData("MuMuNxDevice", ChatEmulators.MuMu)]
    [InlineData("NemuPlayer", ChatEmulators.MuMu)]
    [InlineData("notepad", null)]
    [InlineData("SxsHelper", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void 프로세스_이름으로_에뮬레이터를_안다(string? process, string? want) => Assert.Equal(want, ChatEmulators.FromProcess(process));

    [Fact]
    public void 에뮬레이터_이름은_한국어로() => Assert.Equal("블루스택", ChatEmulators.Label(ChatEmulators.BlueStacks));

    // ───── 그림 차이 ─────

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

    // ───── 자리 지정 ─────

    [Fact]
    public void 마우스_자리를_창_안_비율로_저장()
    {
        var spot = SendGate.Spot(100 + 1488, 50 + 792, Window, Patch(7));
        Assert.NotNull(spot);
        Assert.Equal(0.93, spot.X, 6);
        Assert.Equal(0.88, spot.Y, 6);
        Assert.Equal(1600, spot.Width);
        Assert.Equal(900, spot.Height);
        Assert.Equal(Patch(7), spot.PatchBytes());
    }

    [Theory]
    [InlineData(99, 100)]       // 창 왼쪽 밖
    [InlineData(1700, 100)]     // 창 오른쪽 끝 (폭 1600 → 마지막 칸은 1699)
    [InlineData(500, 49)]       // 창 위 밖
    [InlineData(500, 950)]      // 창 아래 끝
    public void 창_밖이면_저장하지_않는다(int x, int y) => Assert.Null(SendGate.Spot(x, y, Window, Patch(7)));

    [Fact]
    public void 창_크기를_못_읽었거나_그림이_모자라면_저장하지_않는다()
    {
        Assert.Null(SendGate.Spot(10, 10, new WindowBox(0, 0, 0, 0), Patch(7)));
        Assert.Null(SendGate.Spot(500, 500, Window, new byte[12]));
    }

    [Fact]
    public void 창이_옮겨져도_같은_자리를_누른다()
    {
        var spot = SendGate.Spot(100 + 1488, 50 + 792, Window, Patch(7))!;
        Assert.Equal((1588, 842), SendGate.Point(spot, Window));
        Assert.Equal((1488 - 30, 792 + 400), SendGate.Point(spot, Window with { Left = -30, Top = 400 }));
    }

    // ───── 누를지 판단 ─────

    [Fact]
    public void 그림이_비슷하면_누른다()
    {
        var spot = SendGate.Spot(1588, 842, Window, Patch(100))!;
        (int X, int Y)? asked = null;
        var check = SendGate.Check(spot, Window, (x, y) => { asked = (x, y); return Patch(120); });
        Assert.Equal(SendVerdict.Press, check.Verdict);
        Assert.Equal((1588, 842), asked);
        Assert.Equal((1588, 842), (check.X, check.Y));
        Assert.Equal(20, check.Diff);
    }

    [Fact]
    public void 허용치_바로_위면_안_누른다()
    {
        var spot = SendGate.Spot(1588, 842, Window, Patch(100))!;
        Assert.Equal(SendVerdict.Press, SendGate.Check(spot, Window, (_, _) => Patch(128)).Verdict);
        Assert.Equal(SendVerdict.Different, SendGate.Check(spot, Window, (_, _) => Patch(129)).Verdict);
    }

    [Fact]
    public void 자리가_없으면_찍지도_않는다()
    {
        bool captured = false;
        var check = SendGate.Check(null, Window, (_, _) => { captured = true; return Patch(0); });
        Assert.Equal(SendVerdict.NoSpot, check.Verdict);
        Assert.False(captured);
    }

    [Fact]
    public void 창_크기가_바뀌면_찍지도_않는다()
    {
        var spot = SendGate.Spot(1588, 842, Window, Patch(100))!;
        bool captured = false;
        var check = SendGate.Check(spot, Window with { Width = 1280, Height = 720 }, (_, _) => { captured = true; return Patch(100); });
        Assert.Equal(SendVerdict.Resized, check.Verdict);
        Assert.False(captured);
    }

    [Fact]
    public void 저장한_그림이_깨졌으면_안_누른다()
    {
        var spot = SendGate.Spot(1588, 842, Window, Patch(100))! with { Patch = "이건 base64 가 아님" };
        Assert.Equal(SendVerdict.Different, SendGate.Check(spot, Window, (_, _) => Patch(100)).Verdict);
    }

    [Theory]
    [InlineData(SendVerdict.Press, "보냈어요")]
    [InlineData(SendVerdict.NoSpot, "블루스택 발송 버튼을 아직 지정하지 않았어요")]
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
        var spot = SendGate.Spot(1588, 842, Window, Patch(42))!;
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
}
