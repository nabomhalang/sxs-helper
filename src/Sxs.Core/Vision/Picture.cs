using StbImageSharp;

namespace Sxs.Core.Vision;

/// <summary>
/// 그림 한 장 (에뮬레이터에서 찍은 화면 · 기준 그림). 한 점에 3바이트 (빨강 · 초록 · 파랑), 왼쪽 위부터 한 줄씩.
/// </summary>
public sealed class Picture
{
    public int Width { get; }
    public int Height { get; }

    /// <summary>길이 = Width × Height × 3.</summary>
    public byte[] Rgb { get; }

    public Picture(int width, int height, byte[] rgb)
    {
        if (width <= 0 || height <= 0) throw new ArgumentException("그림 크기가 0 이에요.");
        if (rgb.Length != width * height * 3) throw new ArgumentException("그림 바이트 수가 크기와 안 맞아요.");
        Width = width;
        Height = height;
        Rgb = rgb;
    }

    /// <summary>
    /// PNG 파일을 읽는다. 투명도는 버린다 (찍은 화면 · 기준 그림은 다 불투명).
    /// 끝이 잘린 PNG 는 읽지 않고 <see cref="InvalidDataException"/> 을 낸다 — 에뮬레이터에서 받다가 끊긴 화면을
    /// 아래쪽이 빈 채로 판정하지 않으려고 (PowerShell 판은 잘린 그림도 읽었다).
    /// </summary>
    public static Picture Load(string path)
    {
        using var file = File.OpenRead(path);
        return Load(file);
    }

    public static Picture Load(Stream stream)
    {
        ImageResult image;
        try
        {
            image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlue);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or IndexOutOfRangeException or EndOfStreamException)
        {
            throw new InvalidDataException("그림을 못 읽었어요 (PNG 가 아니거나 끝이 잘렸어요).", e);
        }
        return new Picture(image.Width, image.Height, image.Data);
    }

    public static Picture Load(byte[] png)
    {
        using var memory = new MemoryStream(png, writable: false);
        return Load(memory);
    }
}
