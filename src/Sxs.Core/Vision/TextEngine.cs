using Sxs.Core.Homework;
using Sxs.Core.People;
using Sxs.Core.Run;

namespace Sxs.Core.Vision;

/// <summary>
/// 글자 읽기 엔진 하나 (맥: Apple Vision). 그림 한 장 → 줄마다 (글자 · 줄 위쪽 y · 왼쪽 x — 넘긴 그림 안의 점 자리).
/// 윈도우는 PowerShell 판과 점 하나까지 같은 그림을 쓰려고 GDI+ 길(Sxs.Windows)을 따로 둔다 — 이것은 그 밖의 컴퓨터용.
/// </summary>
public interface ITextEngine
{
    /// <summary>못 쓰면 그 까닭. 쓸 수 있으면 빈칸.</summary>
    string Problem { get; }

    /// <summary>못 읽으면 빈 목록 (예외를 내지 않는다).</summary>
    IReadOnlyList<TextLine> ReadLines(Picture image);
}

/// <summary>
/// 글자 읽기에 넣을 그림 (윈도우 판 OcrPictures 와 같은 차례 · 같은 크기): 회색으로 만들고 배율만큼 부드럽게 키워 흰 여백 20점.
/// 키우기는 Catmull-Rom 보간 — GDI+ 와 점까지 같지는 않다 (읽는 엔진이 다르므로 맞출 까닭도 없다).
/// </summary>
public static class OcrImages
{
    /// <summary>이름 한 줄을 읽어 보는 다섯 가지 (방식, 배율). 윈도우 판과 같은 차례.</summary>
    public static readonly IReadOnlyList<(int Mode, int Scale)> NameTries = [(0, 3), (0, 2), (0, 4), (2, 2), (2, 4)];

    /// <summary>구매 창 한 칸을 읽는 배율 (윈도우 판과 같은 차례).</summary>
    public static readonly IReadOnlyList<int> ShopScales = [3, 2, 4];

    public const int Pad = 20;

    public static Picture Name(Picture frame, Area band, int mode, int scale)
    {
        var (width, height, gray) = NameReader.ReadableGray(frame, band, mode);
        return Grow(width, height, gray, scale);
    }

    public static Picture Shop(Picture frame, ShopField field, int scale) =>
        Grow(field.Area.W, field.Area.H, ShopLayouts.Gray(frame, field.Area, field.Ink), scale);

    /// <summary>확인 창 범위(<see cref="ClaimRules.Area"/>)를 scale 배로 — 범위 바로 밖의 점까지 섞어 키운다 (윈도우 판처럼 화면 전체에서 그린다).</summary>
    public static Picture Claim(Picture frame, int scale)
    {
        var a = ClaimRules.Area;
        int w = a.W * scale, h = a.H * scale;
        var rgb = new byte[w * h * 3];
        for (int c = 0; c < 3; c++)
        {
            int channel = c;
            Resample(frame.Width, frame.Height, (x, y) => frame.Rgb[(y * frame.Width + x) * 3 + channel], a.X, a.Y, scale, w, h,
                (x, y, v) => rgb[(y * w + x) * 3 + channel] = v);
        }
        return new Picture(w, h, rgb);
    }

    /// <summary>회색 그림 → scale 배 + 둘레 흰 여백 <see cref="Pad"/> 점 (RGB 그림).</summary>
    public static Picture Grow(int width, int height, byte[] gray, int scale)
    {
        int w = width * scale + Pad * 2, h = height * scale + Pad * 2;
        var rgb = new byte[w * h * 3];
        Array.Fill(rgb, (byte)255);
        Resample(width, height, (x, y) => gray[y * width + x], 0, 0, scale, width * scale, height * scale, (x, y, v) =>
        {
            int i = ((y + Pad) * w + x + Pad) * 3;
            rgb[i] = rgb[i + 1] = rgb[i + 2] = v;
        });
        return new Picture(w, h, rgb);
    }

