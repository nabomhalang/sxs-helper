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
    /// <summary>창 크기가 지정할 때와 다르다.</summary>
    Resized,
    /// <summary>그 자리 그림이 지정할 때와 다르다 (채팅창이 닫혀 있거나 다른 화면).</summary>
    Different,
    /// <summary>엔터를 누른 창이 이제 맨 앞에 없다.</summary>
    NotFront,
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
        SendVerdict.Resized => "창 크기가 바뀌어서 안 눌렀어요 · 발송 버튼을 다시 지정해 주세요",
        SendVerdict.Different => "채팅창이 안 열려 있어서 안 눌렀어요",
        SendVerdict.NotFront => "게임 창이 앞에 없어서 안 눌렀어요",
        SendVerdict.Error => "화면을 찍거나 누르다가 오류가 났어요",
        _ => "",
    };
}

/// <summary>
/// 엔터로 보내기의 판단 (창 · 키보드와 상관없는 부분). 누르는 것은 이 판단이 <see cref="SendVerdict.Press"/> 일 때만.
/// </summary>
public static class SendGate
{
    /// <summary>그림 조각 반 폭: 13×13.</summary>
    public const int Half = 6;
    public const int Side = Half * 2 + 1;
    public const int PatchBytes = Side * Side * 3;

    /// <summary>그림 차이(0~255 평균) 허용치. 넘으면 안 누른다.</summary>
    public const double MaxDiff = 28;

    /// <summary>엔터가 게임에 닿고 한글 마지막 글자가 확정될 시간 (ms). 이만큼 기다린 뒤 판단한다.</summary>
    public const int DelayMs = 250;

    /// <summary>이 안에 다시 눌린 엔터는 무시 (키 반복 · 두 번 누름).</summary>
    public const int RepeatMs = 400;

    /// <summary>두 그림(RGB 바이트)의 평균 차이. 길이가 다르거나 비었으면 999.</summary>
    public static double Diff(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        if (a.Length == 0 || a.Length != b.Length) return 999;
        long sum = 0;
        for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
        return (double)sum / a.Length;
    }

    /// <summary>마우스 자리(화면 좌표)를 창 안의 비율 자리로 바꿔 저장할 꼴로. 창 밖이면 null.</summary>
    public static SendSpot? Spot(int cursorX, int cursorY, WindowBox window, byte[] patch)
    {
        if (window.Width <= 0 || window.Height <= 0) return null;
        int dx = cursorX - window.Left, dy = cursorY - window.Top;
        if (dx < 0 || dy < 0 || dx >= window.Width || dy >= window.Height) return null;
        if (patch.Length != PatchBytes) return null;
        return new SendSpot((double)dx / window.Width, (double)dy / window.Height, window.Width, window.Height, Convert.ToBase64String(patch));
    }

    /// <summary>저장한 비율 자리를 지금 창의 화면 좌표로.</summary>
    public static (int X, int Y) Point(SendSpot spot, WindowBox window) =>
        (window.Left + (int)Math.Round(spot.X * window.Width), window.Top + (int)Math.Round(spot.Y * window.Height));

    /// <summary>
    /// 누를지 판단한다. <paramref name="capture"/> 는 화면 좌표 (x, y) 둘레 13×13 그림을 찍는다 (창 크기가 맞을 때만 부른다).
    /// </summary>
    public static SendCheck Check(SendSpot? spot, WindowBox window, Func<int, int, byte[]> capture)
    {
        if (spot is null) return new SendCheck(SendVerdict.NoSpot, 0, 0, 0);
        if (window.Width != spot.Width || window.Height != spot.Height) return new SendCheck(SendVerdict.Resized, 0, 0, 0);
        var (x, y) = Point(spot, window);
        double diff = Diff(capture(x, y), spot.PatchBytes());
        return new SendCheck(diff <= MaxDiff ? SendVerdict.Press : SendVerdict.Different, x, y, diff);
    }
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
