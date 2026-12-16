namespace Sxs.Core.Chat;

/// <summary>화면 좌표의 창 자리 (물리 픽셀).</summary>
public readonly record struct WindowBox(int Left, int Top, int Width, int Height);

/// <summary>엔터 한 번에 대한 판단 결과.</summary>
public enum SendVerdict
{
    /// <summary>눌러도 된다.</summary>
    Press,
    /// <summary>이 에뮬레이터에 발송 버튼 자리를 지정하지 않았다.</summary>
    NoSpot,
    /// <summary>0.9.0 에서 지정한 자리 (창 크기에 묶인 옛 꼴) — 다시 지정해야 한다.</summary>
    Outdated,
    /// <summary>게임 그림이 그려지는 창을 못 찾았다.</summary>
    NoScreen,
    /// <summary>그 자리 그림이 지정할 때와 다르다 (채팅창이 닫혀 있거나 다른 화면).</summary>
    Different,
    /// <summary>엔터를 누른 창이 이제 맨 앞에 없다.</summary>
    NotFront,
    /// <summary>에뮬레이터가 관리자 권한으로 켜져 있어서 윈도우가 키 · 마우스를 막는다.</summary>
    Elevated,
    /// <summary>찍거나 누르다가 윈도우 오류.</summary>
    Error,
}

/// <summary>판단 하나: 결과 · 누를 자리 · 그림 차이.</summary>
public readonly record struct SendCheck(SendVerdict Verdict, int X, int Y, double Diff)
{
    /// <summary>창의 「최근」 줄에 보일 말 (해요체).</summary>
    public string Note(string emulatorId) => Verdict switch
    {
        SendVerdict.Press => "보냈어요",
        SendVerdict.NoSpot => $"{ChatEmulators.Label(emulatorId)} 발송 버튼을 아직 지정하지 않았어요",
        SendVerdict.Outdated => "새 판에서 발송 버튼을 한 번 다시 지정해 주세요",
        SendVerdict.NoScreen => "게임 화면을 못 찾아서 안 눌렀어요",
        SendVerdict.Different => "채팅창이 안 열려 있어서 안 눌렀어요",
        SendVerdict.NotFront => "게임 창이 앞에 없어서 안 눌렀어요",
        SendVerdict.Elevated => "에뮬레이터가 관리자 권한으로 켜져 있어서 못 눌렀어요",
        SendVerdict.Error => "화면을 찍거나 누르다가 오류가 났어요",
        _ => "",
    };
}

/// <summary>
/// 엔터로 보내기의 판단 (창 · 키보드와 상관없는 부분). 누르는 것은 이 판단이 <see cref="SendVerdict.Press"/> 일 때만.
/// 자리는 게임 그림(<see cref="GameArea"/>) 안의 비율, 그림은 게임 그림 높이에 맞춘 둘레를 <see cref="Grid"/>×<see cref="Grid"/> 로 줄인 것
/// → 창 크기 · 전체 화면이 바뀌어도 같은 자리 · 같은 그림.
/// </summary>
public static class SendGate
{
    /// <summary>지금 꼴. 0.9.0 은 창 크기에 묶인 꼴(판 0)이라 다시 지정해야 한다.</summary>
    public const int SpotVersion = 2;

    /// <summary>줄인 그림 한 변.</summary>
    public const int Grid = 12;
    public const int PatchBytes = Grid * Grid * 3;

    /// <summary>찍는 둘레 한 변 = 게임 그림 높이 × 이 값 (606 높이면 18 픽셀).</summary>
    public const double RegionRatio = 0.03;

    /// <summary>그림 차이(0~255 평균) 허용치. 넘으면 안 누른다.</summary>
    public const double MaxDiff = 28;

    /// <summary>엔터가 게임에 닿고 한글 마지막 글자가 확정될 시간 (ms). 이만큼 기다린 뒤 판단한다.</summary>
    public const int DelayMs = 250;

    /// <summary>이 안에 다시 눌린 엔터는 무시 (키 반복 · 두 번 누름).</summary>
    public const int RepeatMs = 400;

    /// <summary>게임 그림이 이보다 작으면 못 찾은 것으로 본다.</summary>
    public const int MinScreen = 120;

    /// <summary>두 그림(RGB 바이트)의 평균 차이. 길이가 다르거나 비었으면 999.</summary>
    public static double Diff(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        if (a.Length == 0 || a.Length != b.Length) return 999;
        long sum = 0;
        for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
        return (double)sum / a.Length;
    }

    /// <summary>게임 그림 높이에 맞춘 찍을 둘레 한 변 (<see cref="Grid"/> 보다 작지 않게).</summary>
    public static int RegionSide(int screenHeight) => Math.Max(Grid, (int)Math.Round(screenHeight * RegionRatio));

