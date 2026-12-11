using System.Globalization;
using Sxs.Core.Vision;

namespace Sxs.Core.Run;

/// <summary>모르는 화면을 남기는 곳 (몸통이 받는 것 — 시험에서는 가짜).</summary>
public interface IUnknownScreens
{
    /// <summary>한 장 남긴다. 남긴 파일 이름, 이미 같은 화면이 있거나 한도를 넘었으면 null. 못 남기면(디스크 · 권한) 예외.</summary>
    string? Save(Picture frame);
}

/// <summary>
/// 할 일 표 · 화면 지도 어디에도 없는 화면을 한 장씩 남긴다 (PowerShell 판 lib\atlas.ps1 의 Save-UnknownScreen).
/// 같은 화면이 쌓이지 않게 90 x 160 으로 줄인 그림끼리 견줘서 이미 있으면 안 남긴다. 하루 · 전체 한도도 있다.
/// 파일: <c>u-yyyyMMdd-HHmmss.png</c> (찍은 그대로) + <c>.thumb.png</c> (줄인 그림). 다른 사람 닉네임이 찍힐 수 있어 이 PC 에만 둔다.
/// </summary>
public sealed class UnknownScreens(string dir, IClock clock) : IUnknownScreens
{
    /// <summary>
    /// 줄인 그림끼리 평균 색 차이가 이 값 이하면 같은 화면. 옛 판 값 그대로 (옛 판 12-10 잼: 같은 화면 2초 간격 최대 10.3 · 서로 다른 화면 아래 5% 가 33 —
    /// 옛 판은 GDI 로 줄였고 여기는 칸 평균이라 같은 화면끼리는 차이가 더 작게 나온다).
    /// </summary>
    public const double Same = 12;

    public const int PerDay = 50;
    public const int Total = 200;
    public const int ThumbWidth = 90;
    public const int ThumbHeight = 160;

    private readonly object _gate = new();
    private List<Picture>? _thumbs;

    public string Dir { get; } = dir;

    /// <summary>줄인 그림: 칸마다 평균 색 (900 x 1600 이면 10 x 10 칸). 크기가 달라도 칸을 나눠 평균.</summary>
    public static Picture Thumb(Picture frame)
    {
        var rgb = new byte[ThumbWidth * ThumbHeight * 3];
        byte[] src = frame.Rgb;
        for (int ty = 0; ty < ThumbHeight; ty++)
        {
            int y0 = ty * frame.Height / ThumbHeight, y1 = Math.Max(y0 + 1, (ty + 1) * frame.Height / ThumbHeight);
            for (int tx = 0; tx < ThumbWidth; tx++)
            {
                int x0 = tx * frame.Width / ThumbWidth, x1 = Math.Max(x0 + 1, (tx + 1) * frame.Width / ThumbWidth);
                long r = 0, g = 0, b = 0;
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        int i = (y * frame.Width + x) * 3;
                        r += src[i];
                        g += src[i + 1];
                        b += src[i + 2];
                    }
                long n = (long)(y1 - y0) * (x1 - x0);
                int o = (ty * ThumbWidth + tx) * 3;
                rgb[o] = (byte)((r + n / 2) / n);
                rgb[o + 1] = (byte)((g + n / 2) / n);
                rgb[o + 2] = (byte)((b + n / 2) / n);
            }
        }
        return new Picture(ThumbWidth, ThumbHeight, rgb);
    }

    /// <summary>두 줄인 그림이 같은 화면인가.</summary>
    public static bool Alike(Picture a, Picture b) => Matcher.Diff(a, b, 0, 0) <= Same;

    /// <summary>남겨 둔 화면 수 (줄인 그림은 빼고).</summary>
    public int Count()
    {
        try
        {
            return Directory.Exists(Dir) ? Shots().Count() : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    public string? Save(Picture frame)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Dir);
            _thumbs ??= LoadThumbs();
            var thumb = Thumb(frame);
            if (_thumbs.Any(old => Alike(thumb, old))) return null;
            var all = Shots().ToList();
            var now = clock.Now;
            string today = "u-" + now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "-";
            if (all.Count >= Total || all.Count(name => name.StartsWith(today, StringComparison.Ordinal)) >= PerDay) return null;
            string name = "u-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string path = Path.Combine(Dir, name + ".png");
            if (File.Exists(path)) return null;
            File.WriteAllBytes(path, frame.ToPng(level: System.IO.Compression.CompressionLevel.SmallestSize));
            File.WriteAllBytes(Path.Combine(Dir, name + ".thumb.png"), thumb.ToPng());
            _thumbs.Add(thumb);
            return name + ".png";
        }
    }

    /// <summary>남긴 화면 파일 이름들 (u-*.png 중 .thumb.png 빼고).</summary>
    private IEnumerable<string> Shots() =>
        Directory.EnumerateFiles(Dir, "u-*.png")
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(name => !name.EndsWith(".thumb.png", StringComparison.OrdinalIgnoreCase));

    private List<Picture> LoadThumbs()
    {
        var list = new List<Picture>();
        foreach (var file in Directory.EnumerateFiles(Dir, "*.thumb.png"))
        {
            try
            {
                var picture = Picture.Load(file);
                if (picture.Width == ThumbWidth && picture.Height == ThumbHeight) list.Add(picture);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                // 못 읽는 줄인 그림은 건너뛴다
            }
        }
        return list;
    }
}
