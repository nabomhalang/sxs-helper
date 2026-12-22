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

    /// <summary>월드 화면을 알아보는 둘째 조각 (data/gather/world2.png · 첫째가 말풍선에 덮였을 때). 없으면 첫째만 본다.</summary>
    public Picture? WorldMark2 { get; init; }

    /// <summary>셋째 조각 (data/gather/world3.png · 얼굴 단추 — 하나 남은 탐색 단추가 말풍선에 덮였을 때). 없으면 탐색 단추만 본다.</summary>
    public Picture? WorldMark3 { get; init; }

    /// <summary>초대 띠의 수락 단추 그림 (data/gather/invite.png · <see cref="InviteBanner"/>). 없으면 초대 띠를 못 알아본다.</summary>
    public Picture? InviteMark { get; init; }

    /// <summary>false = 보기만: 처음 누를 것까지만 적고 끝낸다 (에뮬레이터는 <see cref="DryEmulator"/> 로 감싸서 넘긴다).</summary>
    public bool Press { get; init; }

    /// <summary>헷갈린 장면을 남기는 곳 (이름표 · 그 화면). 없으면 안 남긴다.</summary>
    public Action<string, Picture>? Keep { get; init; }

    /// <summary>재료의 그림 (data/gather/nodes · <see cref="NodeSprite.Load"/>). 빛만으로 못 믿는 재료(감자)는 이 그림이 맞을 때만 누른다.</summary>
    public IReadOnlyDictionary<string, NodeSprite> Sprites { get; init; } = NodeSprite.None;

    /// <summary>큰 지도 읽기 (<see cref="BigMap.Locate"/>). 시험에서 「이 장면은 못 읽는다」 를 꾸밀 때만 바꾼다.</summary>
    public Func<Picture, GatherKingdom, BigMapFix?, BigMapFix?> Locate { get; init; } = BigMap.Locate;

    /// <summary>
    /// 둘러보기: 자리마다 화면만 옮겨서 세 장을 남기고 **재료는 누르지 않는다** (새 재료가 화면에 어떻게 보이는지 모을 때).
    /// 누르는 것은 미니맵 · 큰 지도의 자리 · 「&lt;」 뿐이다.
    /// </summary>
    public bool Tour { get; init; }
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

/// <param name="Unread">재료에 닿았는데 캔 것도 알림도 못 읽은 자리 수 (띠가 2초쯤만 떠서 놓칠 수 있다 — 캔 것으로 치되 따로 센다).</param>
public sealed record GatherResult(GatherEnd End, string Why, IReadOnlyList<GatherGot> Got, int Visited, int Empty, int Unread = 0);