    /// <summary>side×side 그림(RGB)을 <see cref="Grid"/>×<see cref="Grid"/> 로 줄인다 (칸마다 평균). 길이가 안 맞으면 빈 배열.</summary>
    public static byte[] Shrink(ReadOnlySpan<byte> raw, int side)
    {
        if (side < Grid || raw.Length != side * side * 3) return [];
        var output = new byte[PatchBytes];
        for (int gy = 0; gy < Grid; gy++)
        {
            int y0 = gy * side / Grid, y1 = Math.Max(y0 + 1, (gy + 1) * side / Grid);
            for (int gx = 0; gx < Grid; gx++)
            {
                int x0 = gx * side / Grid, x1 = Math.Max(x0 + 1, (gx + 1) * side / Grid);
                long r = 0, g = 0, b = 0;
                int n = 0;
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        int i = (y * side + x) * 3;
                        r += raw[i];
                        g += raw[i + 1];
                        b += raw[i + 2];
                        n++;
                    }
                int o = (gy * Grid + gx) * 3;
                output[o] = (byte)(r / n);
                output[o + 1] = (byte)(g / n);
                output[o + 2] = (byte)(b / n);
            }
        }
        return output;
    }

    /// <summary>
    /// 마우스 자리(화면 좌표)를 게임 그림 안의 비율로 바꿔 저장할 꼴로. 게임 그림 밖이면 null.
    /// <paramref name="raw"/> 는 마우스 자리 둘레 <see cref="RegionSide"/> 한 변을 찍은 그림.
    /// </summary>
    public static SendSpot? Spot(int cursorX, int cursorY, WindowBox screen, ReadOnlySpan<byte> raw)
    {
        if (screen.Width < MinScreen || screen.Height < MinScreen) return null;
        int dx = cursorX - screen.Left, dy = cursorY - screen.Top;
        if (dx < 0 || dy < 0 || dx >= screen.Width || dy >= screen.Height) return null;
        var patch = Shrink(raw, RegionSide(screen.Height));
        if (patch.Length != PatchBytes) return null;
        return new SendSpot((double)dx / screen.Width, (double)dy / screen.Height, screen.Width, screen.Height, Convert.ToBase64String(patch))
        {
            Aspect = (double)screen.Width / screen.Height,
            Version = SpotVersion,
        };
    }

    /// <summary>저장한 자리를 지금 게임 그림의 화면 좌표로.</summary>
    public static (int X, int Y) Point(SendSpot spot, WindowBox screen) =>
        (screen.Left + (int)Math.Round(spot.X * screen.Width), screen.Top + (int)Math.Round(spot.Y * screen.Height));

    /// <summary>
    /// 누를지 판단한다. <paramref name="host"/> 는 게임을 그리는 창 (못 찾았으면 null).
    /// <paramref name="capture"/> 는 화면 좌표 (x, y) 가운데로 한 변 side 를 찍는다 (자리가 정해진 뒤에만 부른다).
    /// </summary>
    public static SendCheck Check(SendSpot? spot, WindowBox? host, Func<int, int, int, byte[]> capture)
    {
        if (spot is null) return new SendCheck(SendVerdict.NoSpot, 0, 0, 0);
        if (spot.Version != SpotVersion || spot.Aspect <= 0) return new SendCheck(SendVerdict.Outdated, 0, 0, 0);
        if (host is not { } box || box.Width < MinScreen || box.Height < MinScreen) return new SendCheck(SendVerdict.NoScreen, 0, 0, 0);
        var screen = GameArea.Fit(box, spot.Aspect);
        var (x, y) = Point(spot, screen);
        int side = RegionSide(screen.Height);
        double diff = Diff(Shrink(capture(x, y, side), side), spot.PatchBytes());
        return new SendCheck(diff <= MaxDiff ? SendVerdict.Press : SendVerdict.Different, x, y, diff);
    }

    /// <summary>(x, y) 가운데 한 변 side 둘레의 왼쪽 위.</summary>
    public static (int Left, int Top) RegionOrigin(int x, int y, int side) => (x - side / 2, y - side / 2);
}

/// <summary>
/// 키보드 신호 하나가 「사람이 누른 엔터」 인지 거른다 (저수준 키보드 훅에서 부른다 · 다른 키는 보지도 않고 넘긴다).
/// 주입된 키(매크로 · 다른 프로그램) · Alt+엔터(전체 화면) · 키를 뗄 때 · 짧은 사이 반복은 거른다.
/// </summary>
public sealed class EnterFilter
{
    public const uint VkReturn = 0x0D;
    public const int WmKeyDown = 0x0100;
    public const uint FlagInjected = 0x10;

    private long _last = long.MinValue / 2;

    /// <param name="message">WM_KEYDOWN 만 (Alt 와 같이 누르면 WM_SYSKEYDOWN 이라 걸러진다)</param>
    public bool Accept(uint vk, int message, uint flags, long nowMs)
    {
        if (vk != VkReturn || message != WmKeyDown || (flags & FlagInjected) != 0) return false;
        if (nowMs - _last < SendGate.RepeatMs) return false;
        _last = nowMs;
        return true;
    }
}
