using Sxs.Core.Emulators;
using Sxs.Core.Homework;
using Sxs.Core.Maps;
using Sxs.Core.Run;
using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>캘 자리 하나: 지도에 표시된 자리 (게임 좌표) 와 그 재료.</summary>
public sealed record GatherTarget(GatherKind Kind, string Item, int X, int Y)
{
    public string Shown => $"{GatherNames.Item(Item)} ({X}, {Y})";
}

/// <summary>자동 채집에 필요한 것들.</summary>
public sealed record GatherParts
{
    public required IEmulator Emulator { get; init; }
    public required IClock Clock { get; init; }
    public required IRandom Random { get; init; }
    public required Action<string> Say { get; init; }
    public Func<bool> StopRequested { get; init; } = () => false;

    /// <summary>월드 화면의 글자 읽기 (좌표 · 캔 것 · 알림).</summary>
    public required IShopTextReader Reader { get; init; }

    public required GatherKingdom Kingdom { get; init; }

    /// <summary>월드 화면을 알아보는 조각 (data/gather/world.png).</summary>
    public required Picture WorldMark { get; init; }

    /// <summary>false = 보기만: 처음 누를 것까지만 적고 끝낸다 (에뮬레이터는 <see cref="DryEmulator"/> 로 감싸서 넘긴다).</summary>
    public bool Press { get; init; }
}

public enum GatherEnd
{
    /// <summary>자리를 다 돌았다 (또는 한도가 다 찼다).</summary>
    Done,
    /// <summary>보기만 하는 판이라 처음 누를 곳에서 끝냈다.</summary>
    LookOnly,
    Stopped,
    /// <summary>모르는 화면 · 생각과 다른 화면 — 더 누르지 않고 멈췄다.</summary>
    Lost,
    NoShot,
}

public sealed record GatherGot(GatherTarget Spot, string Item, int Count);

public sealed record GatherResult(GatherEnd End, string Why, IReadOnlyList<GatherGot> Got, int Visited, int Empty);

/// <summary>
/// 표시된 자리를 돌며 재료를 캔다. 월드 화면(맵 탐색)이나 그 큰 지도에서 시작한다.
/// 한 자리마다: 미니맵을 눌러 큰 지도 → 자리가 안 보이면 지도를 끌고 → 자리를 눌러 흰 네모를 옮기고 (네모 가운데를 읽어 확인) →
/// 「&lt;」 로 닫으면 월드 화면이 그 자리를 비춘다 → 둘레 세 칸 안에서 재료의 빛을 찾아 (두 번 넘게 보인 칸) → 재료를 누르고,
/// 「감자x4」 띠가 뜰 때까지 기다린다 (캐릭터가 서 있는데 안 캐지면 다시 누른다 — 한 번에는 안 될 수 있다).
/// **누르는 것은 미니맵 · 지도의 자리 · 「&lt;」 · 재료뿐**이고, 월드 화면도 큰 지도도 아닌 화면에서는 아무것도 안 누르고 멈춘다.
/// </summary>
public sealed class GatherRunner(GatherParts parts)
{
    public static readonly (int X, int Y) Minimap = (770, 222), Back = (93, 1524);

    /// <summary>표시된 자리에서 이만큼(칸) 안에서 재료를 찾는다 (실제로는 한두 칸 떨어져 있었다).</summary>
    public const int Around = 3;

    /// <summary>재료를 누른 뒤 띠를 기다리는 끝 (차원문 + 걷기 34칸이 12초였다).</summary>
    public const int GatherWaitMs = 75_000;

    public const int MaxNodeTaps = 8;

    private readonly GatherParts _p = parts;

    private enum Screen { World, Map, Other, NoShot }

    private sealed record Look(Screen Kind, Picture? Frame, BigMapFix? Fix);

    private enum Visit { Got, Empty, Full, NotGathered, Skipped, LookOnly, Stopped, Lost, NoShot }

