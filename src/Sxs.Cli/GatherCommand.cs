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
        (Sxs.Core.Vision.Picture, Sxs.Core.Vision.Picture?, Sxs.Core.Vision.Picture?)? marks = a.Get("data") is { } data
            ? (Sxs.Core.Vision.Picture.Load(Path.Combine(data, "gather", "world.png")), WorldReader.LoadMark2(data), WorldReader.LoadMark3(data)) : null;
        var invite = a.Get("data") is { } inviteData ? WorldReader.LoadInvite(inviteData) : null;
        int maps = 0, worlds = 0, mostCovered = 0, invites = 0;
        var lit = new LitCells(kingdom.Width, kingdom.Height);
        foreach (var (file, rel) in OcrCommands.Frames(Path.GetFullPath(a.Need("shots")), a.Get("only")))
        {
            if (OcrCommands.TryLoad(file) is not { Width: ShopLayouts.ScreenWidth, Height: ShopLayouts.ScreenHeight } frame) continue;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            // --data 폴더를 주면 초대 띠(「파티 초대 … [X] / [✓]」)가 떠 있는지도 본다 — 채집은 이것이 보이면 아무것도 안 누르고 기다린다
            if (InviteBanner.Shown(frame, invite))
            {
                invites++;
                Console.Write("[초대 창] ");
            }
            if (BigMap.Locate(frame, kingdom) is { } fix)
            {
                maps++;
                // 채집이 하는 것처럼: 이 묶음에서 밝게 본 칸이 지금 어두운가 (지도 위에 뜬 창) — 장면을 이름 순으로 이어 본다
                int covered = lit.Covered(BigMap.Shade(frame, fix), GatherRunner.MaxCovered);
                mostCovered = Math.Max(mostCovered, covered);
                string view = "네모 없음";
                if (BigMap.ViewBox(frame) is { } box)
                {
                    var cell = fix.CellAt((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
                    view = $"네모 {box} → {Shown(kingdom.Game(cell.X, cell.Y))}";
                }
                Console.WriteLine($"{rel} 지도 칸={fix.Tile} 경계=({fix.PhaseX},{fix.PhaseY}) 왼쪽위={Shown(kingdom.Game(fix.OffsetX, fix.OffsetY))} 점수={fix.Score:0.00}/{fix.RunnerUp:0.00} 칸수={fix.Cells} 가려진칸={covered}{(covered >= GatherRunner.MaxCovered ? " [창]" : "")}{(marks is var (w1, w2, w3) && WorldReader.IsWorld(frame, w1, w2, w3) ? $" [월드 표지도 맞음: {WorldReader.WorldBy(frame, w1, w2, w3)}]" : "")} {view} {watch.ElapsedMilliseconds}ms");
                continue;
            }
            // --data 폴더를 주면 맵 탐색 화면인지도 본다 (무엇으로 알아봤는지: 탐색 단추 둘 · 하나만 남은 탐색 단추 · 얼굴 단추)
            string world = marks is var (m1, m2, m3) ? $"월드={(WorldReader.IsWorld(frame, m1, m2, m3) ? $"맞음[{WorldReader.WorldBy(frame, m1, m2, m3)}]" : "아님")} " : "";
            if (reader is null)
            {
                Console.WriteLine($"{rel} {world}지도 아님 ({BigMap.Explain(frame, kingdom)})");
                continue;
            }
            worlds++;
            var sight = WorldReader.Read(frame, reader);
            string loot = sight.Loot is { } l ? $"{l.Item}x{l.Count}" : "-";
            Console.WriteLine($"{rel} 월드 자리={Shown(sight.Position)} 캔것={loot}{(sight.Refused ? " 거절" : "")}");
        }
        Console.WriteLine($"큰 지도 {maps} · 그 밖 {worlds} · 밝던 칸이 가려진 수는 많을 때 {mostCovered} (창으로 보는 문턱 {GatherRunner.MaxCovered}){(invite is null ? "" : $" · 초대 창 {invites}")}");
        return 0;
    }

    /// <summary>
    /// sxs-cli gather-place --shots 폴더 --data data --map gathermap.json
    ///   저장 화면마다 한 줄: 어느 나라의 큰 지도인가 · 흰 네모 · 나라 단추 자리 · 차원문 표시(누를 수 있으면 *) · 「차원문」 창인가. 윈도우에서는 월드 화면의 글에서 읽은 나라도.
    ///   나라를 옮기는 것(<see cref="GatherMover"/>)이 무엇을 보고 누르는지 맞춰 볼 때.
    /// </summary>
    public static int Place(Args a)
    {
        string data = a.Need("data");
        var atlas = GatherAtlas.Parse(File.ReadAllBytes(a.Need("map")));
        var nations = atlas.Kingdoms.Where(k => GatherRoutes.Nations.Contains(k.Id)).ToList();
        var labels = NationRow.Load(data);
        var gate = GateWindow.Load(data);
        var (mark, mark2, mark3) = (WorldReader.LoadMark(data).Mark, WorldReader.LoadMark2(data), WorldReader.LoadMark3(data));
        IShopTextReader? reader = null;
        if (OperatingSystem.IsWindows() && WindowsOcr.Create() is { Ready: true } ocr) reader = new WindowsShopTextReader(ocr);
        int maps = 0, gates = 0, worlds = 0, named = 0;
        foreach (var (file, rel) in OcrCommands.Frames(Path.GetFullPath(a.Need("shots")), a.Get("only")))
        {
            if (OcrCommands.TryLoad(file) is not { Width: ShopLayouts.ScreenWidth, Height: ShopLayouts.ScreenHeight } frame) continue;
            if (GateWindow.Shown(frame, gate))
            {
                gates++;
                Console.WriteLine($"{rel} 「차원문」 창");
                continue;
            }
            if (mark is not null && WorldReader.IsWorld(frame, mark, mark2, mark3))
            {
                worlds++;
                var texts = reader?.Read(frame, WorldReader.PositionField) ?? [];
                int? nation = GatherNames.KingdomIn(texts);
                if (nation is not null) named++;
                Console.WriteLine($"{rel} 월드 나라={nation?.ToString() ?? "?"} 글=[{string.Join(" | ", texts.Where(t => t.Length > 0).Distinct())}]");
                continue;
            }
            var row = labels.OrderBy(l => l.Key).Select(l => (l.Key, At: NationRow.Find(frame, l.Value))).ToList();
            if (row.All(r => r.At is null)) continue;
            maps++;
            var on = nations.Where(k => BigMap.Locate(frame, k) is not null).Select(k => GatherNames.Kingdom(k).Short).ToList();
            Console.WriteLine($"{rel} 큰 지도 나라=[{string.Join(",", on)}] 네모={(BigMap.ViewBox(frame) is { } box ? box.ToString() : "없음")} "
                + $"단추=[{string.Join(" ", row.Select(r => $"{r.Key}{Shown(r.At)}"))}] 차원문=[{string.Join(" ", BigMap.Portals(frame).Select(p => $"({p.X},{p.Y}){(GatherRunner.MapTappable(p.X, p.Y) ? "*" : "")}"))}]");
        }
        Console.WriteLine($"큰 지도 {maps} · 「차원문」 창 {gates} · 월드 {worlds} (나라를 읽은 것 {named})");
        return 0;
    }

    private static string Shown((int X, int Y)? at) => at is { } p ? $"({p.X},{p.Y})" : "(?)";

    /// <summary>
    /// sxs-cli gather --data data --map gathermap.json [--kingdom 11] [--kinds rare,epic] [--spots 3] [--have rare:5] [--only "25,124;70,79"] [--keep 폴더] [--tour yes] [--press yes] [--seconds 600]
    ///   월드 화면(맵 탐색)이나 그 큰 지도를 띄워 둔 채로 부른다. **기본은 안 누른다** — 지금 화면을 읽고 처음 누를 것만 적는다.
    ///   --press yes 를 줘야 누른다 (자기야가 볼 때만). 누르는 것은 미니맵 · 큰 지도의 자리 · 「&lt;」 · 재료뿐.
    ///   --route "11:legendary;12:legendary;13:epic,legendary" 를 주면 그 나라들을 이어서 돈다 (나라를 옮길 때는 나라 단추 · 차원문 · 「전송」 도 누른다 · --kingdom · --kinds · --spots · --have · --only 는 안 본다).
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
        var mark2 = WorldReader.LoadMark2(dataDir);
        var mark3 = WorldReader.LoadMark3(dataDir);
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

        if (a.Get("route") is { } route) return Route(a, s, atlas, route, dataDir, reader, press);

        // 지금 캐릭터 자리에서 가까운 자리부터 (월드 화면이면 좌표를 읽는다)
        (int X, int Y)? start = null;
        var first = s.Emulator.CaptureAsync().GetAwaiter().GetResult();
        if (first.Picture is { } frame && WorldReader.IsWorld(frame, mark, mark2, mark3))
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
        var shots = a.Get("keep") is { } keep ? new GatherShots(Path.GetFullPath(keep), () => DateTime.Now, 1000) : null;
        // --tour yes: 자리마다 화면만 옮겨 세 장씩 남기고 재료는 누르지 않는다 (--keep 과 같이 쓴다)
        bool tour = a.Get("tour") == "yes";
        if (tour && shots is null) throw new ArgumentException("--tour 는 --keep 폴더와 같이 써요.");
        var (sprites, spriteProblem) = NodeSprite.Load(Path.GetFullPath(a.Need("data")));
        if (spriteProblem.Length > 0) s.Say($"재료 그림을 못 읽었어요 — {spriteProblem}");
        else s.Say($"재료 그림 {sprites.Count}장 ({string.Join(" · ", sprites.Keys)}) — 그림이 없는 재료는 파란 빛(영웅 등급) · 보랏빛(가장 귀한 등급)만 눌러요");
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
            WorldMark2 = mark2,
            WorldMark3 = mark3,
            InviteMark = WorldReader.LoadInvite(dataDir),
            Press = press,
            Keep = shots is null ? null : shots.Keep,
            Tour = tour,
            Sprites = sprites,
        });
        var result = runner.RunAsync(plan, room).GetAwaiter().GetResult();
        if (shots is { Saved: > 0 }) s.Say($"장면 {shots.Saved}장을 남겼어요 — {shots.Dir}");
        s.Say($"끝: {result.End}{(result.Why.Length > 0 ? " — " + result.Why : "")} · 들른 자리 {result.Visited} · 빈 자리 {result.Empty} · 캔 것 {result.Got.Count} ({string.Join(" · ", result.Got.Select(g => $"{g.Item}x{g.Count}"))})");
        return result.End is GatherEnd.Done or GatherEnd.LookOnly or GatherEnd.Stopped ? 0 : 1;
    }

    private sealed class Held : IDisposable
    {
        public void Dispose()
        {
        }
    }

    /// <summary>여러 나라 이어서 (창의 「이어서 돌기」 와 같은 몸통). 잠금은 도구가 이미 쥐고 있다.</summary>
    private static int Route(Args a, HomeworkCommand.Session s, GatherAtlas atlas, string route, string dataDir, IShopTextReader reader, bool press)
    {
        var stops = GatherRoutes.Stops(atlas, GatherRoutes.Read(route));
        if (stops.Count == 0) throw new ArgumentException($"--route 에 돌 나라가 없어요 (받은 것: {route})");
        var (sprites, spriteProblem) = NodeSprite.Load(Path.GetFullPath(dataDir));
        var (mark, markProblem) = WorldReader.LoadMark(dataDir);
        var run = GatherTrip.RunAsync(new GatherRequest
        {
            Kingdom = stops[0].Kingdom,
            Spots = [],
            Room = stops[0].Room,
            WorldMark = mark,
            MarkProblem = markProblem,
            WorldMark2 = WorldReader.LoadMark2(dataDir),
            WorldMark3 = WorldReader.LoadMark3(dataDir),
            InviteMark = WorldReader.LoadInvite(dataDir),
            NationLabels = NationRow.Load(dataDir),
            GateMark = GateWindow.Load(dataDir),
            Sprites = sprites,
            SpriteProblem = spriteProblem,
            Emulator = s.Emulator,
            TakeLock = () => new Held(),
            Reader = reader,
            Clock = s.Clock,
            Random = s.Random,
            Say = s.Say,
            StopRequested = s.StopRequested,
            Press = press,
            Shots = a.Get("keep") is { } keep ? new GatherShots(Path.GetFullPath(keep), () => DateTime.Now, 1000) : null,
        }, stops).GetAwaiter().GetResult();
        return run.End is TripEnd.Done or TripEnd.LookOnly or TripEnd.Stopped ? 0 : 1;
    }

    /// <summary>
    /// sxs-cli gather-rings --shot 화면.png --at "310,880;425,810" — 저장 화면의 그 점들 둘레에서 재료의 빛을 찾아 본다 (재료 알아보기를 맞춰 볼 때).
    /// sxs-cli gather-rings --shots 폴더 [--light purple] — 저장 화면을 통째로 훑어 그 색의 빛이 걸린 곳을 적는다 (다른 것에 얼마나 걸리는지 볼 때 · 기본 purple).
    /// sxs-cli gather-rings --shots 폴더 --rift yes — 저장 화면을 훑어 「공허의 틈」 으로 보이는 곳을 적는다.
    /// --step 8 을 주면 빛을 그 간격으로 촘촘히 대 본다 (기본 28점 · 같은 빛도 가운데가 몇 점씩 달리 잡힌다).
    /// </summary>
    public static int Rings(Args a)
    {
        static string Name(NodeLight light) => light switch { NodeLight.Purple => "보랏빛", NodeLight.Blue => "파란빛", NodeLight.White => "흰빛", _ => "아님" };
        if (a.Get("shots") is { } all && a.Get("rift") == "yes")
        {
            // 화면을 훑어 「공허의 틈」 으로 보이는 곳이 있는 화면을 적는다 (틈이 아닌 것에 걸리는지 볼 때)
            int seen = 0, with = 0;
            foreach (var (file, rel) in OcrCommands.Frames(Path.GetFullPath(all), a.Get("only")))
            {
                if (OcrCommands.TryLoad(file) is not { Width: ShopLayouts.ScreenWidth, Height: ShopLayouts.ScreenHeight } shot) continue;
                seen++;
                var at = new List<string>();
                double most = 0;
                for (int y = 400; y <= 1200; y += 40)
                    for (int x = 60; x <= 840; x += 40)
                    {
                        double share = NodeFinder.RiftNear(shot, x, y);
                        most = Math.Max(most, share);
                        if (share >= NodeFinder.RiftShare) at.Add($"({x},{y})");
                    }
                if (most >= 0.02) Console.WriteLine($"{rel} 가장 큰 몫={most:0.00} {string.Join(" ", at.Take(6))}");
                if (at.Count == 0) continue;
                with++;
            }
            Console.WriteLine($"화면 {seen}장 중 공허의 틈이 걸린 화면 {with}장");
            return 0;
        }
        if (a.Get("shots") is { } shots)
        {
            var want = (a.Get("light") ?? "purple") switch { "blue" => NodeLight.Blue, "white" => NodeLight.White, _ => NodeLight.Purple };
            int frames = 0, withHit = 0;
            foreach (var (file, rel) in OcrCommands.Frames(Path.GetFullPath(shots), a.Get("only")))
            {
                if (OcrCommands.TryLoad(file) is not { Width: ShopLayouts.ScreenWidth, Height: ShopLayouts.ScreenHeight } shot) continue;
                frames++;
                var hits = new List<NodeHit>();
                // --step 8 처럼 촘촘히 대면 같은 빛도 가운데가 몇 점씩 달리 잡힌다 (틈 가리기가 그 차이에 흔들리는지 볼 때)
                int step = a.Int("step", NodeFinder.Reach * 2), same = step < NodeFinder.Reach * 2 ? 1 : 20;
                for (int y = 300; y <= 1300; y += step)
                    for (int x = 80; x <= 820; x += step)
                    {
                        var hit = NodeFinder.Probe(shot, x, y);
                        if (hit.Light == want && !hits.Any(h => Math.Abs(h.X - hit.X) <= same && Math.Abs(h.Y - hit.Y) <= same)) hits.Add(hit);
                    }
                if (hits.Count == 0) continue;
                withHit++;
                Console.WriteLine($"{rel} {string.Join(" ", hits.Select(h => $"({h.X},{h.Y}){(NodeFinder.NearRift(shot, h.X, h.Y) ? " [공허의 틈]" : "")} 틈={NodeFinder.RiftNear(shot, h.X, h.Y):0.00} 빛={h.Hits} 흰={h.White} 파랑={h.Blue} 보라={h.Purple} 이어진={h.Longest} 맞은편={h.Across} R={h.Radius} {NodeFinder.Marks(shot, h)}"))}");
            }
            Console.WriteLine($"화면 {frames}장 중 {Name(want)}이 걸린 화면 {withHit}장");
            return 0;
        }
        var frame = Sxs.Core.Vision.Picture.Load(a.Need("shot"));
        foreach (string at in a.Need("at").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = at.Split(',').Select(int.Parse).ToArray();
            var hit = NodeFinder.Probe(frame, p[0], p[1]);
            Console.WriteLine($"({p[0]},{p[1]}) {Name(hit.Light)} 빛={hit.Hits} 흰={hit.White} 파랑={hit.Blue} 보라={hit.Purple} 이어진={hit.Longest} 맞은편={hit.Across} 자리=({hit.X},{hit.Y}) R={hit.Radius} {NodeFinder.Marks(frame, hit)}");
        }
        return 0;
    }

    /// <summary>
    /// sxs-cli gather-sprites --shots 폴더 --nodes data\gather\nodes [--min 0.5] — 저장 화면을 통째로 훑어 재료 그림이 맞는 곳을 적는다
    /// (재료 그림을 맞춰 볼 때 — 진짜 재료에서 얼마나 맞고 다른 것에서 얼마나 걸리는지).
    /// </summary>
    public static int Sprites(Args a)
    {
        var sprites = NodeSprite.LoadAll(Path.GetFullPath(a.Need("nodes")));
        double min = double.Parse(a.Get("min") ?? "0.5", System.Globalization.CultureInfo.InvariantCulture);
        Console.WriteLine($"재료 그림 {sprites.Count}장: {string.Join(" · ", sprites.Values.Select(s => $"{s.Name}({s.Width}x{s.Height} · {s.Points}점)"))}");
        int step = NodeSprite.Reach * 2 - 8;
        foreach (var (file, rel) in OcrCommands.Frames(Path.GetFullPath(a.Need("shots")), a.Get("only")))
        {
            if (OcrCommands.TryLoad(file) is not { Width: ShopLayouts.ScreenWidth, Height: ShopLayouts.ScreenHeight } frame) continue;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var found = new List<string>();
            foreach (var sprite in sprites.Values)
            {
                var hits = new List<SpriteHit>();
                for (int y = 300; y <= 1300; y += step)
                    for (int x = 80; x <= 820; x += step)
                    {
                        var hit = sprite.Probe(frame, x, y);
                        if (hit.Share < min) continue;
                        // 같은 것을 이웃한 두 점에서 찾으면 더 잘 맞은 쪽을 남긴다
                        int same = hits.FindIndex(h => Math.Abs(h.X - hit.X) <= 12 && Math.Abs(h.Y - hit.Y) <= 12);
                        if (same < 0) hits.Add(hit);
                        else if (hit.Share > hits[same].Share) hits[same] = hit;
                    }
                found.AddRange(hits.OrderByDescending(h => h.Share).Select(h => $"{sprite.Name}@({h.X},{h.Y})={h.Share:0.00}"));
            }
            Console.WriteLine($"{rel} {(found.Count == 0 ? "-" : string.Join(" ", found))} {watch.ElapsedMilliseconds}ms");
        }
        return 0;
    }
}
