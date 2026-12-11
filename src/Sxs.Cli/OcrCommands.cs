using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Core.Vision;
using Sxs.Windows;

namespace Sxs.Cli;

/// <summary>
/// Windows 글자 읽기를 쓰는 명령들 (윈도우에서만 돈다). PowerShell 판과 맞춰 보는 데 쓴다.
/// **읽은 글자는 어디에도 적지 않는다** — 확인 창은 단추 자리만, 이름은 글자 수와 지문만.
/// </summary>
internal static class OcrCommands
{
    internal static bool OnWindows(string command)
    {
        if (OperatingSystem.IsWindows()) return true;
        Console.Error.WriteLine($"{command} 는 윈도우에서만 돌아요 (Windows 글자 읽기를 써요).");
        return false;
    }

    internal static IEnumerable<(string File, string Rel)> Frames(string shots, string? only)
    {
        foreach (string file in Directory.GetFiles(shots, "*.png", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            if (only is not null && !string.Equals(Path.GetFileName(Path.GetDirectoryName(file)), only, StringComparison.OrdinalIgnoreCase)) continue;
            yield return (file, Path.GetRelativePath(shots, file).Replace('\\', '/'));
        }
    }

    internal static Picture? TryLoad(string file)
    {
        try
        {
            return Picture.Load(file);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>글자의 지문 (SHA-256 앞 16자리). 빈 글자는 「-」.</summary>
    private static string Mark(string text) =>
        text.Length == 0 ? "-" : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();

    /// <summary>
    /// sxs-cli ocr-check: 이 컴퓨터에서 Windows 글자 읽기가 되는지 본다 — 깔린 말 · 한국어가 있는지 · 직접 그린 글자를 읽어 보기.
    /// 한국어가 없으면 눈에 띄게 알리고(깃허브에서는 경고로 뜬다), 있는 말 하나로 읽는 길만이라도 확인한다.
    /// 끝 코드: 0 = 한국어로 읽힘 · 3 = 한국어 글자 읽기가 없음 (읽는 길은 확인했거나, 말이 하나도 없음) · 1 = 읽는 길이 고장.
    /// </summary>
    public static int Check()
    {
        if (!OnWindows("ocr-check")) return 2;
        var languages = WindowsOcr.Languages();
        Console.WriteLine("깔린 글자 읽기 말: " + (languages.Count == 0 ? "(없음)" : string.Join(" · ", languages)));
        var korean = WindowsOcr.Create();
        if (korean.Ready)
        {
            string read = ReadDrawn(korean, "보상 수령 횟수 1회를 소모하여 Test 123");
            bool ok = read.Replace(" ", "").Contains("소모하여", StringComparison.Ordinal);
            Console.WriteLine($"한국어: 있음 · 그린 글자를 읽은 것 = 「{read}」 → {(ok ? "읽힘" : "못 읽음")}");
            return ok ? 0 : 1;
        }
        Console.WriteLine($"::warning title=한국어 글자 읽기 없음::{korean.Problem} — 이 컴퓨터에서는 이름 글자 · 보상 수령 확인 창을 읽는 시험을 못 해요.");
        if (languages.Count == 0) return 3;
        var other = WindowsOcr.Create(languages[0]);
        if (!other.Ready)
        {
            Console.WriteLine($"{languages[0]}: 켜지 못했어요");
            return 1;
        }
        string digits = ReadDrawn(other, "Test 123");
        bool works = digits.Contains("123", StringComparison.Ordinal);
        Console.WriteLine($"{languages[0]}: 그린 글자를 읽은 것 = 「{digits}」 → {(works ? "읽는 길은 살아 있음" : "못 읽음")}");
        return works ? 3 : 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ReadDrawn(WindowsOcr ocr, string text)
    {
        using var image = new Bitmap(900, 120, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(image))
        {
            g.Clear(Color.White);
            using var font = new Font("Malgun Gothic", 40, FontStyle.Bold, GraphicsUnit.Pixel);
            g.DrawString(text, font, Brushes.Black, 20, 30);
        }
        return ocr.ReadText(image).Trim();
    }

    /// <summary>
    /// sxs-cli ocr-claim: 저장 화면마다 「보상 수령 확인 창」 인지 Windows 글자 읽기로 본 답을 적는다.
    /// tools/parity/dump-claim.ps1 과 같은 꼴이라 그 정답지와 바로 견줄 수 있다 (화면마다 「확인」 단추 자리 또는 「-」).
    /// </summary>
    public static int Claim(Args a)
    {
        if (!OnWindows("ocr-claim")) return 2;
        var ocr = WindowsOcr.Create();
        if (!ocr.Ready)
        {
            Console.Error.WriteLine(ocr.Problem);
            return 3;
        }
        var finder = new WindowsClaimConfirmFinder(ocr);
        var lines = new List<string> { "# sxs claim v1" };
        int frames = 0, found = 0;
        foreach (var (file, rel) in Frames(Path.GetFullPath(a.Need("shots")), a.Get("only")))
        {
            if (TryLoad(file) is not { } frame) continue;
            frames++;
            lines.Add($"F {rel} {frame.Width}x{frame.Height}");
            var confirm = frame.Width == 900 && frame.Height == 1600 ? finder.Find(frame) : null;
            if (confirm is null)
            {
                lines.Add("C -");
                continue;
            }
            found++;
            var (ok, tap) = (confirm.Ok, confirm.Tap);
            lines.Add($"C ok={ok.X0},{ok.Y0},{ok.X1},{ok.Y1} tap={tap.X0},{tap.Y0},{tap.X1},{tap.Y1}");
        }
        File.WriteAllLines(a.Need("out"), lines, new UTF8Encoding(false));
        Console.WriteLine($"{frames} frames, confirm {found} -> {a.Need("out")}");
        return 0;
    }

    /// <summary>
    /// sxs-cli ocr-names: 저장 화면 중 수락 화면에서, 같이 잡힌 사람의 이름 줄을 다섯 가지로 읽어 **글자 수와 지문만** 적는다.
    ///   A 화면                                  수락 화면 (PowerShell 판 쪽 도구가 이 화면들만 읽는다 — tools/parity/dump-ocr-text.ps1 -Like)
    ///   T 화면 k=칸 try=몇 번째 len=글자 수 지문   한 번 읽은 것
    ///   P 화면 k=칸 len=글자 수 지문 texts=가짓수   대표로 고른 글자 (가장 많이 나온 것 · 같으면 앞 것)
    /// </summary>
    public static int Names(Args a)
    {
        if (!OnWindows("ocr-names")) return 2;
        var ocr = WindowsOcr.Create();
        if (!ocr.Ready)
        {
            Console.Error.WriteLine(ocr.Problem);
            return 3;
        }
        var data = GameData.Load(a.Need("data"));
        var table = data.Table(a.Get("dungeon") ?? data.Dungeons[0].Id, "hard", []);
        var reader = new WindowsNameTextReader(ocr);
        var lines = new List<string> { "# sxs ocr-names v1" };
        int frames = 0, people = 0;
        foreach (var (file, rel) in Frames(Path.GetFullPath(a.Need("shots")), a.Get("only")))
        {
            if (TryLoad(file) is not { Width: 900, Height: 1600 } frame) continue;
            if (table.Find(frame) is not { Row.Do: "accept" }) continue;
            frames++;
            lines.Add($"A {rel}");
            foreach (var other in NameReader.Read(frame).Others)
            {
                if (other.Band is not { } band) continue;
                people++;
                var each = reader.ReadEach(frame, band);
                for (int i = 0; i < each.Count; i++) lines.Add($"T {rel} k={other.Slot} try={i} len={each[i].Length} {Mark(each[i])}");
                var (text, texts) = NameTexts.Pick([.. each.Where(t => t.Length > 0)]);
                lines.Add($"P {rel} k={other.Slot} len={text.Length} {Mark(text)} texts={texts.Count}");
            }
        }
        File.WriteAllLines(a.Need("out"), lines, new UTF8Encoding(false));
        Console.WriteLine($"accept {frames} frames, {people} names -> {a.Need("out")}");
        return 0;
    }
}
