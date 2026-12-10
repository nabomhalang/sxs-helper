using Sxs.Core.Vision;

namespace Sxs.Core.People;

/// <summary>
/// 이름 그림: 이름 글자의 점 모양만 딱 맞게 잘라 둔 것 (둘레 2점 여백). 같은 사람이면 거의 같아서 사람을 맞추는 데 쓴다.
/// 파일로는 흰 바탕에 검은 점인 그림 — PowerShell 판이 남긴 seen · blacklist 그림과 같은 꼴.
/// </summary>
public sealed class NameSig
{
    public int Width { get; }
    public int Height { get; }

    /// <summary>줄마다 왼쪽부터. 참 = 글자 점.</summary>
    public bool[] Ink { get; }

    public NameSig(int width, int height, bool[] ink)
    {
        if (ink.Length != width * height) throw new ArgumentException("점 수가 크기와 안 맞아요.");
        Width = width;
        Height = height;
        Ink = ink;
    }

    public bool At(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && Ink[y * Width + x];

    /// <summary>그림에서: 어두운 점(초록이 128 미만)이 글자.</summary>
    public static NameSig FromPicture(Picture picture)
    {
        var ink = new bool[picture.Width * picture.Height];
        for (int i = 0; i < ink.Length; i++) ink[i] = picture.Rgb[i * 3 + 1] < 128;
        return new NameSig(picture.Width, picture.Height, ink);
    }

    /// <summary>그림으로: 글자 점은 검정, 나머지는 흰색.</summary>
    public Picture ToPicture()
    {
        var rgb = new byte[Width * Height * 3];
        for (int i = 0; i < Ink.Length; i++)
        {
            byte v = Ink[i] ? (byte)0 : (byte)255;
            rgb[i * 3] = v;
            rgb[i * 3 + 1] = v;
            rgb[i * 3 + 2] = v;
        }
        return new Picture(Width, Height, rgb);
    }

    /// <summary>점 모양의 지문 (두 판이 같은 그림을 냈는지 맞춰 볼 때). 「폭x높이:16진수」.</summary>
    public string Fingerprint()
    {
        uint hash = 2166136261;
        foreach (bool on in Ink) hash = (hash ^ (on ? 1u : 0u)) * 16777619;
        return $"{Width}x{Height}:{hash:x8}";
    }
}
