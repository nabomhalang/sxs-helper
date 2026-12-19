using Sxs.Core.Emulators;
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
                Console.WriteLine($"{rel} 지도 아님 ({BigMap.Explain(frame, kingdom)})");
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

    /// <summary>
    /// sxs-cli gather --data data --map gathermap.json [--kingdom 11] [--kinds rare,epic] [--spots 3] [--have rare:5] [--only "25,124;70,79"] [--keep 폴더] [--press yes] [--seconds 600]
    ///   월드 화면(맵 탐색)이나 그 큰 지도를 띄워 둔 채로 부른다. **기본은 안 누른다** — 지금 화면을 읽고 처음 누를 것만 적는다.
    ///   --press yes 를 줘야 누른다 (자기야가 볼 때만). 누르는 것은 미니맵 · 큰 지도의 자리 · 「&lt;」 · 재료뿐.
    ///   --kinds: 캘 등급 (rare · epic · legendary · refined · gem · 기본 rare,epic) · --spots: 들를 자리 수 · --have: 오늘 이미 캔 수 · --only: 이 표시 자리만 (게임 좌표).
    /// </summary>
    public static int Run(Args a)
    {
        if (!OcrCommands.OnWindows("gather")) return 2;
        bool press = HomeworkCommand.Press(a);
        string dataDir = a.Need("data");
        var atlas = GatherAtlas.Parse(File.ReadAllBytes(a.Need("map")));
        int id = a.Int("kingdom", 11);
        var kingdom = atlas.Kingdoms.FirstOrDefault(k => k.Id == id) ?? throw new ArgumentException($"지도 자료에 나라 {id} 가 없어요.");
        var mark = Sxs.Core.Vision.Picture.Load(Path.Combine(dataDir, "gather", "world.png"));
        var kinds = (a.Get("kinds") ?? "rare,epic").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(k => Enum.TryParse<GatherKind>(k, ignoreCase: true, out var kind) && Enum.IsDefined(kind) ? kind : throw new ArgumentException($"--kinds 에 모르는 등급이 있어요: {k}")).ToHashSet();
        var room = kingdom.Layers.Where(l => kinds.Contains(l.Kind)).GroupBy(l => l.Kind).ToDictionary(g => g.Key, g => g.First().Daily);
        foreach (string pair in (a.Get("have") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kv = pair.Split(':');
            if (kv.Length != 2 || !Enum.TryParse<GatherKind>(kv[0], ignoreCase: true, out var kind) || !int.TryParse(kv[1], out int n)) throw new ArgumentException($"--have 는 rare:5,epic:2 꼴이에요 (받은 것: {pair})");
            if (room.ContainsKey(kind)) room[kind] = Math.Max(0, room[kind] - n);
        }

        var ocr = WindowsOcr.Create();
        if (!ocr.Ready)
        {
            Console.Error.WriteLine(ocr.Problem);
            return 3;
        }
        var reader = new WindowsShopTextReader(ocr);
        using var s = HomeworkCommand.Open(a, press);
        if (s is null) return 3;
        s.Say(press ? "실제로 눌러요 — 미니맵 · 큰 지도의 자리 · 「<」 · 재료만 (멈추려면 Ctrl+C 또는 --stop-file)" : "보기만 해요 — 누르려던 것은 「(누르지 않음)」 으로 남겨요");

        // 지금 캐릭터 자리에서 가까운 자리부터 (월드 화면이면 좌표를 읽는다)
        (int X, int Y)? start = null;
        var first = s.Emulator.CaptureAsync().GetAwaiter().GetResult();
        if (first.Picture is { } frame && WorldReader.IsWorld(frame, mark))
        {
            start = WorldReader.Read(frame, reader).Position;
            s.Say($"월드 화면이에요 · 캐릭터 자리 {Shown(start)}");
        }
        var plan = GatherRunner.Plan(kingdom, kinds, start);
        if (a.Get("only") is { } only)
        {
            var want = only.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => p.Split(',')).Select(p => (int.Parse(p[0]), int.Parse(p[1]))).ToHashSet();
            plan = plan.Where(p => want.Contains((p.X, p.Y))).ToList();
        }
        plan = plan.Take(a.Int("spots", int.MaxValue)).ToList();
        s.Say($"{GatherNames.Kingdom(kingdom).Full} · 들를 자리 {plan.Count}곳 · 남은 한도 {string.Join(" · ", room.Select(r => $"{r.Key} {r.Value}"))}");
        if (plan.Count == 0) return 0;

        // --keep 폴더: 헷갈린 장면(빈 자리 · 재료로 본 화면 · 멈춘 화면)을 거기에 남긴다 (창과 같은 것 · 가장 새것 200장)
        var shots = a.Get("keep") is { } keep ? new GatherShots(Path.GetFullPath(keep), () => DateTime.Now, 200) : null;
        var runner = new GatherRunner(new GatherParts
        {
            Emulator = press ? s.Emulator : new DryEmulator(s.Emulator, s.Say),
            Clock = s.Clock,
            Random = s.Random,
            Say = s.Say,
            StopRequested = s.StopRequested,
            Reader = reader,
            Kingdom = kingdom,
            WorldMark = mark,
            Press = press,
            Keep = shots is null ? null : shots.Keep,
        });
        var result = runner.RunAsync(plan, room).GetAwaiter().GetResult();
        if (shots is { Saved: > 0 }) s.Say($"장면 {shots.Saved}장을 남겼어요 — {shots.Dir}");
        s.Say($"끝: {result.End}{(result.Why.Length > 0 ? " — " + result.Why : "")} · 들른 자리 {result.Visited} · 빈 자리 {result.Empty} · 캔 것 {result.Got.Count} ({string.Join(" · ", result.Got.Select(g => $"{g.Item}x{g.Count}"))})");
        return result.End is GatherEnd.Done or GatherEnd.LookOnly or GatherEnd.Stopped ? 0 : 1;
    }

    /// <summary>
    /// sxs-cli gather-rings --shot 화면.png --at "310,880;425,810" — 저장 화면의 그 점들 둘레에서 재료의 빛을 찾아 본다 (재료 알아보기를 맞춰 볼 때).
    /// </summary>
    public static int Rings(Args a)
    {
        var frame = Sxs.Core.Vision.Picture.Load(a.Need("shot"));
        foreach (string at in a.Need("at").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = at.Split(',').Select(int.Parse).ToArray();
            var hit = NodeFinder.Probe(frame, p[0], p[1]);
            Console.WriteLine($"({p[0]},{p[1]}) {hit.Light switch { NodeLight.Blue => "파란빛", NodeLight.White => "흰빛", _ => "아님" }} 빛={hit.Hits} 흰={hit.White} 파랑={hit.Blue} 이어진={hit.Longest} 자리=({hit.X},{hit.Y}) R={hit.Radius}");
        }
        return 0;
    }
}
