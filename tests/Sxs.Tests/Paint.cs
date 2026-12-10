using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>시험용 그림 만들기: 빈 화면에 기준 그림 조각을 붙여 「그 화면」 을 흉내 낸다 (찍은 화면은 저장소에 없다).</summary>
internal static class Paint
{
    /// <summary>시험 옆에 복사된 진짜 화면 자료 폴더.</summary>
    public static string DataDir => Path.Combine(AppContext.BaseDirectory, "data");

    public static Picture Ref(string rel) => Picture.Load(Path.Combine(DataDir, rel.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>한 색으로 채운 화면 (기본은 게임 화면 크기 900 x 1600).</summary>
    public static Picture Blank(int width = 900, int height = 1600, byte r = 24, byte g = 26, byte b = 30)
    {
        var rgb = new byte[width * height * 3];
        for (int i = 0; i < rgb.Length; i += 3)
        {
            rgb[i] = r;
            rgb[i + 1] = g;
            rgb[i + 2] = b;
        }
        return new Picture(width, height, rgb);
    }

    /// <summary>조각을 (x, y) 에 붙인 새 그림.</summary>
    public static Picture With(this Picture frame, Picture piece, int x, int y)
    {
        var rgb = (byte[])frame.Rgb.Clone();
        for (int j = 0; j < piece.Height; j++)
            Array.Copy(piece.Rgb, j * piece.Width * 3, rgb, ((y + j) * frame.Width + x) * 3, piece.Width * 3);
        return new Picture(frame.Width, frame.Height, rgb);
    }

    /// <summary>(x, y) 부터 w x h 를 한 색으로 칠한 새 그림.</summary>
    public static Picture WithRect(this Picture frame, int x, int y, int w, int h, byte r, byte g, byte b) =>
        frame.With(Blank(w, h, r, g, b), x, y);

    /// <summary>점마다 다른 무늬 (같은 seed 면 같은 그림).</summary>
    public static Picture Noise(int width, int height, int seed)
    {
        var rgb = new byte[width * height * 3];
        new Random(seed).NextBytes(rgb);
        return new Picture(width, height, rgb);
    }

    /// <summary>PNG 로 적는다 (alpha = 투명도 칸을 넣을지 — 에뮬레이터가 찍은 화면은 투명도 칸이 있다).</summary>
    public static byte[] Png(Picture picture, bool alpha = false) => picture.ToPng(alpha);
}
