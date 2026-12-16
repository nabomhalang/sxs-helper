namespace Sxs.Core.Chat;

/// <summary>
/// 에뮬레이터 창 안에서 게임 그림이 그려지는 자리.
/// 창 크기 · 전체 화면이 바뀌어도 게임 그림은 가로세로 비율을 지킨 채 커지고 작아진다 → 발송 버튼 자리를 「게임 그림 안의 비율」 로 두면 어디서든 같은 곳.
/// 그리는 창(블루스택 BlueStacksApp · LD RenderWindow)이 게임 그림보다 크면 남는 곳은 검은 띠 (가운데 맞춤).
/// </summary>
public static class GameArea
{
    /// <summary>검은 띠로 보는 밝기 (채널마다 이하).</summary>
    public const int BarMax = 10;

    /// <summary>그리는 창 안에 그 비율(가로/세로)로 가운데 맞춘 자리.</summary>
    public static WindowBox Fit(WindowBox host, double aspect)
    {
        if (aspect <= 0 || host.Width <= 0 || host.Height <= 0) return host;
        double hostAspect = (double)host.Width / host.Height;
        if (Math.Abs(hostAspect - aspect) < 0.002) return host;
        if (hostAspect > aspect)
        {
            // 옆으로 남음 → 좌우 띠
            int width = (int)Math.Round(host.Height * aspect);
            return new WindowBox(host.Left + (host.Width - width) / 2, host.Top, width, host.Height);
        }
        int height = (int)Math.Round(host.Width / aspect);
        return new WindowBox(host.Left, host.Top + (host.Height - height) / 2, host.Width, height);
    }

    /// <summary>
    /// 그리는 창을 통째로 찍은 그림(RGB · 한 줄 width*3)에서 둘레 검은 띠를 뺀 게임 그림 자리 (화면 좌표).
    /// 띠가 없으면 그리는 창 그대로. 남는 게 너무 작으면(검은 화면 · 불러오는 중) null.
    /// </summary>
    public static WindowBox? FindContent(WindowBox host, ReadOnlySpan<byte> rgb)
    {
        int w = host.Width, h = host.Height;
        if (w <= 0 || h <= 0 || rgb.Length < w * h * 3) return null;
        int top = 0, bottom = h - 1, left = 0, right = w - 1;
        while (top < bottom && RowBlack(rgb, w, top)) top++;
        while (bottom > top && RowBlack(rgb, w, bottom)) bottom--;
        while (left < right && ColumnBlack(rgb, w, h, left, top, bottom)) left++;
        while (right > left && ColumnBlack(rgb, w, h, right, top, bottom)) right--;
        int cw = right - left + 1, ch = bottom - top + 1;
        if (cw < w / 4 || ch < h / 4) return null;
        return new WindowBox(host.Left + left, host.Top + top, cw, ch);
    }

    /// <summary>비율을 사람이 읽는 꼴로 (16:9 · 9:16 · 그 밖은 소수).</summary>
    public static string AspectLabel(double aspect)
    {
        foreach (var (w, h) in new[] { (16, 9), (9, 16), (4, 3), (3, 4), (16, 10), (10, 16), (18, 9), (9, 18), (20, 9), (9, 20) })
            if (Math.Abs(aspect - (double)w / h) < 0.02) return $"{w}:{h}";
        return aspect.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static bool Black(ReadOnlySpan<byte> rgb, int i) => rgb[i] <= BarMax && rgb[i + 1] <= BarMax && rgb[i + 2] <= BarMax;

    private static bool RowBlack(ReadOnlySpan<byte> rgb, int w, int y)
    {
        for (int x = 0; x < w; x += 3)
            if (!Black(rgb, (y * w + x) * 3)) return false;
        return Black(rgb, (y * w + w - 1) * 3);
    }

    private static bool ColumnBlack(ReadOnlySpan<byte> rgb, int w, int h, int x, int top, int bottom)
    {
        for (int y = top; y <= bottom; y += 3)
            if (!Black(rgb, (y * w + x) * 3)) return false;
        return Black(rgb, (bottom * w + x) * 3);
    }
}