    private sealed record VisitResult(Visit Kind, string Why = "", string Item = "", int Count = 0);

    /// <summary>자리를 차례로 돈다. room = 등급마다 오늘 더 캘 수 있는 수.</summary>
    public async Task<GatherResult> RunAsync(IReadOnlyList<GatherTarget> spots, IReadOnlyDictionary<GatherKind, int> room, CancellationToken ct = default)
    {
        var got = new List<GatherGot>();
        var left = new Dictionary<GatherKind, int>(room);
        var missed = new Dictionary<GatherKind, int>();
        int visited = 0, empty = 0;
        GatherResult End(GatherEnd end, string why) => new(end, why, got, visited, empty);

        foreach (var spot in spots)
        {
            if (_p.StopRequested()) return End(GatherEnd.Stopped, "멈춰 달라는 요청이 와서 멈춰요");
            if (left.GetValueOrDefault(spot.Kind) <= 0) continue;
            _p.Say($"{spot.Shown} 자리로 가요");
            var visit = await VisitAsync(spot, ct);
            visited++;
            switch (visit.Kind)
            {
                case Visit.Got:
                    got.Add(new GatherGot(spot, visit.Item, visit.Count));
                    left[spot.Kind]--;
                    missed[spot.Kind] = 0;
                    _p.Say($"  캤어요: {visit.Item} x{visit.Count} (이 등급 남은 수 {left[spot.Kind]})");
                    break;
                case Visit.Empty:
                    empty++;
                    _p.Say("  재료가 안 보여요 — 다음 자리로");
                    break;
                case Visit.Full:
                    left[spot.Kind] = 0;
                    _p.Say($"  하루 한도가 찼다는 알림이에요 ({visit.Why}) — 이 등급은 그만해요");
                    break;
                case Visit.NotGathered:
                    missed[spot.Kind] = missed.GetValueOrDefault(spot.Kind) + 1;
                    _p.Say($"  {visit.Why}");
                    if (missed[spot.Kind] >= 2)
                    {
                        left[spot.Kind] = 0;
                        _p.Say("  두 번 이어서 안 캐졌어요 — 한도가 찬 것으로 보고 이 등급은 그만해요");
                    }
                    break;
                case Visit.Skipped:
                    _p.Say($"  {visit.Why} — 다음 자리로");
                    break;
                case Visit.LookOnly:
                    return End(GatherEnd.LookOnly, visit.Why);
                case Visit.Stopped:
                    return End(GatherEnd.Stopped, "멈춰 달라는 요청이 와서 멈춰요");
                case Visit.NoShot:
                    return End(GatherEnd.NoShot, "화면을 못 찍어서 멈춰요");
                default:
                    return End(GatherEnd.Lost, visit.Why);
            }
        }
        return End(GatherEnd.Done, "");
    }