    /// <summary>원본의 (left, top) 부터 outW × outH 를 scale 배로 (Catmull-Rom · 가장자리 점은 늘여 씀).</summary>
    private static void Resample(int srcW, int srcH, Func<int, int, byte> get, int left, int top, int scale, int outW, int outH, Action<int, int, byte> set)
    {
        Span<double> wx = stackalloc double[4];
        Span<double> wy = stackalloc double[4];
        for (int oy = 0; oy < outH; oy++)
        {
            double sy = top + (oy + 0.5) / scale - 0.5;
            int y0 = (int)Math.Floor(sy);
            Weights(sy - y0, wy);
            for (int ox = 0; ox < outW; ox++)
            {
                double sx = left + (ox + 0.5) / scale - 0.5;
                int x0 = (int)Math.Floor(sx);
                Weights(sx - x0, wx);
                double sum = 0;
                for (int j = 0; j < 4; j++)
                {
                    int yy = Math.Clamp(y0 - 1 + j, 0, srcH - 1);
                    double row = 0;
                    for (int i = 0; i < 4; i++) row += wx[i] * get(Math.Clamp(x0 - 1 + i, 0, srcW - 1), yy);
                    sum += wy[j] * row;
                }
                set(ox, oy, (byte)Math.Clamp((int)Math.Round(sum), 0, 255));
            }
        }
    }

    private static void Weights(double t, Span<double> w)
    {
        // Catmull-Rom (a = -0.5)
        double t2 = t * t, t3 = t2 * t;
        w[0] = -0.5 * t3 + t2 - 0.5 * t;
        w[1] = 1.5 * t3 - 2.5 * t2 + 1;
        w[2] = -1.5 * t3 + 2 * t2 + 0.5 * t;
        w[3] = 0.5 * t3 - 0.5 * t2;
    }

    /// <summary>줄들을 한 글로 (윈도우 OcrResult.Text 처럼 빈칸으로 잇는다).</summary>
    public static string Text(IReadOnlyList<TextLine> lines) => string.Join(" ", lines.Select(l => l.Text.Trim()).Where(t => t.Length > 0));
}

/// <summary>수락 화면 이름 줄을 다섯 가지 그림으로 읽는다 (<see cref="ITextEngine"/> 판 · 윈도우 판과 같은 차례).</summary>
public sealed class EngineNameTextReader(ITextEngine engine) : INameTextReader
{
    public string Problem => engine.Problem;

    public IReadOnlyList<string> Read(Picture frame, Area band)
    {
        if (engine.Problem.Length > 0) return [];
        var all = new List<string>();
        foreach (var (mode, scale) in OcrImages.NameTries)
        {
            string text = OcrImages.Text(engine.ReadLines(OcrImages.Name(frame, band, mode, scale)));
            if (text.Length > 0) all.Add(text);
        }
        return all;
    }
}

/// <summary>보상 수령 확인 창을 글자로 알아본다 (<see cref="ClaimRules"/> 에 엔진을 붙인 것).</summary>
public sealed class EngineClaimConfirmFinder(ITextEngine engine) : IClaimConfirmFinder
{
    public ClaimConfirm? Find(Picture frame) =>
        engine.Problem.Length > 0 ? null : ClaimRules.Find(frame, scale => engine.ReadLines(OcrImages.Claim(frame, scale)));
}

/// <summary>구매 · 기부 · 임대 창의 한 칸을 배율 셋(3 · 2 · 4)으로 읽는다.</summary>
public sealed class EngineShopTextReader(ITextEngine engine) : IShopTextReader
{
    public string Problem => engine.Problem;

    public IReadOnlyList<string> Read(Picture frame, ShopField field)
    {
        if (engine.Problem.Length > 0) return [];
        return [.. OcrImages.ShopScales.Select(scale => OcrImages.Text(engine.ReadLines(OcrImages.Shop(frame, field, scale))))];
    }
}

/// <summary>엔진이 없을 때 (못 켰음 · 이 컴퓨터에 없음).</summary>
public sealed class NoTextEngine(string problem) : ITextEngine
{
    public string Problem { get; } = problem;

    public IReadOnlyList<TextLine> ReadLines(Picture image) => [];
}