/// <summary>
/// 표시된 자리를 돌며 재료를 캔다. 월드 화면(맵 탐색)이나 그 큰 지도에서 시작한다.
/// 한 자리마다: 미니맵을 눌러 큰 지도 → 자리가 안 보이면 지도를 끌고 → 자리를 눌러 흰 네모를 옮기고 (네모 가운데를 읽어 확인) →
/// 「&lt;」 로 닫으면 월드 화면이 그 자리를 비춘다 → 둘레 세 칸 안에서 재료를 찾아 (그림이 있는 재료는 그림 · 없으면 파란 빛 · 두 번 넘게 보인 칸) → 재료를 누르고,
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

    /// <summary>재료 하나를 누르는 횟수의 끝 (거절 알림이 2초쯤 떠 있어서 그동안 한두 번 더 누르게 된다).</summary>
    public const int MaxNodeTaps = 12;

    /// <summary>재료에 닿은 뒤 띠 · 알림을 기다리는 시간 (캐는 막대 1초 + 띠 2초쯤).</summary>
    public const int ArrivedWaitMs = 7_000;

    /// <summary>캔 것을 못 읽었을 때 남기는, 닿기 전의 마지막 장면 수.</summary>
    public const int BeforeShots = 4;

    /// <summary>캔 것을 못 읽은 자리가 이만큼 이어지면 그 등급을 그만한다 (한도 알림을 못 읽는 것일 수 있어서).</summary>
    public const int MaxUnread = 3;

    /// <summary>한 자리에서 큰 지도를 누르는 횟수의 끝 (눌러도 흰 네모를 못 맞추면 그 자리는 건너뛴다).</summary>
    public const int MaxMapTaps = 3;

    /// <summary>큰 지도에서 자리를 못 맞춘 것이 이만큼 이어지면 통째로 멈춘다 (지도를 잘못 읽고 있는 것일 수 있어서).</summary>
    public const int MaxSkipped = 3;

    /// <summary>다시 누르려는데 재료의 빛이 이만큼 이어서 안 보이면 그 재료는 없어진 것으로 본다.</summary>
    public const int MaxGone = 6;

    /// <summary>
    /// 미니맵 · 「&lt;」 를 누르는 횟수의 끝. 한 번에 안 먹을 때가 있다 (12-19 실제 게임: 「&lt;」 를 일곱 번은 잘 닫다가 여덟 번째에 안 닫혀서 통째로 멈췄다).
    /// 다시 누르는 것은 **방금 본 화면이 아직 그 화면일 때만**이다.
    /// </summary>
    public const int MaxDoorTaps = 3;

    /// <summary>미니맵 · 「&lt;」 를 누른 뒤 화면이 바뀌기를 기다리는 시간 (한 번마다).</summary>
    public const int DoorWaitMs = 3000;

    /// <summary>큰 지도를 누르거나 끈 뒤 지도로 안 읽히면 이만큼은 다시 본다 (한 장만 보고 「다른 화면」 이라 하지 않는다 — 끌린 지도가 미끄러지는 중일 수 있다).</summary>
    public const int MapSettleMs = 2500;

    /// <summary>
    /// 초대 띠가 스스로 사라지기를 기다리는 가장 긴 시간. 띠 아래의 줄어드는 막대가 남은 시간인데, 처음부터 끝까지 얼마나 걸리는지는 못 쟀다
    /// (12-21 에 본 한 장은 막대가 거의 다 줄어 있었다) — 넉넉히 1분.
    /// </summary>
    public const int InviteWaitMs = 60_000;

    /// <summary>초대 띠가 안 보이는 장면이 이만큼 이어져야 「사라졌다」 로 본다 (나가는 중의 한 장에 속지 않게).</summary>
    public const int InviteClearShots = 2;

    /// <summary>
    /// 화면을 이만큼 이어서 못 찍어야 멈춘다 (사이에 1 ~ 1.5초 쉰다). 12-22 실제 게임: 「<」 를 누른 뒤 한 번 못 찍은 것으로 판이 끝났다 —
    /// 그 앞뒤로 같은 날 수천 장은 잘 찍혔다. 다시 찍는 동안에는 아무것도 누르지 않는다 (누를지는 찍힌 화면을 보고 정한다).
    /// </summary>
    public const int MaxShotTries = 3;

    private readonly GatherParts _p = parts;

    // 보기만 하는 판은 부른 쪽이 잊어도 여기서 막는다 (누르는 명령이 진짜 에뮬레이터로 가지 않게)
    private readonly IEmulator _emulator = parts.Press || parts.Emulator is DryEmulator ? parts.Emulator : new DryEmulator(parts.Emulator, parts.Say);

    private enum Screen { World, Map, Other, NoShot }

    /// <param name="Invite">초대 띠가 떠 있는 화면이다 (기다리지 않고 본 것 — 이 화면에서는 누르지 않는다).</param>
    /// <summary>Unlocated = 큰 지도 읽기(<see cref="GatherParts.Locate"/>)만 못 한 장면 (그 밖의 까닭으로 Other 인 장면 — 초대 띠를 기다리다 그만둠 · 지도 위의 창 — 과 가른다).</summary>
    private sealed record Look(Screen Kind, Picture? Frame, BigMapFix? Fix, bool Invite = false, bool Unlocated = false);

    private enum Visit { Got, Unread, Empty, Full, NotGathered, Skipped, LookOnly, Stopped, Lost, NoShot }

    private sealed record VisitResult(Visit Kind, string Why = "", string Item = "", int Count = 0);

    /// <summary>자리를 차례로 돈다. room = 등급마다 오늘 더 캘 수 있는 수.</summary>
    public async Task<GatherResult> RunAsync(IReadOnlyList<GatherTarget> spots, IReadOnlyDictionary<GatherKind, int> room, CancellationToken ct = default)
    {
        var got = new List<GatherGot>();
        var left = new Dictionary<GatherKind, int>(room);
        var missed = new Dictionary<GatherKind, int>();
        var blind = new Dictionary<GatherKind, int>();
        var notes = new List<string>();          // 중간에 그만한 등급과 까닭 (다 돈 것처럼 보이지 않게 결과에 적는다)
        int visited = 0, empty = 0, unread = 0, skippedInRow = 0;
        GatherResult End(GatherEnd end, string why) => new(end, why.Length > 0 || notes.Count == 0 ? why : string.Join(" · ", notes), got, visited, empty, unread);

        foreach (var spot in spots)
        {
            if (_p.StopRequested()) return End(GatherEnd.Stopped, "멈춰 달라는 요청이 와서 멈춰요");
            if (left.GetValueOrDefault(spot.Kind) <= 0) continue;
            _p.Say($"{spot.Shown} 자리로 가요");
            var visit = await VisitAsync(spot, ct);
            visited++;
            // 못 캔 자리는 마지막으로 본 화면을 남긴다 (왜 못 캤는지 나중에 볼 수 있게 — 캔 자리는 재료를 찾은 장면이 이미 남았다)
            if (!_p.Tour && _lastFrame is { } last && visit.Kind switch
                {
                    Visit.Empty => "empty", Visit.Unread => "unread", Visit.Full => "full", Visit.NotGathered => "notgathered", Visit.Skipped => "skipped", Visit.Lost => "lost", Visit.NoShot when !_shotStopped => "noshot", _ => null,
                } is { } tag) _p.Keep?.Invoke(tag, last);
            if (visit.Kind != Visit.Skipped) skippedInRow = 0;
            string name = GatherNames.Item(spot.Item);
            switch (visit.Kind)
            {
                case Visit.Got:
                    // 받침만 잘못 읽은 이름은 이 자리의 재료 이름으로 적는다 (「가가밤」 → 갑각밤)
                    bool misread = !Contains(visit.Item, name) && Misread(visit.Item, name);
                    got.Add(new GatherGot(spot, misread ? name : visit.Item, visit.Count));
                    missed[spot.Kind] = blind[spot.Kind] = 0;
                    if (misread)
                    {
                        left[spot.Kind]--;
                        _p.Say($"  캤어요: {name} x{visit.Count} (이 등급 남은 수 {left[spot.Kind]} · 띠는 「{visit.Item}」 로 읽힘)");
                    }
                    else if (SameItem(visit.Item, name))
                    {
                        left[spot.Kind]--;
                        _p.Say($"  캤어요: {visit.Item} x{visit.Count} (이 등급 남은 수 {left[spot.Kind]})");
                    }
                    else if (!GatherNames.Confirmed(spot.Item) && !_p.Kingdom.Layers.Any(l => SameItem(visit.Item, GatherNames.Item(l.Name))))
                    {
                        // 이 자리의 이름이 짐작이고(게임에서 본 적 없음), 캔 것이 이 나라의 어느 재료 이름도 아니다 = 우리 표의 이름이 게임과 다른 것이다 → 이 자리의 재료로 센다.
                        // 12-21 실제 게임: 「꽃잎어」 를 표에 「꽃잎 물고기」 로 적어 둬서 세 번 캐고도 그 등급의 수를 하나도 안 줄였다.
                        // 게임에서 확인한 이름(감자 · 두두베리 · 갑각밤 · 꽃잎어)의 자리에서 모르는 이름이 캐지면 다른 것을 캔 것이다 (안개의 나라의 조개도 파란 빛이 돈다) → 아래로.
                        left[spot.Kind]--;
                        _p.Say($"  캤어요: {visit.Item} x{visit.Count} (이 등급 남은 수 {left[spot.Kind]} · 우리 표의 이름은 「{name}」)");
                    }
                    else
                    {
                        // 자리 옆의 다른 재료를 캤다 (빛이 도는 것은 다 재료로 본다) → 이 등급의 하루 수에는 넣지 않는다
                        _p.Say($"  캤어요: {visit.Item} x{visit.Count} — 이 자리의 재료({name})와 이름이 달라서 이 등급의 수에는 안 넣어요");
                    }
                    break;
                case Visit.Unread:
                    // 닿기는 했는데 띠도 알림도 못 읽었다: 띠를 놓친 것으로 보고 캔 것으로 친다. 이어서 여러 번이면 한도 알림을 못 읽는 것일 수 있으니 그만한다
                    unread++;
                    left[spot.Kind]--;
                    missed[spot.Kind] = 0;
                    blind[spot.Kind] = blind.GetValueOrDefault(spot.Kind) + 1;
                    _p.Say($"  재료에 닿았는데 캔 것을 못 읽었어요{(visit.Why.Length > 0 ? $" ({visit.Why})" : "")} — 캔 것으로 치고 다음 자리로");
                    if (blind[spot.Kind] >= MaxUnread)
                    {
                        left[spot.Kind] = 0;
                        notes.Add($"{name}: 캔 것을 {MaxUnread}번 이어서 못 읽어서 그만했어요");
                        _p.Say($"  {MaxUnread}번 이어서 못 읽었어요 — 한도가 찼거나 글자를 못 읽는 것 같아서 이 등급은 그만해요");
                    }
                    break;
                case Visit.Empty:
                    empty++;
                    _p.Say($"  {(visit.Why.Length > 0 ? visit.Why : "재료가 안 보여요")} — 다음 자리로");
                    break;
                case Visit.Full:
                    left[spot.Kind] = 0;
                    notes.Add($"{name}: 못 캔다는 알림이 떠서 그만했어요 (하루 한도로 보여요)");
                    _p.Say($"  못 캔다는 알림이 떴어요 ({visit.Why}) — 하루 한도가 찬 것으로 보고 이 등급은 그만해요");
                    break;
                case Visit.NotGathered:
                    missed[spot.Kind] = missed.GetValueOrDefault(spot.Kind) + 1;
                    _p.Say($"  {visit.Why}");
                    if (missed[spot.Kind] >= 2)
                    {
                        left[spot.Kind] = 0;
                        notes.Add($"{name}: 두 번 이어서 못 캐서 그만했어요");
                        _p.Say("  두 번 이어서 못 캤어요 — 이 등급은 그만해요");
                    }
                    break;
                case Visit.Skipped:
                    if (++skippedInRow >= MaxSkipped) return End(GatherEnd.Lost, $"큰 지도에서 자리를 {MaxSkipped}번 이어서 못 맞춰서 멈춰요");
                    _p.Say($"  {visit.Why} — 다음 자리로");
                    break;
                case Visit.LookOnly:
                    return End(GatherEnd.LookOnly, visit.Why);
                case Visit.Stopped:
                    return End(GatherEnd.Stopped, "멈춰 달라는 요청이 와서 멈춰요");
                case Visit.NoShot:
                    if (_shotStopped) return End(GatherEnd.Stopped, "멈춰 달라는 요청이 와서 멈춰요");
                    return End(GatherEnd.NoShot, $"화면을 {MaxShotTries}번 이어서 못 찍어서 멈춰요 ({_shotProblem}) — " + (_shotOdd
                        ? $"{_emulator.Name} 화면 설정을 1600 x 900 · 240 dpi 로 맞춰 주세요"
                        : $"{Korean.Josa(_emulator.Name, "이", "가")} 켜져 있는지 봐 주세요"));
                default:
                    // 초대 띠를 기다리다 끝난 것은 그 까닭으로 적는다 (그 뒤의 「다른 화면」 은 띠가 떠 있어서 본 것이다)
                    if (_inviteEnd == GatherEnd.Stopped) return End(GatherEnd.Stopped, "멈춰 달라는 요청이 와서 멈춰요");
                    if (_inviteEnd == GatherEnd.Lost)
                        return End(GatherEnd.Lost, $"초대 창이 {InviteWaitMs / 1000}초 넘게 떠 있어서 멈춰요 — 받거나 거절한 뒤 다시 시작해 주세요 (그동안 아무것도 누르지 않았어요)");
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
        if (look.Kind != Screen.NoShot && _p.StopRequested()) return new(Visit.Stopped);      // 찍는 사이(다시 찍기 포함)에 멈춰 달라고 했으면 미니맵을 누르지 않는다
        bool opened = false;
        if (look.Kind == Screen.World)
        {
            for (int n = 0; n < MaxDoorTaps && look.Kind == Screen.World && !(n > 0 && _p.StopRequested()); n++)
            {
                if (n > 0) _p.Say("  큰 지도가 아직 안 열렸어요 — 미니맵을 다시 눌러요");
                if (!await TapAsync(Minimap.X, Minimap.Y, 24, "미니맵(큰 지도 열기)", ct)) return new(Visit.LookOnly, "보기만 하는 판이라 여기까지예요 (다음 = 미니맵을 눌러 큰 지도 열기)");
                look = await WaitAsync(Screen.Map, DoorWaitMs, ct);
                opened = true;
            }
            if (look.Kind != Screen.Map && _p.StopRequested()) return new(Visit.Stopped);
        }
        if (look.Kind == Screen.NoShot) return new(Visit.NoShot);
        if (look.Kind != Screen.Map)
            return new(Visit.Lost, !opened ? "월드 화면도 그 나라의 큰 지도도 아니라서 아무것도 안 누르고 멈춰요"
                : look.Kind == Screen.World ? $"미니맵을 {MaxDoorTaps}번 눌렀는데 큰 지도가 안 열려서 멈춰요"
                : "미니맵을 눌렀더니 이 나라의 큰 지도로 안 보이는 화면이 나와서 멈춰요 (다른 나라에 있거나 · 지도를 확대 · 축소해 뒀거나 · 다른 창이 뜬 것일 수 있어요)" + WhyNotMap(look));

        // 2) 흰 네모를 자리로.
        //    네모(141 × 250점)가 통째로 보이는 가운데 쪽에서만 누른다 — 가장자리에서 누르면 네모가 범례 · 화면 끝에 걸려 못 읽는다.
        //    자리가 가운데 쪽에 없으면 지도를 끌고, 더 안 끌리면(나라의 끝) 넓은 영역에서라도 눌러 본다.
        (double X, double Y)? center = null;
        int mapTaps = 0, stuck = 0;
        for (int tries = 0; tries < 30 && center is null; tries++)
        {
            if (_p.StopRequested()) return new(Visit.Stopped);
            var fix = look.Fix!;
            var at = fix.PixelOf(cellX, cellY);
            if (MapCentral(at.X, at.Y) || (stuck >= 2 && MapTappable(at.X, at.Y)))
            {
                if (mapTaps >= MaxMapTaps) break;
                // 차원문 표시 옆을 누르면 표시가 눌린다 (네모는 안 옮겨지고 다른 화면이 뜬다) → 표시에서 떨어진 가까운 칸을 누른다
                if (Aim(look.Frame!, fix, cellX, cellY) is not var (aim, offX, offY)) return new(Visit.Skipped, "자리가 큰 지도의 차원문 표시에 가려서 건너뛰어요");
                if (offX != 0 || offY != 0) _p.Say($"  차원문 표시를 피해 {Math.Abs(offX) + Math.Abs(offY)}칸 옆을 눌러요");
                at = aim;
                mapTaps++;
                var untapped = look.Frame!;
                if (!await TapAsync(at.X, at.Y, 3, $"지도의 {spot.Shown}", ct)) return new(Visit.LookOnly, $"보기만 하는 판이라 여기까지예요 (다음 = 큰 지도의 ({at.X}, {at.Y}) 를 눌러 네모 옮기기)");
                await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 700, 1000)), ct);
                look = await WaitAsync(Screen.Map, MapSettleMs, ct);
                if (look.Kind == Screen.NoShot) return new(Visit.NoShot);
                if (Stayed(untapped, look, fix, at))
                {
                    // 나라 끝이라 화면 대부분이 지도 밖이면, 옮겨진 네모가 몇 칸만 덮어도 지도를 다시 못 읽는다 — 지도는 그대로니 누르기 전에 읽은 자리로 이어 간다
                    _p.Say("  누른 뒤의 큰 지도를 다 못 읽었어요 — 지도는 그대로고 네모만 누른 자리로 옮겨져서, 누르기 전에 읽은 지도로 이어 가요");
                    look = look with { Kind = Screen.Map, Fix = fix };
                }
                if (look.Kind != Screen.Map) return new(Visit.Lost, "지도를 눌렀더니 다른 화면이 나와서 멈춰요" + WhyNotMap(look));
                if (BigMap.ViewBox(look.Frame!) is { } box && look.Fix!.GameAt(_p.Kingdom, (box.X0 + box.X1) / 2.0, (box.Y0 + box.Y1) / 2.0) is { } seen)
                {
                    var onScreen = new WorldView(seen.X, seen.Y).PixelOf(spot.X, spot.Y);
                    // 옆 칸을 눌렀으면 자리가 그만큼 가운데에서 벗어나 있다
                    if (Math.Abs(onScreen.X - WorldView.MidX) <= 150 + WorldView.Tile * Math.Abs(offX) && Math.Abs(onScreen.Y - WorldView.MidY) <= 220 + WorldView.Tile * Math.Abs(offY)) center = seen;
                }
            }
            else
            {
                if (stuck >= 2) break;      // 더 안 끌리는데 누를 수 있는 곳도 아니다
                // 자리가 화면 가운데로 오게 지도를 끈다 (한 번에 많아야 560 · 760점 — 손가락이 범례 · 확대 막대 · 아래 단추에 안 닿는 만큼).
                // 손을 떼도 지도가 더 미끄러지므로 (MapGlide) 그만큼 덜 끈다
                int dx = Math.Clamp((int)Math.Round((WorldView.MidX - at.X) / MapGlide), -560, 560), dy = Math.Clamp((int)Math.Round((WorldView.MidY - at.Y) / MapGlide), -760, 760);
                int x0 = WorldView.MidX - dx / 2, y0 = 820 - dy / 2;
                int ms = Human.ToInt(Human.Uniform(_p.Random, 600, 800));
                _p.Say($"  지도 끌기 ({x0},{y0} → {x0 + dx},{y0 + dy} · {ms}ms)");
                await _emulator.PressAsync(x0, y0, x0 + dx, y0 + dy, ms, ct);
                if (!_p.Press) return new(Visit.LookOnly, "보기만 하는 판이라 여기까지예요 (다음 = 자리가 보이게 큰 지도 끌기)");
                await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 1000, 1400)), ct);
                look = await WaitAsync(Screen.Map, MapSettleMs, ct);
                if (look.Kind == Screen.NoShot) return new(Visit.NoShot);
                if (look.Kind != Screen.Map) return new(Visit.Lost, "지도를 끌었더니 다른 화면이 나와서 멈춰요" + WhyNotMap(look));
                var after = look.Fix!.PixelOf(cellX, cellY);
                stuck = Math.Abs(after.X - at.X) + Math.Abs(after.Y - at.Y) < 20 ? stuck + 1 : 0;
            }
        }
        if (center is not { } middle)
        {
            // 지도는 연 채로 둔다 → 다음 자리는 여기서 이어 간다
            return new(Visit.Skipped, "흰 네모를 그 자리에 못 맞췄어요");
        }

        // 3) 지도 닫기 → 월드 화면이 그 자리를 비춘다
        for (int n = 0; n < MaxDoorTaps && look.Kind == Screen.Map && !(n > 0 && _p.StopRequested()); n++)
        {
            if (n > 0) _p.Say("  큰 지도가 아직 안 닫혔어요 — 「<」 를 다시 눌러요");
            await TapAsync(Back.X, Back.Y, 14, "「<」(지도 닫기)", ct);
            look = await WaitAsync(Screen.World, DoorWaitMs, ct);
        }
        if (look.Kind == Screen.NoShot) return new(Visit.NoShot);
        if (look.Kind != Screen.World && _p.StopRequested()) return new(Visit.Stopped);
        if (look.Kind != Screen.World)
            return new(Visit.Lost, look.Kind == Screen.Map ? $"「<」 를 {MaxDoorTaps}번 눌렀는데 큰 지도가 안 닫혀서 멈춰요" : "지도를 닫았더니 월드 화면이 아닌 화면이 나와서 멈춰요");
        var view = new WorldView(middle.X, middle.Y);

        if (_p.Tour)
        {
            // 둘러보기: 재료를 찾지도 누르지도 않고 이 자리의 화면만 세 장 남긴다 (빛이 도는 것이 보이게 사이를 둔다)
            var at = view.PixelOf(spot.X, spot.Y);
            _p.Say(FormattableString.Invariant($"  둘러보기 — 화면 가운데 ({middle.X:0.00}, {middle.Y:0.00}) · 자리의 화면 점 ({at.X}, {at.Y})"));
            string code = spot.Kind switch { GatherKind.Rare => "r", GatherKind.Epic => "e", GatherKind.Legendary => "l", GatherKind.Refined => "o", _ => "g" };
            for (int n = 0; n < 3; n++)
            {
                if (n > 0)
                {
                    await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 300, 500)), ct);
                    look = await LookAsync(ct);
                    if (look.Kind == Screen.NoShot) return new(Visit.NoShot);
                    if (look.Kind != Screen.World) return new(Visit.Lost, "둘러보는 중에 다른 화면이 나와서 멈춰요");
                }
                _p.Keep?.Invoke($"t{code}-{spot.X}-{spot.Y}-{n}", look.Frame!);
            }
            return new(Visit.Empty, "둘러봤어요");
        }

        // 4) 재료 찾기: 두 번 넘게 보인 칸 (가까운 칸부터).
        //    그림이 있는 재료(감자)는 그 그림으로 · 그림이 없으면 믿을 수 있는 빛(파랑 = 두두베리 · 보라 = 가장 귀한 등급)으로.
        //    그림도 있고 믿을 수 있는 빛도 도는 재료(문어 · 새알 · 오아시스 별)는 그림이 안 맞으면 빛으로도 본다 — 놓치면 큰일인 재료다.
        //    흰 빛만으로는 누르지 않는다 (벼 · 석상 · 캐릭터에도 걸린다 — 12-19 실제 게임에서 벼를 캤다).
        //    두 번 보면 정해진다 — 두 번 다 보였거나, 두 번 다 아무 데도 안 보였으면 셋째는 안 본다.
        var sprite = NodeSprite.Of(_p.Sprites, spot.Item);
        if (sprite is null && !NodeFinder.Trusted(spot.Kind)) return new(Visit.Empty, "이 재료는 알아보는 그림이 아직 없어서 누르지 않아요");
        var seenAt = new Dictionary<(int X, int Y), (int Times, Seen Best)>();
        // 한 번이라도 「공허의 틈」 에 걸린 빛으로 읽힌 칸 — 틈의 번개는 움직여서, 다음에 찍으면 재료처럼 읽힐 수 있다 → 이 자리에서는 그 칸을 뺀다
        var rifts = new HashSet<(int X, int Y)>();
        // 그림으로 찾는 재료를 못 찾았을 때 「없었다」 와 「있는데 못 알아봤다」 를 가를 실마리 — 가장 비슷했던 곳의 몫을 기록에 적는다
        double closest = 0;
        // 빛은 보였는데 이 재료 그림이 아니었던 곳 중 가장 비슷했던 몫 (없으면 -1)
        double otherAt = -1;
        for (int n = 0; n < 3; n++)
        {
            if (n == 2 && (seenAt.Count == 0 || seenAt.Values.Any(s => s.Times >= 2))) break;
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
                if ((sprite is null || sprite.ChecksLight) && OreCell(spot, gx, gy)) continue;
                var sight = See(sprite, spot.Kind, look.Frame!, at.X, at.Y, again: false, out double share, out bool other);
                closest = Math.Max(closest, share);
                if (other) otherAt = Math.Max(otherAt, share);
                if (sight is not { } seen) continue;
                if (seen.Rift)
                {
                    rifts.Add((gx, gy));
                    continue;
                }
                var old = seenAt.GetValueOrDefault((gx, gy));
                seenAt[(gx, gy)] = (old.Times + 1, old.Times == 0 || seen.Rank > old.Best.Rank ? seen : old.Best);
            }
        }
        // 누를 점(재료의 가운데 ± 손떨림)이 눌러도 되는 곳 안에 다 들어오는 것만 — 칸 가운데는 안쪽이어도 재료는 조금 벗어난다
        var found = seenAt.Where(s => s.Value.Times >= 2 && !rifts.Contains(s.Key) && NodeTappable(s.Value.Best.X, s.Value.Best.Y))
            .OrderBy(s => Math.Max(Math.Abs(s.Key.X - spot.X), Math.Abs(s.Key.Y - spot.Y))).ThenByDescending(s => s.Value.Best.Rank).ToList();
        if (found.Count == 0)
            return new(Visit.Empty, rifts.Count > 0 ? "보인 것은 「공허의 틈」 에 걸린 빛이라 누르지 않았어요"
                : sprite is null ? ""
                : sprite.ChecksLight ? (closest >= NodeSprite.CheckShare ? "재료가 한 번만 보였거나 누를 수 없는 곳에 있어서 지나가요"
                    : otherAt >= 0 ? FormattableString.Invariant($"빛은 보였는데 {GatherNames.Item(spot.Item)} 그림과 {otherAt * 100:0}% 라 다른 것으로 보고 지나가요") : "")
                : closest >= sprite.Need ? FormattableString.Invariant($"재료가 한 번만 보였거나 누를 수 없는 곳에 있어서 지나가요 (그림 {closest * 100:0}%)")
                : FormattableString.Invariant($"재료가 안 보여요 (그림과 가장 비슷한 곳 {closest * 100:0}% · 기준 {sprite.Need * 100:0}%)"));
        var node = found[0];
        _p.Say($"  재료가 ({node.Key.X}, {node.Key.Y}) 칸에 보여요 (화면 {node.Value.Best.X},{node.Value.Best.Y} · {node.Value.Best.How})");
        _p.Keep?.Invoke("node", look.Frame!);

        // 5) 재료 누르고 띠 기다리기.
        //    다시 누르는 것은 캐릭터가 서 있을 때만 (걷는 중에 누르면 거절 알림만 다시 뜬다):
        //    거절 알림(「현재 상태에서 할 수 없어요.」)을 봤고 서 있다 · 그냥 서 있다 (좌표 글이 그대로) · 좌표 글을 한 번도 못 읽었는데 9초가 지났다.
        //    다시 누르기 전에는 그 자리에 재료가 아직 있는지 본다 (다른 사람이 캐 갔거나 다른 창에 가려졌으면 누르지 않는다).
        //    닿았다 = 좌표가 재료 칸(한 칸 어긋남까지 — 누르기 전부터 그 옆에 서 있었으면 움직인 뒤에만) · 좌표를 숫자로 못 읽을 때는 「움직였다가 섰다」.
        //    닿으면 캐릭터가 재료를 가려서 빛으로는 캤는지 못 본다 → 띠(캔 것) · 알림(못 캔다는 문장)을 7초 기다린다. 거절 알림이 뜨면 닿은 것이 아니다.
        var start = _p.Clock.Now;
        var lastTap = DateTime.MinValue;
        DateTime? arrivedAt = null;
        string lastLabel = "", lastNotice = "";
        int taps = 0, still = 0, gone = 0;
        bool moved = false, refused = false;
        // 띠를 놓쳤을 때 까닭을 가를 실마리: 누른 뒤 몇 번 살폈나 · 살핀 사이가 가장 길 때 · 닿기 전의 마지막 장면들
        // (띠는 2초쯤만 뜬다 — 12-21 실제 게임에서 닿았다고 본 장면에 이미 캔 뒤의 숫자가 떠 있었는데 그 앞의 장면이 없어 까닭을 못 갈랐다)
        int looks = 0;
        double longestGap = 0;
        var lastLook = _p.Clock.Now;
        var before = new Queue<Picture>();
        while (true)
        {
            if (_p.StopRequested()) return new(Visit.Stopped);
            double since = (_p.Clock.Now - lastTap).TotalMilliseconds;
            bool due = taps == 0 || (arrivedAt is null && ((refused && still >= 1 && since >= 1400) || (still >= 2 && since >= 2500) || (lastLabel.Length == 0 && since >= 9000)));
            // 초대 띠가 떠 있는 동안에는 다시 누르지 않는다 (캔 것 · 알림은 계속 읽는다 — 띠는 2초쯤만 떠서, 여기서 초대 띠가 사라지기를 기다리면 놓친다)
            if (look.Invite) due = false;
            if (due && taps > 0 && See(sprite, spot.Kind, look.Frame!, node.Value.Best.X, node.Value.Best.Y, again: true) is not { Rift: false })
            {
                if (++gone >= MaxGone) return new(Visit.Empty, sprite is null || sprite.ChecksLight ? "누르려던 재료의 빛이 사라졌어요 (다른 사람이 캤거나 다른 창에 가려진 것 같아요)" : "누르려던 재료가 사라졌어요 (다른 사람이 캤거나 다른 창에 가려진 것 같아요)");
                due = false;
            }
            if (due)
            {
                if (taps >= MaxNodeTaps) return new(Visit.NotGathered, moved ? "움직이기는 했는데 재료를 못 캤어요" : "재료를 눌러도 움직이지 않아요");
                if (!await TapAsync(node.Value.Best.X, node.Value.Best.Y, 10, "재료", ct)) return new(Visit.LookOnly, $"보기만 하는 판이라 여기까지예요 (다음 = 재료 ({node.Value.Best.X}, {node.Value.Best.Y}) 누르기)");
                taps++;
                lastTap = _p.Clock.Now;
                still = gone = 0;
                refused = false;
            }
            await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 120, 250)), ct);
            look = await LookAsync(ct, hold: false);
            if (look.Kind == Screen.NoShot) return new(Visit.NoShot);
            if (look.Kind != Screen.World) return new(Visit.Lost, "캐는 중에 다른 화면이 나와서 멈춰요");
            looks++;
            longestGap = Math.Max(longestGap, (_p.Clock.Now - lastLook).TotalMilliseconds);
            lastLook = _p.Clock.Now;
            if (arrivedAt is null)
            {
                before.Enqueue(look.Frame!);
                if (before.Count > BeforeShots) before.Dequeue();
            }
            var sight = WorldReader.Read(look.Frame!, _p.Reader);
            if (sight.Loot is { } loot) return new(Visit.Got, "", loot.Item, loot.Count);
            if (sight.Full) return new(Visit.Full, sight.Notice);
            if (sight.Label.Length > 0)
            {
                if (sight.Label == lastLabel) still++;
                else
                {
                    if (lastLabel.Length > 0) moved = true;
                    still = 0;
                }
                lastLabel = sight.Label;
            }
            bool onNode = sight.Position is { } at
                ? Math.Max(Math.Abs(at.X - node.Key.X), Math.Abs(at.Y - node.Key.Y)) <= 1 && (moved || (at.X == node.Key.X && at.Y == node.Key.Y))
                : moved && still >= 2;
            if (sight.Refused)
            {
                // 거절당했다 = 캐러 간 것이 아니다 (재료 옆에 서 있어도) → 다시 누른다
                refused = true;
                arrivedAt = null;
            }
            else
            {
                if (onNode && arrivedAt is null)
                {
                    arrivedAt = _p.Clock.Now;
                    _p.Say("  재료에 닿았어요 — 캐지기를 기다려요");
                    _p.Keep?.Invoke("arrived", look.Frame!);
                }
                if (sight.Notice.Length > 0)
                {
                    // 닿은 뒤에 뜬 문장 = 못 캔다는 말 (닿는 순간과 같은 장면에 떠도 놓치지 않게, 닿았는지를 먼저 본다)
                    if (arrivedAt is not null && sight.Sentence) return new(Visit.Full, sight.Notice);
                    if (sight.Notice != lastNotice) _p.Say($"  (알림: {sight.Notice})");
                }
            }
            lastNotice = sight.Notice;
            if (arrivedAt is { } arrived && (_p.Clock.Now - arrived).TotalMilliseconds >= ArrivedWaitMs)
            {
                foreach (var shot in before) _p.Keep?.Invoke("before", shot);
                return new(Visit.Unread, FormattableString.Invariant($"누른 뒤 {looks}번 살폈고 살핀 사이는 길 때 {longestGap / 1000:0.0}초"));
            }
            if ((_p.Clock.Now - start).TotalMilliseconds >= GatherWaitMs)
                return new(Visit.NotGathered, moved ? "시간 안에 재료를 못 캤어요" : "시간 안에 움직이지 않았어요");
        }
    }

    /// <summary>재료를 본 것: 누를 점 · 여럿일 때 고르는 값(클수록 뚜렷하다) · 기록에 적을 말 · 그 빛이 「공허의 틈」 에 걸린 것인가 (그러면 재료로 안 친다).</summary>
    private readonly record struct Seen(int X, int Y, double Rank, string How, bool Rift = false);

    /// <summary>
    /// (x, y) 둘레에 그 재료가 보이나. 그림이 있으면 그림으로 (again = 이미 찾은 것을 다시 볼 때: 제자리 둘레만 · 덮개 · 캐릭터에 가려도 되게 낮은 기준),
    /// 없으면 그 등급의 빛으로. 그림이 안 맞아도 믿을 수 있는 빛(파랑 · 보라)이 도는 등급이면 빛으로 한 번 더 본다.
    /// 12-22 실제 게임: 새알 · 오아시스 별 · 문어를 「재료가 안 보여요」 로 지나쳤다 — 빛 하나 · 그림 하나로만 보면 한쪽이 흔들릴 때 놓친다.
    /// </summary>
    private static Seen? See(NodeSprite? sprite, GatherKind kind, Picture frame, int x, int y, bool again = false) => See(sprite, kind, frame, x, y, again, out _, out _);

    /// <summary>share = 그림으로 볼 때 그 둘레에서 그림이 가장 잘 맞은 몫 (기준에 못 미쳐도 · 빛으로만 볼 때는 0).</summary>
    /// <paramref name="otherLight"/> = 빛은 보였는데 그 아래가 이 재료 그림이 아니었다 (빛만 맞춰 보는 재료 · <see cref="NodeSprite.LightCheck"/>).
    private static Seen? See(NodeSprite? sprite, GatherKind kind, Picture frame, int x, int y, bool again, out double share, out bool otherLight)
    {
        share = 0;
        otherLight = false;
        if (sprite is { ChecksLight: false })
        {
            var hit = sprite.Probe(frame, x, y, again ? 6 : NodeSprite.Reach);
            share = hit.Share;
            if (hit.Share >= (again ? NodeSprite.StillShare : sprite.Need))
                return new Seen(hit.X, hit.Y, 1 + hit.Share, FormattableString.Invariant($"그림이 {hit.Share * 100:0}% 맞아요"));
            if (!NodeFinder.Trusted(kind)) return null;
        }
        var ring = NodeFinder.Probe(frame, x, y);
        if (!NodeFinder.Sees(kind, ring)) return null;
        // 「공허의 틈」 의 가장자리도 보랏빛 고리로 읽힌다 (12-21 실제 게임에서 틈을 눌러 창이 떴다) → 틈에 걸린 빛은 재료가 아니다
        if (NodeFinder.NearRift(frame, ring.X, ring.Y)) return new Seen(ring.X, ring.Y, 0, "공허의 틈", Rift: true);
        // 빛만 맞춰 보는 재료(갑각밤): 그 빛 아래가 이 재료 그림이어야 한다 — 같은 빛이 도는 다른 재료(사막 장미)는 누르지 않는다.
        // 다시 볼 때(누른 뒤)는 덮개 · 캐릭터에 가려서 그림이 안 맞을 수 있다 → 빛만 본다 (누르기 전에 이미 맞춰 봤다)
        if (sprite is { ChecksLight: true } && !again)
        {
            share = sprite.Confirm(frame, ring.X, ring.Y).Share;
            otherLight = share < NodeSprite.CheckShare;
            if (otherLight) return null;
            return new Seen(ring.X, ring.Y, ring.Longest / 100.0, FormattableString.Invariant($"{LightName(ring.Light)} {ring.Hits}칸 · 이어진 {ring.Longest}칸 · 그림 {share * 100:0}%"));
        }
        // 순위는 그림으로 본 것(1 + 몫)이 늘 빛으로만 본 것(이어진 칸 / 100 · 많아야 0.72)보다 앞서게
        return new Seen(ring.X, ring.Y, ring.Longest / 100.0, $"{LightName(ring.Light)} {ring.Hits}칸 · 이어진 {ring.Longest}칸");
    }

    private static string LightName(NodeLight light) => light switch { NodeLight.Purple => "보랏빛", NodeLight.Blue => "파란 빛", _ => "흰 빛" };

    /// <summary>캔 것의 이름이 그 자리의 재료인가 (빈칸은 빼고 · 한쪽이 다른 쪽을 담으면 같은 것으로 본다).</summary>
    public static bool SameItem(string loot, string name) => Contains(loot, name) || Misread(loot, name);

    private static string Flat(string text) => new([.. text.Where(c => !char.IsWhiteSpace(c))]);

    private static bool Contains(string loot, string name)
    {
        string a = Flat(loot), b = Flat(name);
        return a.Length > 0 && b.Length > 0 && (a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal));
    }

    /// <summary>
    /// 띠의 이름을 받침만 잘못 읽었나: 글자 수가 같고, 한글은 글자마다 첫소리 · 가운뎃소리가 같다 (받침만 다르거나 빠짐) · 그 밖의 글자는 똑같다.
    /// 12-22 바위의 나라: 「갑각밤」 띠를 「가가밤」 으로 읽어서 다른 재료를 캔 것으로 치고 그 등급의 수에 안 넣었다.
    /// </summary>
    public static bool Misread(string loot, string name)
    {
        string a = Flat(loot), b = Flat(name);
        if (a.Length < 2 || a.Length != b.Length || a == b) return false;
        bool hangul = false;
        for (int i = 0; i < a.Length; i++)
        {
            bool ha = a[i] is >= '가' and <= '힣', hb = b[i] is >= '가' and <= '힣';
            if (ha && hb)
            {
                hangul = true;
                if ((a[i] - '가') / 28 != (b[i] - '가') / 28) return false;
            }
            else if (a[i] != b[i]) return false;
        }
        return hangul;
    }

    private IReadOnlyList<GatherTarget>? _ore;

    /// <summary>
    /// 그 칸이 이 자리보다 정제 광석 자리에 더 가까운가. 정제 광석(붉은 수정) 둘레에도 파란 빛이 돈다 (12-20 바위의 나라 (148, 104) 에서 봄) —
    /// 빛으로 찾는 재료(영웅 등급)의 자리 바로 옆에 광석 자리가 있으면 그 빛을 재료로 보고 광석을 캘 수 있어서, 그런 칸은 보지 않는다.
    /// 지도 자료로는 나라마다 영웅 재료 자리 한두 곳이 광석 자리에서 두 칸 안에 있다. 같은 거리면 재료 쪽으로 친다.
    /// </summary>
    private bool OreCell(GatherTarget spot, int gx, int gy)
    {
        if (spot.Kind == GatherKind.Refined) return false;
        _ore ??= Targets(_p.Kingdom, kind => kind == GatherKind.Refined, -1);
        int mine = Math.Max(Math.Abs(gx - spot.X), Math.Abs(gy - spot.Y));
        foreach (var ore in _ore)
            if (Math.Max(Math.Abs(gx - ore.X), Math.Abs(gy - ore.Y)) < mine) return true;
        return false;
    }

    /// <summary>
    /// 자리 둘레의 재료가 놓일 수 있는 칸 (풀밭 · 얕은 물) — 가까운 것부터.
    /// 12-21 까지는 풀밭만 봤다: 그날 실제 게임에서 문어가 자리 옆 얕은 물에 떠 있는데도 「재료가 안 보여요」 로 지나쳤다 (지도 자료: 문어 자리 19곳 중 9곳 · 꽃잎어 자리 28곳 중 21곳은 둘레 세 칸에 풀밭이 한 칸도 없다).
    /// </summary>
    private IEnumerable<(int X, int Y)> Near(GatherTarget spot)
    {
        var all = new List<(int X, int Y)>();
        for (int dy = -Around; dy <= Around; dy++)
            for (int dx = -Around; dx <= Around; dx++)
            {
                int gx = spot.X + dx, gy = spot.Y + dy;
                if (_p.Kingdom.Cell((gx, gy)) is not var (cx, cy) || cx < 0 || cy < 0 || cx >= _p.Kingdom.Width || cy >= _p.Kingdom.Height) continue;
                // 풀밭과 얕은 물 — 안개의 나라의 문어 · 꽃잎어는 자리가 전부 얕은 물이다 (지도 자료: 문어 19곳 · 꽃잎어 28곳)
                if (_p.Kingdom.Ground[cy * _p.Kingdom.Width + cx] is '.' or 's') all.Add((gx, gy));
            }
        return all.OrderBy(c => Math.Max(Math.Abs(c.X - spot.X), Math.Abs(c.Y - spot.Y)));
    }

    /// <summary>
    /// 지도를 누른 뒤 지도가 그대로고 흰 네모만 누른 자리로 옮겨졌나 (<see cref="BigMap.Unmoved"/> · 네모의 가운데가 누른 점에서 반 칸 안).
    /// 큰 지도 읽기만 못 한 장면이어야 한다 — 초대 띠를 기다리다 그만둔 장면 · 띠가 떠 있는 장면 · 지도 위에 창이 떠서 밝던 칸이 가려진 장면은 그대로 멈춘다.
    /// </summary>
    private bool Stayed(Picture before, Look look, BigMapFix fix, (int X, int Y) tapped) =>
        look is { Kind: Screen.Other, Unlocated: true, Frame: { } after } && _inviteEnd is null && !_inviteOpen
        && !InviteBanner.Shown(after, _p.InviteMark)
        && BigMap.Unmoved(before, after, fix)
        // 네모의 가운데가 누른 점에서 반 칸 안 (12-22 실제 화면에서 1점 차이) — 지도가 한 칸 밀렸으면 네모도 한 칸 어긋난다
        && BigMap.ViewBox(after) is { } box
        && Math.Abs((box.X0 + box.X1) / 2.0 - tapped.X) <= fix.Tile / 2.0 && Math.Abs((box.Y0 + box.Y1) / 2.0 - tapped.Y) <= fix.Tile / 2.0
        // 마지막으로 지도 위의 창: 누르기 전에 읽은 자리로 밝던 칸이 서른 칸 넘게 어두워졌나 (LookAsync 와 같은 문턱).
        // 맨 끝에 두는 까닭 — 창이 아니면 지금 밝은 칸을 기억에 더하는데, 그것은 지도가 그대로일 때만 맞다
        && _lit is { } lit && lit.Covered(BigMap.Shade(after, fix), MaxCovered) < MaxCovered;

    /// <summary>
    /// 큰 지도를 끌고 손을 떼면 지도가 끈 거리의 이만큼을 간다 (손을 뗄 때의 빠르기로 더 미끄러진다).
    /// 12-19 ~ 12-22 실제 게임의 기록에서 끌기 바로 뒤에 지도를 누른 760번(가로 399 · 세로 363)을 재면 가운데 값 1.56 · 대부분 1.4 ~ 1.75.
    /// 12-22 에는 끈 만큼만 간다고 보고 끌어서 자리가 화면 왼쪽 아래 귀퉁이까지 밀려 갔고, 나라 끝이라 화면 대부분이 지도 밖이 되어 누른 뒤 지도를 못 읽고 멈췄다.
    /// </summary>
    public const double MapGlide = 1.56;

    /// <summary>큰 지도에서 눌러도 되는 곳 (범례 · 확대 막대 · 아래 단추 · 제목을 피한다).</summary>
    public static bool MapTappable(int x, int y) => x >= 60 && x <= 630 && y >= 380 && y <= 1260;

    /// <summary>재료의 빛 가운데가 여기일 때 눌러도 되나 (누르는 점은 가운데에서 열 점쯤 흔들린다 → 네 귀퉁이가 다 안쪽이어야 한다).</summary>
    public static bool NodeTappable(int x, int y) => WorldTappable(x - 12, y - 12) && WorldTappable(x + 12, y - 12) && WorldTappable(x - 12, y + 12) && WorldTappable(x + 12, y + 12);

    /// <summary>차원문 표시를 피해 대신 누를 칸: 가까운 것부터 (가로 두 칸 · 세로 세 칸까지 — 화면이 세로로 길어서 세로로 벗어나는 쪽이 낫다).</summary>
    private static readonly (int X, int Y)[] AimOffsets =
        [.. from dy in Enumerable.Range(-3, 7) from dx in Enumerable.Range(-2, 5) orderby dx * dx * 2 + dy * dy, Math.Abs(dx), dy, dx select (dx, dy)];

    /// <summary>
    /// 큰 지도에서 그 칸을 보려고 누를 점. 칸이 차원문 표시 옆이면 표시에서 떨어진 가까운 칸 (얼마나 옮겼는지와 함께) · 그런 칸이 없으면 null.
    /// </summary>
    public static ((int X, int Y) At, int OffX, int OffY)? Aim(Picture frame, BigMapFix fix, int cellX, int cellY)
    {
        foreach (var (dx, dy) in AimOffsets)
        {
            var at = fix.PixelOf(cellX + dx, cellY + dy);
            if ((dx != 0 || dy != 0) && !MapTappable(at.X, at.Y)) continue;
            if (!BigMap.NearPortal(frame, at.X, at.Y)) return (at, dx, dy);
        }
        return null;
    }

    /// <summary>큰 지도에서 눌렀을 때 흰 네모(141 × 250점)가 범례 · 화면 끝에 안 걸리고 통째로 보이는 곳.</summary>
    public static bool MapCentral(int x, int y) => x >= 135 && x <= 560 && y >= 480 && y <= 1140;

    /// <summary>월드 화면에서 눌러도 되는 곳 (위의 정보 · 미니맵 · 오른쪽 배너 · 아래 채팅과 단추를 피한다).</summary>
    public static bool WorldTappable(int x, int y) => x >= NodeFinder.Margin && x <= 900 - NodeFinder.Margin && y >= 390 && y <= 1205 && !(x >= 740 && y <= 570);

    private BigMapFix? _lastFix;
    private Picture? _lastFrame;

    /// <summary>
    /// 큰 지도에서 밝던 칸이 이만큼 넘게 어두워져 있으면 지도 위에 다른 창이 뜬 것으로 본다 (서른 칸 = 110 × 110점쯤 — 게임의 창은 그보다 훨씬 크다).
    /// 지도 점수는 어두운 칸을 안 본다 (안 가 본 구역이 어둡게 덮여서 — 12-21). 그래서 어두운 창이 지도를 덮어도 점수로는 지도다: 그대로 두면 창 위를 지도인 줄 알고 누른다.
    /// 지도 밖 · 안 가 본 구역은 자료의 같은 칸에서 늘 어둡고(가 보면 밝아질 뿐), 창은 밝던 칸을 덮는다 → 이번 판에 밝게 본 칸을 기억해 두고 견준다.
    /// 손으로 캔 3분의 실제 큰 지도 63장을 차례로 대 보면 그런 칸이 한 번도 안 나온다.
    /// </summary>
    public const int MaxCovered = 30;

    private LitCells? _lit;
    private bool _emoteKept, _inviteKept, _inviteOutKept, _inviteOpen, _inviteWaited;
    /// <summary>초대 띠가 안 보인 장면이 이어진 수 (띠를 본 적이 없으면 처음부터 <see cref="InviteClearShots"/>).</summary>
    private int _inviteClear = InviteClearShots;
    /// <summary>초대 띠를 기다리다 끝났으면 그 끝 (Lost = 끝까지 안 사라짐 · Stopped = 기다리는 중에 멈춰 달라고 함).</summary>
    private GatherEnd? _inviteEnd;
    private int _covered;
    /// <summary>마지막으로 못 찍은 까닭 (멈출 때 적는다) · 그것이 크기가 다른 그림이었나.</summary>
    private string _shotProblem = "";
    private bool _shotOdd;
    /// <summary>다시 찍는 사이에 멈춰 달라고 해서 그만 찍었다 (못 찍은 것이 아니라 멈춘 것으로 끝낸다).</summary>
    private bool _shotStopped;
    /// <summary>방금 본 화면을 다시 찍어서 얻었다 (기다림의 기한을 그만큼 늦춘다 — <see cref="WaitAsync"/>).</summary>
    private bool _shotRetried;

    /// <summary>큰 지도로 못 읽은 화면이 어디서 걸렸는지 (기록에 남기는 꼬리말 — 다음에 고칠 때 본다).</summary>
    private string WhyNotMap(Look look) => look.Frame is not { } frame || look.Kind != Screen.Other ? ""
        : _covered >= MaxCovered ? $" (큰 지도 위에 다른 창이 뜬 것 같아요 — 밝던 칸 {_covered}개가 어둡게 가려졌어요)"
        : $" (지도 읽기: {BigMap.Explain(frame, _p.Kingdom)})";

    /// <summary>
    /// 화면 한 장. 못 찍으면(에뮬레이터가 아무것도 안 줌 · 그림이 아님 · 크기가 다름) 조금 쉬고 다시 찍는다 — <see cref="MaxShotTries"/> 번 이어서 못 찍으면 null.
    /// </summary>
    private async Task<Picture?> ShootAsync(CancellationToken ct)
    {
        for (int tries = 1; ; tries++)
        {
            var shot = await _emulator.CaptureAsync(ct);
            if (shot.Picture is { Width: EmulatorProbe.ExpectedWidth, Height: EmulatorProbe.ExpectedHeight } frame)
            {
                if (tries > 1)
                {
                    _shotRetried = true;
                    _p.Say("  다시 찍었어요 — 이어서 해요");
                }
                return frame;
            }
            _shotOdd = shot.Picture is not null;
            _shotProblem = shot.Picture is { } odd ? $"화면 크기가 {odd.Width}x{odd.Height} 이에요"
                : shot.Problem.Length > 0 ? shot.Problem : "까닭을 몰라요";
            if (tries >= MaxShotTries) return null;
            if (_p.StopRequested())
            {
                _shotStopped = true;
                return null;
            }
            _p.Say($"  화면을 못 찍었어요 ({_shotProblem}) — 잠깐 뒤 다시 찍어요");
            await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 1000, 1500)), ct);
        }
    }

    /// <param name="hold">
    /// 초대 띠가 떠 있으면 사라질 때까지 여기서 기다린다 (누르기 앞의 살핌은 다 이렇게).
    /// false = 기다리지 않고 그 화면을 그대로 돌려준다 (<see cref="Look.Invite"/> 가 켜진다) — 캔 것을 읽는 고리처럼 기다리면 놓치는 곳에서.
    /// </param>
    private async Task<Look> LookAsync(CancellationToken ct, bool hold = true)
    {
        if (await ShootAsync(ct) is not { } frame) return new Look(Screen.NoShot, null, null);
        _lastFrame = frame;
        // 초대 띠(「파티 초대 … [X] / [✓]」)가 떠 있으면 아무것도 누르지 않고 사라지기를 기다린다 — 띠의 단추가 지도 · 재료를 누르는 곳 안에 있다.
        // 12-21 실제 게임: 미니맵을 누른 순간 큰 지도 위에 떴고, 어두운 머리띠 덕에 「밝던 칸 31개가 가려짐」 (문턱 30) 으로 겨우 알아채 멈췄다.
        // 「사라졌다」 는 띠가 안 보이는 장면이 **두 장 이어질 때**다 (Banner) — 띠가 미끄러지거나 흐려지며 나가는 중의 한 장을 「없다」 로 보고 바로 누르지 않게.
        bool invite = Banner(frame);
        if (invite && !hold)
        {
            if (!_inviteOpen) _p.Say("  초대 창이 떠 있어요 — 떠 있는 동안에는 누르지 않아요");
            _inviteOpen = true;
        }
        else if (invite)
        {
            _p.Say($"  초대 창이 떠 있어요 — 아무것도 누르지 않고 사라지기를 기다려요 (길어도 {InviteWaitMs / 1000}초)");
            _inviteOpen = true;
            var since = _p.Clock.Now;
            while (invite)
            {
                if (_p.StopRequested() || (_p.Clock.Now - since).TotalMilliseconds >= InviteWaitMs)
                {
                    _inviteEnd = _p.StopRequested() ? GatherEnd.Stopped : GatherEnd.Lost;
                    return new Look(Screen.Other, frame, null);
                }
                // 띠가 보이는 동안은 1초쯤마다, 안 보이기 시작하면 반 초 뒤에 한 번 더 본다
                await _p.Clock.Delay(_inviteClear == 0 ? Human.ToInt(Human.Uniform(_p.Random, 800, 1200)) : Human.ToInt(Human.Uniform(_p.Random, 400, 600)), ct);
                if (await ShootAsync(ct) is not { } next) return new Look(Screen.NoShot, null, null);
                _lastFrame = frame = next;
                invite = Banner(frame);
            }
            _inviteWaited = true;
        }
        if (!invite && _inviteOpen)
        {
            _inviteOpen = false;
            _p.Say("  초대 창이 사라졌어요 — 이어서 해요");
        }
        if (WorldReader.IsWorld(frame, _p.WorldMark, _p.WorldMark2, _p.WorldMark3))
        {
            // 탐색 단추는 안 보이고 얼굴 단추로만 알아본 첫 장면은 남긴다 — 실제 게임에서 그런 화면이 정말 맵 탐색 화면이었는지 나중에 본다
            if (!_emoteKept && WorldReader.WorldBy(frame, _p.WorldMark, _p.WorldMark2, _p.WorldMark3) == WorldReader.EmoteOnly)
            {
                _emoteKept = true;
                _p.Say("  탐색 단추가 가려져서 얼굴 단추로 맵 탐색 화면을 알아봤어요");
                _p.Keep?.Invoke("emote", frame);
            }
            return new Look(Screen.World, frame, null, invite);
        }
        _covered = 0;
        if (_p.Locate(frame, _p.Kingdom, _lastFix) is not { } fix) return new Look(Screen.Other, frame, null, Unlocated: true);
        _lit ??= new LitCells(_p.Kingdom.Width, _p.Kingdom.Height);
        if ((_covered = _lit.Covered(BigMap.Shade(frame, fix), MaxCovered)) >= MaxCovered) return new Look(Screen.Other, frame, null);
        _lastFix = fix;
        return new Look(Screen.Map, frame, fix);
    }

    /// <summary>
    /// 이 장면에 초대 띠가 걸려 있는가 — 띠가 보이거나, 보이다가 안 보인 지 아직 한 장뿐이다 (<see cref="InviteClearShots"/>).
    /// 띠를 처음 본 장면과, 보이다가 처음 안 보인 장면(나가는 중일 수 있는 장면)을 한 장씩 남긴다 — 띠가 어떻게 나가는지 나중에 본다.
    /// </summary>
    private bool Banner(Picture frame)
    {
        if (InviteBanner.Shown(frame, _p.InviteMark))
        {
            _inviteClear = 0;
            if (!_inviteKept)
            {
                _inviteKept = true;
                _p.Keep?.Invoke("invite", frame);
            }
        }
        else if (_inviteClear < InviteClearShots)
        {
            if (_inviteClear++ == 0 && !_inviteOutKept)
            {
                _inviteOutKept = true;
                _p.Keep?.Invoke("inviteout", frame);
            }
        }
        return _inviteClear < InviteClearShots;
    }

    private async Task<Look> WaitAsync(Screen want, int waitMs, CancellationToken ct)
    {
        var start = _p.Clock.Now;
        while (true)
        {
            _inviteWaited = _shotRetried = false;
            var look = await LookAsync(ct);
            // 초대 띠를 기다린 시간은 이 기다림에서 뺀다 (띠가 걷힌 직후의 한 장만 보고 「다른 화면」 이라 하지 않게). 띠가 끝까지 안 사라졌으면 바로 돌아간다
            if (_inviteEnd is not null) return look;
            // 다시 찍느라 쓴 시간도 뺀다 (못 찍은 사이에 기한이 다 가서 한 장만 보고 정하지 않게)
            if (_inviteWaited || _shotRetried) start = _p.Clock.Now;
            if (look.Kind == want || (_p.Clock.Now - start).TotalMilliseconds >= waitMs || _p.StopRequested()) return look;
            await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 400, 800)), ct);
        }
    }

    /// <summary>누른다. 보기만 하는 판이면 (에뮬레이터가 기록만 남기고) false.</summary>
    private async Task<bool> TapAsync(int x, int y, int half, string what, CancellationToken ct)
    {
        var tap = Human.PickTap(_p.Random, new Box(x - half, y - half, x + half, y + half));
        _p.Say($"  {what} 누르기 ({tap.Shown})");
        await _emulator.PressAsync(tap.X, tap.Y, tap.X2, tap.Y2, tap.DurationMs, ct);
        return _p.Press;
    }

    /// <summary>나라의 표시된 자리를 가까운 것끼리 이어 돌 차례로 (start 에서 가장 가까운 자리부터).</summary>
    public static IReadOnlyList<GatherTarget> Plan(GatherKingdom kingdom, IReadOnlySet<GatherKind> kinds, (int X, int Y)? start = null) =>
        Order(Targets(kingdom, kinds.Contains, -1), start);

    /// <summary>나라의 표시된 자리 중 그 등급 · 그 구역(-1 = 전체)의 것 (좌표 기준이 없는 나라는 빈 목록).</summary>
    public static IReadOnlyList<GatherTarget> Targets(GatherKingdom kingdom, Func<GatherKind, bool> kinds, int area)
    {
        var all = new List<GatherTarget>();
        foreach (var layer in kingdom.Layers)
        {
            if (!kinds(layer.Kind)) continue;
            foreach (var spot in layer.Spots)
                if ((area < 0 || spot.Area == area) && kingdom.Game(spot) is { } at) all.Add(new GatherTarget(layer.Kind, layer.Name, at.X, at.Y));
        }
        return all;
    }

    /// <summary>가까운 것끼리 이어 돌 차례 (start 에서 가장 가까운 자리부터 · 모르면 첫 자리부터).</summary>
    public static IReadOnlyList<GatherTarget> Order(IReadOnlyList<GatherTarget> spots, (int X, int Y)? start = null)
    {
        var rest = spots.ToList();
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