    private async Task<VisitResult> VisitAsync(GatherTarget spot, CancellationToken ct)
    {
        if (_p.Kingdom.Cell((spot.X, spot.Y)) is not var (cellX, cellY)) return new(Visit.Lost, "지도 자료에 좌표의 원점이 없어요");

        // 1) 큰 지도 열기
        var look = await LookAsync(ct);
        if (look.Kind == Screen.World)
        {
            if (!await TapAsync(Minimap.X, Minimap.Y, 24, "미니맵(큰 지도 열기)", ct)) return new(Visit.LookOnly, "보기만 하는 판이라 여기까지예요 (다음 = 미니맵을 눌러 큰 지도 열기)");
            look = await WaitAsync(Screen.Map, 6000, ct);
        }
        if (look.Kind == Screen.NoShot) return new(Visit.NoShot);
        if (look.Kind != Screen.Map) return new(Visit.Lost, "월드 화면도 그 나라의 큰 지도도 아니라서 아무것도 안 누르고 멈춰요");

        // 2) 흰 네모를 자리로
        (double X, double Y)? center = null;
        for (int tries = 0; tries < 30 && center is null; tries++)
        {
            if (_p.StopRequested()) return new(Visit.Stopped);
            var fix = look.Fix!;
            var at = fix.PixelOf(cellX, cellY);
            if (MapTappable(at.X, at.Y))
            {
                if (!await TapAsync(at.X, at.Y, 3, $"지도의 {spot.Shown}", ct)) return new(Visit.LookOnly, $"보기만 하는 판이라 여기까지예요 (다음 = 큰 지도의 ({at.X}, {at.Y}) 를 눌러 네모 옮기기)");
                await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 700, 1000)), ct);
                look = await LookAsync(ct);
                if (look.Kind == Screen.NoShot) return new(Visit.NoShot);
                if (look.Kind != Screen.Map) return new(Visit.Lost, "지도를 눌렀더니 다른 화면이 나와서 멈춰요");
                if (BigMap.ViewBox(look.Frame!) is { } box && look.Fix!.GameAt(_p.Kingdom, (box.X0 + box.X1) / 2.0, (box.Y0 + box.Y1) / 2.0) is { } seen)
                {
                    var onScreen = new WorldView(seen.X, seen.Y).PixelOf(spot.X, spot.Y);
                    if (Math.Abs(onScreen.X - WorldView.MidX) <= 150 && Math.Abs(onScreen.Y - WorldView.MidY) <= 220) center = seen;
                }
            }
            else
            {
                // 자리가 화면 가운데로 오게 지도를 끈다 (한 번에 많아야 560 · 760점 — 손가락이 범례 · 확대 막대 · 아래 단추에 안 닿는 만큼)
                int dx = Math.Clamp(WorldView.MidX - at.X, -560, 560), dy = Math.Clamp(WorldView.MidY - at.Y, -760, 760);
                int x0 = WorldView.MidX - dx / 2, y0 = 820 - dy / 2;
                int ms = Human.ToInt(Human.Uniform(_p.Random, 600, 800));
                _p.Say($"  지도 끌기 ({x0},{y0} → {x0 + dx},{y0 + dy} · {ms}ms)");
                await _p.Emulator.PressAsync(x0, y0, x0 + dx, y0 + dy, ms, ct);
                if (!_p.Press) return new(Visit.LookOnly, "보기만 하는 판이라 여기까지예요 (다음 = 자리가 보이게 큰 지도 끌기)");
                await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 1000, 1400)), ct);
                look = await LookAsync(ct);
                if (look.Kind == Screen.NoShot) return new(Visit.NoShot);
                if (look.Kind != Screen.Map) return new(Visit.Lost, "지도를 끌었더니 다른 화면이 나와서 멈춰요");
            }
        }
        if (center is not { } middle)
        {
            // 지도는 연 채로 둔다 → 다음 자리는 여기서 이어 간다
            return new(Visit.Skipped, "흰 네모를 그 자리에 못 맞췄어요");
        }

        // 3) 지도 닫기 → 월드 화면이 그 자리를 비춘다
        await TapAsync(Back.X, Back.Y, 14, "「<」(지도 닫기)", ct);
        look = await WaitAsync(Screen.World, 6000, ct);
        if (look.Kind == Screen.NoShot) return new(Visit.NoShot);
        if (look.Kind != Screen.World) return new(Visit.Lost, "지도를 닫았는데 월드 화면이 아니라서 멈춰요");
        var view = new WorldView(middle.X, middle.Y);

        // 4) 재료 찾기: 세 번 보고 두 번 넘게 빛이 보인 칸 (가까운 칸부터)
        var seenAt = new Dictionary<(int X, int Y), (int Times, NodeHit Best)>();
        for (int n = 0; n < 3; n++)
        {
            if (n > 0)
            {
                await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 300, 500)), ct);
                look = await LookAsync(ct);
                if (look.Kind == Screen.NoShot) return new(Visit.NoShot);
                if (look.Kind != Screen.World) return new(Visit.Lost, "재료를 찾는 중에 다른 화면이 나와서 멈춰요");
            }
            foreach (var (gx, gy) in Near(spot))
            {
                var at = view.PixelOf(gx, gy);
                if (!WorldTappable(at.X, at.Y)) continue;
                var hit = NodeFinder.Probe(look.Frame!, at.X, at.Y);
                if (!hit.IsNode) continue;
                var old = seenAt.GetValueOrDefault((gx, gy));
                seenAt[(gx, gy)] = (old.Times + 1, hit.Longest > old.Best.Longest ? hit : old.Best);
            }
        }
        var found = seenAt.Where(s => s.Value.Times >= 2)
            .OrderBy(s => Math.Max(Math.Abs(s.Key.X - spot.X), Math.Abs(s.Key.Y - spot.Y))).ThenByDescending(s => s.Value.Best.Longest).ToList();
        if (found.Count == 0) return new(Visit.Empty);
        var node = found[0];
        _p.Say($"  재료가 ({node.Key.X}, {node.Key.Y}) 칸에 보여요 (화면 {node.Value.Best.X},{node.Value.Best.Y} · 빛 {node.Value.Best.Hits}칸 · 이어진 {node.Value.Best.Longest}칸)");

        // 5) 재료 누르고 띠 기다리기
        var start = _p.Clock.Now;
        var lastTap = DateTime.MinValue;
        (int X, int Y)? last = null;
        int taps = 0, still = 0;
        bool moved = false;
        while (true)
        {
            if (_p.StopRequested()) return new(Visit.Stopped);
            bool waited = (_p.Clock.Now - lastTap).TotalMilliseconds >= 2500;
            if (taps == 0 || (still >= 2 && waited))
            {
                if (taps >= MaxNodeTaps) return new(Visit.NotGathered, moved ? "다가갔는데 눌러도 안 캐져요" : "재료를 눌러도 움직이지 않아요");
                if (!await TapAsync(node.Value.Best.X, node.Value.Best.Y, 10, "재료", ct)) return new(Visit.LookOnly, $"보기만 하는 판이라 여기까지예요 (다음 = 재료 ({node.Value.Best.X}, {node.Value.Best.Y}) 누르기)");
                taps++;
                lastTap = _p.Clock.Now;
                still = 0;
            }
            await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 900, 1300)), ct);
            look = await LookAsync(ct);
            if (look.Kind == Screen.NoShot) return new(Visit.NoShot);
            if (look.Kind != Screen.World) return new(Visit.Lost, "캐는 중에 다른 화면이 나와서 멈춰요");
            var sight = WorldReader.Read(look.Frame!, _p.Reader);
            if (sight.Loot is { } loot) return new(Visit.Got, "", loot.Item, loot.Count);
            if (sight.Full) return new(Visit.Full, sight.Notice);
            if (sight.Notice.Length > 0 && !sight.Refused) _p.Say($"  (알림: {sight.Notice})");
            if (sight.Position is { } now)
            {
                if (last is { } before && before == now) still++;
                else
                {
                    if (last is not null) moved = true;
                    still = 0;
                }
                last = now;
            }
            if ((_p.Clock.Now - start).TotalMilliseconds >= GatherWaitMs)
                return new(Visit.NotGathered, moved ? "다가갔는데 시간 안에 안 캐졌어요" : "시간 안에 안 캐졌어요");
        }
    }

    /// <summary>자리 둘레의 걸을 수 있는 칸 (풀밭) — 가까운 것부터.</summary>
    private IEnumerable<(int X, int Y)> Near(GatherTarget spot)
    {
        var all = new List<(int X, int Y)>();
        for (int dy = -Around; dy <= Around; dy++)
            for (int dx = -Around; dx <= Around; dx++)
            {
                int gx = spot.X + dx, gy = spot.Y + dy;
                if (_p.Kingdom.Cell((gx, gy)) is not var (cx, cy) || cx < 0 || cy < 0 || cx >= _p.Kingdom.Width || cy >= _p.Kingdom.Height) continue;
                if (_p.Kingdom.Ground[cy * _p.Kingdom.Width + cx] == '.') all.Add((gx, gy));
            }
        return all.OrderBy(c => Math.Max(Math.Abs(c.X - spot.X), Math.Abs(c.Y - spot.Y)));
    }

    /// <summary>큰 지도에서 눌러도 되는 곳 (범례 · 확대 막대 · 아래 단추 · 제목을 피한다).</summary>
    public static bool MapTappable(int x, int y) => x >= 60 && x <= 630 && y >= 380 && y <= 1260;

    /// <summary>월드 화면에서 눌러도 되는 곳 (위의 정보 · 미니맵 · 오른쪽 배너 · 아래 채팅과 단추를 피한다).</summary>
    public static bool WorldTappable(int x, int y) => x >= NodeFinder.Margin && x <= 900 - NodeFinder.Margin && y >= 390 && y <= 1205 && !(x >= 740 && y <= 570);

    private BigMapFix? _lastFix;

    private async Task<Look> LookAsync(CancellationToken ct)
    {
        var shot = await _p.Emulator.CaptureAsync(ct);
        if (shot.Picture is not { Width: EmulatorProbe.ExpectedWidth, Height: EmulatorProbe.ExpectedHeight } frame) return new Look(Screen.NoShot, null, null);
        if (WorldReader.IsWorld(frame, _p.WorldMark)) return new Look(Screen.World, frame, null);
        if (BigMap.Locate(frame, _p.Kingdom, _lastFix) is not { } fix) return new Look(Screen.Other, frame, null);
        _lastFix = fix;
        return new Look(Screen.Map, frame, fix);
    }

    private async Task<Look> WaitAsync(Screen want, int waitMs, CancellationToken ct)
    {
        var start = _p.Clock.Now;
        while (true)
        {
            var look = await LookAsync(ct);
            if (look.Kind == want || (_p.Clock.Now - start).TotalMilliseconds >= waitMs || _p.StopRequested()) return look;
            await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 400, 800)), ct);
        }
    }

    /// <summary>누른다. 보기만 하는 판이면 (에뮬레이터가 기록만 남기고) false.</summary>
    private async Task<bool> TapAsync(int x, int y, int half, string what, CancellationToken ct)
    {
        var tap = Human.PickTap(_p.Random, new Box(x - half, y - half, x + half, y + half));
        _p.Say($"  {what} 누르기 ({tap.Shown})");
        await _p.Emulator.PressAsync(tap.X, tap.Y, tap.X2, tap.Y2, tap.DurationMs, ct);
        return _p.Press;
    }

    /// <summary>나라의 표시된 자리를 가까운 것끼리 이어 돌 차례로 (start 에서 가장 가까운 자리부터).</summary>
    public static IReadOnlyList<GatherTarget> Plan(GatherKingdom kingdom, IReadOnlySet<GatherKind> kinds, (int X, int Y)? start = null)
    {
        var rest = new List<GatherTarget>();
        foreach (var layer in kingdom.Layers)
        {
            if (!kinds.Contains(layer.Kind)) continue;
            foreach (var spot in layer.Spots)
                if (kingdom.Game(spot) is { } at) rest.Add(new GatherTarget(layer.Kind, layer.Name, at.X, at.Y));
        }
        var order = new List<GatherTarget>();
        var here = start ?? (rest.Count > 0 ? (rest[0].X, rest[0].Y) : (0, 0));
        while (rest.Count > 0)
        {
            var next = rest.MinBy(s => Math.Abs(s.X - here.X) + Math.Abs(s.Y - here.Y))!;
            rest.Remove(next);
            order.Add(next);
            here = (next.X, next.Y);
        }
        return order;
    }
}
