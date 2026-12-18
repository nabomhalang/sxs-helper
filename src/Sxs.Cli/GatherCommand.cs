using Sxs.Core.Gather;
using Sxs.Core.Homework;
using Sxs.Core.Maps;
using Sxs.Windows;

namespace Sxs.Cli;

/// <summary>
/// 자동 채집의 「보는 쪽」 을 저장 화면으로 맞춰 본다 — 누르는 것은 없다.
/// </summary>
internal static class GatherCommand
{
    /// <summary>
    /// sxs-cli gather-look --shots 폴더 --map gathermap.json [--kingdom 11]
    ///   화면마다 한 줄: 큰 지도면 「어디가 보이나 · 흰 네모가 가리키는 게임 좌표」, 아니면 월드 화면의 글자(좌표 · 캔 것 · 거절 알림).
    ///   글자는 윈도우에서만 읽는다 (다른 곳에서는 큰 지도만 본다).
    /// </summary>
    public static int Look(Args a)
    {
        var atlas = GatherAtlas.Parse(File.ReadAllBytes(a.Need("map")));
        int id = a.Int("kingdom", 11);
        var kingdom = atlas.Kingdoms.FirstOrDefault(k => k.Id == id) ?? throw new ArgumentException($"지도 자료에 나라 {id} 가 없어요.");
        IShopTextReader? reader = null;
        if (OperatingSystem.IsWindows())
        {
            var ocr = WindowsOcr.Create();
            if (ocr.Ready) reader = new WindowsShopTextReader(ocr);
            else Console.Error.WriteLine(ocr.Problem);
        }
        int maps = 0, worlds = 0;
        foreach (var (file, rel) in OcrCommands.Frames(Path.GetFullPath(a.Need("shots")), a.Get("only")))
        {
            if (OcrCommands.TryLoad(file) is not { Width: ShopLayouts.ScreenWidth, Height: ShopLayouts.ScreenHeight } frame) continue;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (BigMap.Locate(frame, kingdom) is { } fix)
            {
                maps++;
                string view = "네모 없음";
                if (BigMap.ViewBox(frame) is { } box)
                {
                    var cell = fix.CellAt((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
                    view = $"네모 {box} → {Shown(kingdom.Game(cell.X, cell.Y))}";
                }
                Console.WriteLine($"{rel} 지도 칸={fix.Tile} 경계=({fix.PhaseX},{fix.PhaseY}) 왼쪽위={Shown(kingdom.Game(fix.OffsetX, fix.OffsetY))} 점수={fix.Score:0.00}/{fix.RunnerUp:0.00} 칸수={fix.Cells} {view} {watch.ElapsedMilliseconds}ms");
                continue;
            }
            if (reader is null)
            {
                Console.WriteLine($"{rel} 지도 아님");
                continue;
            }
            worlds++;
            var sight = WorldReader.Read(frame, reader);
            string loot = sight.Loot is { } l ? $"{l.Item}x{l.Count}" : "-";
            Console.WriteLine($"{rel} 월드 자리={Shown(sight.Position)} 캔것={loot}{(sight.Refused ? " 거절" : "")}");
        }
        Console.WriteLine($"큰 지도 {maps} · 그 밖 {worlds}");
        return 0;
    }

    private static string Shown((int X, int Y)? at) => at is { } p ? $"({p.X},{p.Y})" : "(?)";
}
