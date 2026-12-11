using System.Drawing.Imaging;
using Sxs.Core.Homework;
using Sxs.Core.Screens;
using Sxs.Core.Vision;
using Sxs.Windows;

namespace Sxs.Cli;

/// <summary>
/// 구매 · 기부 · 임대 창의 숫자를 저장 화면에서 읽어 본다 (일일 숙제 대신 사기의 읽는 쪽 · 윈도우에서만).
/// **읽은 글은 <see cref="ShopText.Safe"/> 로 거른 것만 적는다** — 숫자 · 창 낱말 말고는 「·」.
/// </summary>
internal static class ShopCommand
{
    /// <summary>
    /// sxs-cli shop-read: 화면마다 고른 창의 칸들을 읽어 숫자로 (못 읽은 칸은 「?」 와 읽은 글 셋).
    ///   --dialog all 이면 shop.toml 의 창마다 한 줄씩.
    ///   --save 폴더: 글자 읽기에 넣은 그림(배율 3)을 칸마다 남긴다.
    /// </summary>
    public static int Read(Args a)
    {
        if (!OcrCommands.OnWindows("shop-read")) return 2;
        var ocr = WindowsOcr.Create();
        if (!ocr.Ready)
        {
            Console.Error.WriteLine(ocr.Problem);
            return 3;
        }
        var layouts = ShopLayouts.Load(a.Need("data"));
        string which = a.Need("dialog");
        var dialogs = which == "all" ? layouts.Dialogs : [layouts.Dialog(which) ?? throw new ArgumentException($"shop.toml 에 창 「{which}」 가 없어요.")];
        var reader = new WindowsShopTextReader(ocr);
        string? save = a.Get("save");
        if (save is not null) Directory.CreateDirectory(save);
        int frames = 0, unread = 0;
        foreach (var (file, rel) in OcrCommands.Frames(Path.GetFullPath(a.Need("shots")), a.Get("only")))
        {
            if (OcrCommands.TryLoad(file) is not { Width: ShopLayouts.ScreenWidth, Height: ShopLayouts.ScreenHeight } frame) continue;
            frames++;
            foreach (var dialog in dialogs)
            {
                var read = ShopReading.Read(frame, dialog, reader);
                string line = read.Describe(dialog);
                Console.WriteLine($"{rel} [{dialog.Id}] {line}");
                foreach (var (name, field) in dialog.Read)
                {
                    if (save is not null)
                    {
                        using var image = OcrPictures.ShopImage(frame, field, 3);
                        image.Save(Path.Combine(save, $"{Path.GetFileNameWithoutExtension(rel)}-{dialog.Id}-{name}.png"), ImageFormat.Png);
                    }
                    if (!line.Contains('?', StringComparison.Ordinal) && a.Get("tries") != "all") continue;
                    var texts = reader.Read(frame, field);
                    Console.WriteLine($"    {name}: [{string.Join(" | ", texts.Select(ShopText.Safe))}]");
                }
                if (line.Contains('?', StringComparison.Ordinal)) unread++;
            }
        }
        Console.WriteLine($"{frames} frames, {unread} with unread fields");
        return 0;
    }

    /// <summary>
    /// sxs-cli shop-lines: 넓은 범위를 줄마다 읽어 줄의 높이(화면 y)와 거른 글을 적는다 — 새 창의 칸 자리를 찾을 때.
    /// </summary>
    public static int Lines(Args a)
    {
        if (!OcrCommands.OnWindows("shop-lines")) return 2;
        var ocr = WindowsOcr.Create();
        if (!ocr.Ready)
        {
            Console.Error.WriteLine(ocr.Problem);
            return 3;
        }
        var n = a.Need("area").Split(',').Select(int.Parse).ToArray();
        if (n.Length != 4) throw new ArgumentException("--area 는 x,y,폭,높이 예요.");
        var ink = a.Get("ink") switch
        {
            null or "dark" => ShopInk.Dark,
            "light" => ShopInk.Light,
            "gold" => ShopInk.Gold,
            "orange" => ShopInk.Orange,
            var other => throw new ArgumentException($"--ink {other} 는 dark · light · gold · orange 중 하나예요."),
        };
        var field = new ShopField(new Area(n[0], n[1], n[2], n[3]), ink);
        const int scale = 2, pad = 20;
        string? save = a.Get("save");
        if (save is not null) Directory.CreateDirectory(save);
        foreach (var (file, rel) in OcrCommands.Frames(Path.GetFullPath(a.Need("shots")), a.Get("only")))
        {
            if (OcrCommands.TryLoad(file) is not { Width: ShopLayouts.ScreenWidth, Height: ShopLayouts.ScreenHeight } frame) continue;
            using var image = OcrPictures.ShopImage(frame, field, scale);
            if (save is not null)
            {
                image.Save(Path.Combine(save, $"{Path.GetFileNameWithoutExtension(rel)}-lines.png"), ImageFormat.Png);
                // 같은 범위의 원래 색 (창 안쪽만 고르는 것은 부르는 사람 몫 — 다른 사람 이름이 안 보이는 범위로)
                using var whole = OcrPictures.ToBitmap(frame);
                using var crop = whole.Clone(new System.Drawing.Rectangle(field.Area.X, field.Area.Y, field.Area.W, field.Area.H), whole.PixelFormat);
                crop.Save(Path.Combine(save, $"{Path.GetFileNameWithoutExtension(rel)}-color.png"), ImageFormat.Png);
            }
            Console.WriteLine(rel);
            foreach (var line in ocr.ReadLines(image))
                Console.WriteLine($"    y={field.Area.Y + (line.Y - pad) / scale} x={field.Area.X + (line.X - pad) / scale} [{ShopText.Safe(line.Text)}]");
        }
        return 0;
    }
}
