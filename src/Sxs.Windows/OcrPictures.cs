using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Sxs.Core.Homework;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Vision;

namespace Sxs.Windows;

/// <summary>
/// 글자 읽기에 넣을 그림 만들기. PowerShell 판(lib/names.ps1 의 OcrImage · lib/claim.ps1 의 Find-ClaimConfirm)과
/// **점 하나까지 같은 그림**이 나오게, 같은 GDI+ 호출을 같은 순서 · 같은 그림 꼴로 한다 — 읽히는 글자가 그림에 달려 있어서다.
/// (맞춰 보기: sxs-cli ocr-pixels 와 tools/parity/dump-ocr-pixels.ps1)
/// </summary>
public static class OcrPictures
{
    /// <summary>이름 한 줄을 읽어 보는 다섯 가지 (방식, 배율). 앞의 것이 대표 글자를 고를 때 먼저다.</summary>
    public static readonly IReadOnlyList<(int Mode, int Scale)> NameTries = [(0, 3), (0, 2), (0, 4), (2, 2), (2, 4)];

    /// <summary>화면 그림 → GDI+ 그림 (32비트 · 불투명). PowerShell 판이 화면을 들고 있는 꼴(new Bitmap(image))과 같다.</summary>
    public static Bitmap ToBitmap(Picture picture)
    {
        var bitmap = new Bitmap(picture.Width, picture.Height, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, picture.Width, picture.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[picture.Width * 4];
            for (int y = 0; y < picture.Height; y++)
            {
                int o = y * picture.Width * 3;
                for (int x = 0; x < picture.Width; x++)
                {
                    row[x * 4] = picture.Rgb[o + x * 3 + 2];
                    row[x * 4 + 1] = picture.Rgb[o + x * 3 + 1];
                    row[x * 4 + 2] = picture.Rgb[o + x * 3];
                    row[x * 4 + 3] = 255;
                }
                Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, row.Length);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return bitmap;
    }

    /// <summary>
    /// 이름 글자 읽기용 그림: 이름 줄 둘레를 회색 그림으로 만들고(mode 0 = 진할수록 검게 · 2 = 글자 점만 검게)
    /// scale 배로 부드럽게 키워 둘레에 흰 여백 20점을 둔다.
    /// </summary>
    public static Bitmap NameImage(Picture frame, Area band, int mode, int scale)
    {
        var (width, height, gray) = NameReader.ReadableGray(frame, band, mode);
        return Grow(width, height, gray, scale);
    }

    /// <summary>구매 · 기부 · 임대 창의 한 칸을 읽을 그림 (<see cref="ShopLayouts.Gray"/> 를 scale 배로 · 흰 여백 20점).</summary>
    public static Bitmap ShopImage(Picture frame, ShopField field, int scale) =>
        Grow(field.Area.W, field.Area.H, ShopLayouts.Gray(frame, field.Area, field.Ink), scale);

    /// <summary>회색 그림을 scale 배로 부드럽게 키워 둘레에 흰 여백 20점을 둔다 (이름 그림과 같은 GDI+ 호출 · 같은 순서).</summary>
    private static Bitmap Grow(int width, int height, byte[] gray, int scale)
    {
        using var small = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        var data = small.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[width * 3];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    byte v = gray[y * width + x];
                    row[x * 3] = v;
                    row[x * 3 + 1] = v;
                    row[x * 3 + 2] = v;
                }
                Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, row.Length);
            }
        }
        finally
        {
            small.UnlockBits(data);
        }
        const int pad = 20;
        var big = new Bitmap(width * scale + pad * 2, height * scale + pad * 2, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(big))
        {
            g.Clear(Color.White);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(small, new Rectangle(pad, pad, width * scale, height * scale));
        }
        return big;
    }

    /// <summary>
    /// 확인 창 글자 읽기용 그림: 화면 가운데 범위를 scale 배로. 잘라 내고 키우는 것이 아니라 **화면 전체에서** 그 범위를 그린다
    /// (부드럽게 키울 때 범위 바로 밖의 점까지 섞이는 것이 PowerShell 판과 같아야 한다).
    /// </summary>
    public static Bitmap ClaimImage(Bitmap frame, int scale)
    {
        var area = ClaimRules.Area;
        var source = new Rectangle(area.X, area.Y, area.W, area.H);
        var image = new Bitmap(area.W * scale, area.H * scale);
        using (var g = Graphics.FromImage(image))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(frame, new Rectangle(0, 0, image.Width, image.Height), source, GraphicsUnit.Pixel);
        }
        return image;
    }

    /// <summary>그림의 지문 (크기 + 모든 점의 FNV-1a 64). 24비트 그림은 색 세 칸, 그 밖은 투명도까지 네 칸을 센다.</summary>
    public static string Fingerprint(Bitmap bitmap)
    {
        bool rgb = bitmap.PixelFormat == PixelFormat.Format24bppRgb;
        int bpp = rgb ? 3 : 4;
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, rgb ? PixelFormat.Format24bppRgb : PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[bitmap.Width * bpp];
            ulong hash = 14695981039346656037;
            for (int y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                foreach (byte b in row) hash = unchecked((hash ^ b) * 1099511628211);
            }
            return $"{bitmap.Width}x{bitmap.Height}x{bpp}:{hash:x16}";
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
