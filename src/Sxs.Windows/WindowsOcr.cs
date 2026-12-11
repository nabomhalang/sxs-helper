using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Sxs.Core.Run;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Sxs.Windows;

/// <summary>
/// Windows 글자 읽기 (Windows.Media.Ocr · 한국어). PowerShell 판의 Initialize-Ocr · Read-OcrText · Read-OcrLines.
/// 이름 읽기와 확인 창 읽기가 **하나를 같이 쓴다** — 못 쓰는 까닭(<see cref="Problem"/>)도 하나다.
/// 그림은 PowerShell 판과 같은 길로 넘긴다: GDI+ 그림 → PNG → BitmapDecoder → SoftwareBitmap.
/// </summary>
public sealed class WindowsOcr
{
    public const string NoKorean = "Windows 에 한국어 글자 읽기가 없어요";
    public const string NoEngine = "Windows 글자 읽기를 켜지 못했어요";

    /// <summary>한 단계(그림 풀기 · 읽기)를 이만큼 기다린다. 넘으면 못 읽은 것으로 친다.</summary>
    public const int WaitMs = 5000;

    private readonly object? _engine;       // OcrEngine (윈도우가 아닌 곳에서 이 형식을 건드리지 않게 object 로 둔다)

    private WindowsOcr(object? engine, string problem)
    {
        _engine = engine;
        Problem = problem;
    }

    /// <summary>글자 읽기를 못 쓰면 그 까닭. 쓸 수 있으면 빈칸.</summary>
    public string Problem { get; }

    public bool Ready => Problem.Length == 0;

    /// <summary>글자 읽기를 켠다. 실패해도 예외를 내지 않고 <see cref="Problem"/> 에 까닭을 담는다.</summary>
    /// <param name="language">읽을 말. 도우미는 늘 한국어(ko)로 읽는다 — 다른 말은 글자 읽기 길이 사는지 점검할 때만.</param>
    public static WindowsOcr Create(string language = "ko")
    {
        if (!OperatingSystem.IsWindows()) return new WindowsOcr(null, NoEngine);
        try
        {
            return CreateOnWindows(language);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return new WindowsOcr(null, NoEngine);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WindowsOcr CreateOnWindows(string language)
    {
        var engine = OcrEngine.TryCreateFromLanguage(new Language(language));
        return engine is null ? new WindowsOcr(null, NoKorean) : new WindowsOcr(engine, "");
    }

    /// <summary>이 Windows 에 깔린 글자 읽기 말들 (예: ko · en-US). 알아낼 수 없으면 빈 목록.</summary>
    public static IReadOnlyList<string> Languages()
    {
        if (!OperatingSystem.IsWindows()) return [];
        try
        {
            return LanguagesOnWindows();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return [];
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IReadOnlyList<string> LanguagesOnWindows() => [.. OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag)];

    /// <summary>그림 한 장의 글자 전부. 못 읽으면 빈칸.</summary>
    public string ReadText(Bitmap bitmap)
    {
        if (_engine is null) return "";
        try
        {
            return Recognize(bitmap)?.Text ?? "";
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return "";
        }
    }

    /// <summary>그림 한 장을 줄마다 (글자, 줄 위쪽 y) 로. 못 읽으면 빈 목록.</summary>
    public IReadOnlyList<TextLine> ReadLines(Bitmap bitmap)
    {
        if (_engine is null) return [];
        try
        {
            return Lines(bitmap);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return [];
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private IReadOnlyList<TextLine> Lines(Bitmap bitmap)
    {
        var result = Recognize(bitmap);
        if (result is null) return [];
        var lines = new List<TextLine>();
        foreach (var line in result.Lines)
        {
            // 줄의 위쪽 = 낱말 칸들 중 가장 위 (낱말이 없으면 99999). PowerShell 의 [int] 처럼 반올림
            double y = 99999, x = 99999;
            foreach (var word in line.Words)
            {
                if (word.BoundingRect.Y < y) y = word.BoundingRect.Y;
                if (word.BoundingRect.X < x) x = word.BoundingRect.X;
            }
            lines.Add(new TextLine(line.Text ?? "", Human.ToInt(y), Human.ToInt(x)));
        }
        return lines;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private OcrResult? Recognize(Bitmap bitmap)
    {
        using var png = new MemoryStream();
        bitmap.Save(png, ImageFormat.Png);
        png.Position = 0;
        using var stream = png.AsRandomAccessStream();
        var decoder = Wait(BitmapDecoder.CreateAsync(stream).AsTask());
        if (decoder is null) return null;
        using var software = Wait(decoder.GetSoftwareBitmapAsync().AsTask());
        if (software is null) return null;
        return Wait(((OcrEngine)_engine!).RecognizeAsync(software).AsTask());
    }

    private static T? Wait<T>(Task<T> task) where T : class => task.Wait(WaitMs) ? task.Result : null;
}
