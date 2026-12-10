using System.Runtime.CompilerServices;
using System.Text;
using Sxs.Core.People;
using Sxs.Core.Vision;
using Sxs.Windows;

namespace Sxs.Cli;

/// <summary>
/// sxs-cli ocr-pixels: 저장 화면마다 글자 읽기에 넣을 그림(이름 줄 다섯 가지 · 확인 창 범위 1배 · 2배)을 만들어 지문만 적는다.
/// PowerShell 판의 같은 그림(tools/parity/dump-ocr-pixels.ps1)과 지문이 같으면 글자 읽기에 들어가는 것이 같다는 뜻이다.
/// 글자는 읽지 않는다 (그림만 만든다). 윈도우에서만 돈다 (GDI+).
/// </summary>
internal static class OcrPixels
{
    public static int Run(Args a)
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("ocr-pixels 는 윈도우에서만 돌아요 (GDI+ 로 그림을 키워요).");
            return 2;
        }
        string shots = Path.GetFullPath(a.Need("shots"));
        string? only = a.Get("only");
        var lines = new List<string> { "# sxs ocr-pixels v1" };
        int frames = 0;
        foreach (string file in Directory.GetFiles(shots, "*.png", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            string rel = Path.GetRelativePath(shots, file).Replace('\\', '/');
            if (only is not null && !string.Equals(Path.GetFileName(Path.GetDirectoryName(file)), only, StringComparison.OrdinalIgnoreCase)) continue;
            Picture frame;
            try
            {
                frame = Picture.Load(file);
            }
            catch (InvalidDataException)
            {
                lines.Add($"X {rel}");
                continue;
            }
            frames++;
            if (frame.Width != 900 || frame.Height != 1600)
            {
                lines.Add($"X {rel}");
                continue;
            }
            Describe(frame, rel, lines);
        }
        File.WriteAllLines(a.Need("out"), lines, new UTF8Encoding(false));
        Console.WriteLine($"{frames} frames, {lines.Count} lines -> {a.Need("out")}");
        return 0;
    }

    // System.Drawing 을 건드리는 곳은 따로 떼어 둔다 (윈도우가 아닌 곳에서 이 명령 말고 다른 명령은 그대로 돌게)
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Describe(Picture frame, string rel, List<string> lines)
    {
        foreach (var other in NameReader.Read(frame).Others)
        {
            if (other.Band is not { } band) continue;
            for (int i = 0; i < OcrPictures.NameTries.Count; i++)
            {
                using var image = OcrPictures.NameImage(frame, band, OcrPictures.NameTries[i].Mode, OcrPictures.NameTries[i].Scale);
                lines.Add($"N {rel} k={other.Slot} try={i} {OcrPictures.Fingerprint(image)}");
            }
        }
        using var whole = OcrPictures.ToBitmap(frame);
        foreach (int scale in Sxs.Core.Run.ClaimRules.Scales)
        {
            using var image = OcrPictures.ClaimImage(whole, scale);
            lines.Add($"K {rel} scale={scale} {OcrPictures.Fingerprint(image)}");
        }
    }
}
