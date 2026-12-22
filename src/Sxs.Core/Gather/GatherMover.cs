using Sxs.Core.Emulators;
using Sxs.Core.Maps;
using Sxs.Core.Run;
using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>지금 있는 곳. Nation = 나라 번호 (모르면 null) · Look = 그것을 알아본 마지막 화면 · LookOnly = 보기만 하는 판이라 큰 지도를 못 열어 봤다 ·
/// Elsewhere = 고르지 않은 나라의 큰 지도가 열려 있다 (어느 나라인지는 몰라도 옮겨 갈 수 있다) · Pressed = 알아보느라 눌렀다.</summary>
public sealed record GatherPlace(int? Nation, GatherLook Look, bool LookOnly = false, bool Elsewhere = false, bool Pressed = false);

public enum MoveEnd
{
    /// <summary>그 나라에 왔다.</summary>
    There,
    Stopped,
    /// <summary>기다리는 시간 안에 안 옮겨졌다.</summary>
    TooLong,
    /// <summary>화면을 못 찍는다.</summary>
    Lost,
    LookOnly,
}

/// <summary>지금 어느 나라에 있는지 보고, 다른 나라로 옮긴다.</summary>
/// <param name="kingdoms">이어서 도는 나라들 (큰 지도를 이 나라들에 대 본다).</param>
/// <param name="labels">나라 단추의 글자 (<see cref="NationRow.Load"/>).</param>
/// <param name="gate">「차원문」 창의 제목 · 「전송」 글자 (<see cref="GateWindow.Load"/> · 없으면 스스로 안 옮기고 손으로 옮기기를 기다린다).</param>
public sealed class GatherMover(GatherParts parts, IReadOnlyList<GatherKingdom> kingdoms, IReadOnlyDictionary<int, Picture> labels, GateMark? gate)
{
    /// <summary>손으로 옮기기를 기다리는 가장 긴 시간 · 그동안 화면을 보는 사이.</summary>
    public const int HandWaitMs = 180_000, HandLookMs = 2_000;

    /// <summary>나라 이름이 없는 곳에 이만큼(장면) 가만히 서 있으면 큰 지도를 열어 본다 · 그것도 이 시간에 한 번까지 (옮기는 중인 손을 방해하지 않게).</summary>
    public const int StillLooks = 5, PeekMs = 15_000;

    /// <summary>「전송」 뒤 불러오는 화면을 기다리는 끝 (12-23 실제로는 3 ~ 4초) · 표시를 누른 뒤 「차원문」 창을 기다리는 시간.</summary>
    public const int LoadWaitMs = 60_000, WindowWaitMs = 3_000;

    /// <summary>누를 수 있는 곳에 차원문 표시가 안 보일 때 지도를 끌어 보는 횟수의 끝.</summary>
    public const int MaxPan = 4;

    /// <summary>끌어올 곳이 화면 가운데에서 이만큼도 안 떨어져 있으면 끌지 않는다 — 새로 보일 것도 없고, 짧은 끌기는 그 자리를 누르는 것과 같다.</summary>
    public const int MinPan = 120;

    private readonly GatherParts _p = parts;
    private readonly GatherEyes _eyes = new(parts, kingdoms);

    /// <summary>
    /// 지금 어느 나라인가. 미니맵 아래 글에 나라 이름이 있으면 아무것도 누르지 않고 안다.
    /// 이름이 없는 곳(「해변 부락 (102, 192)」)이면 큰 지도를 열어 본다 — 큰 지도는 캐릭터가 있는 나라로 열린다.
    /// 처음부터 큰 지도가 열려 있으면 흰 네모가 있을 때만 그 나라로 친다 (다른 나라의 지도를 열어 본 채일 수 있다 — 그러면 닫고 본다).
    /// 고르지 않은 나라의 큰 지도도 (어느 나라인지는 못 읽지만) 아래의 나라 단추로 지도인 줄 알고 닫는다.
    /// </summary>
    public async Task<GatherPlace> WhereAsync(CancellationToken ct)
    {
        var look = await _eyes.LookAsync(ct);
        bool pressed = false;
        if (look is { Kind: GatherScreen.Map, Kingdom: { } shown } && BigMap.ViewBox(look.Frame!) is not null) return new(shown.Id, look);
        if (look.Kind == GatherScreen.Map || OtherMap(look))
        {
            if (!_p.Press) return new(null, look, LookOnly: true);
            if (_p.StopRequested()) return new(null, look);
            pressed = true;
            look = await _eyes.CloseMapAsync(look with { Kind = GatherScreen.Map }, ct);
        }
        if (look.Kind != GatherScreen.World) return new(null, look, Pressed: pressed);
        if (Named(look) is { } read) return new(read, look, Pressed: pressed);
        if (_p.StopRequested()) return new(null, look, Pressed: pressed);
        if (await _eyes.OpenMapAsync(look, ct) is not { } map) return new(null, look, LookOnly: true);
        return new(map.Kingdom?.Id, map, Elsewhere: OtherMap(map), Pressed: true);
    }

    /// <summary>어디인지 끝내 못 알아본 까닭 (<see cref="WhereAsync"/> 다음에 — 사람에게 보이는 글).</summary>
    public string Lost(GatherPlace place) =>
        _eyes.InviteEnd is not null ? "초대 창이 끝까지 안 사라졌어요 — 받거나 거절한 뒤 다시 해 주세요"
        : place.Look.Kind == GatherScreen.NoShot ? $"화면을 못 찍었어요 ({_eyes.ShotProblem})"
        : "게임에서 「맵 탐색」 화면을 띄운 뒤 다시 해 주세요 — " + (place.Pressed ? "큰 지도를 여닫아 봤는데 모르는 화면이 나왔어요" : "지금은 다른 화면이라 아무것도 누르지 않았어요");

    /// <summary>쉰다 (<see cref="GatherEyes.PauseAsync"/>).</summary>
    public Task<bool> PauseAsync(int ms, CancellationToken ct) => _eyes.PauseAsync(ms, ct);

    /// <summary>그 나라로 옮긴다: 스스로 옮겨 보고, 생각과 다른 화면이 나오면 더 누르지 않고 손으로 옮기기를 기다린다. waiting = 손으로 옮기기를 기다리기 시작했다 (언제까지).</summary>
    public async Task<(MoveEnd End, string Why)> GoAsync(GatherKingdom to, Action<DateTime> waiting, CancellationToken ct)
    {
        string name = GatherNames.Kingdom(to).Full;
        if (_p.StopRequested()) return (MoveEnd.Stopped, "");
        if (!_p.Press) return (MoveEnd.LookOnly, $"보기만 하는 판이라 여기까지예요 (다음 = {name}로 옮기기)");
        if (gate is not null)
        {
            _p.Say($"{name}로 옮겨요");
            var (end, why) = await ByGateAsync(to, name, gate, ct);
            if (end is { } known) return (known, why);
            if (_eyes.LastFrame is { } frame) _p.Keep?.Invoke("travel", frame);
            _p.Say($"  스스로 못 옮겼어요 — {why}");
        }
        return await ByHandAsync(to, name, waiting, ct);
    }

    /// <summary>
    /// 스스로 옮기기 (12-23 에 손으로 옮긴 것을 찍어 그대로): 큰 지도 → 맨 아래 나라 단추 (지도만 바뀐다) → 그 지도의 차원문 표시 → 「차원문」 창의 「전송」 → 불러오기 3 ~ 4초 → 그 차원문 앞.
    /// 드는 재화는 없다. 걸음마다 화면을 확인하고 누른다 · 안 먹었으면 누르기 전과 같은 화면일 때만 다시 (<see cref="GatherRunner.MaxDoorTaps"/> 번까지).
    /// End 가 null 이면 생각과 다른 화면이 나와 그만뒀다 (Why = 까닭) — 그 뒤로는 아무것도 누르지 않았다.
    /// </summary>
    private async Task<(MoveEnd? End, string Why)> ByGateAsync(GatherKingdom to, string name, GateMark gate, CancellationToken ct)
    {
        if (!labels.TryGetValue(to.Id, out var label)) return (null, "나라 단추의 그림이 없어요");
        // 화면을 보고 나서 이어 갈 수 없는 까닭: 못 찍음 · 멈춰 달라고 함 · 초대 창이 안 사라짐
        (MoveEnd? End, string Why)? Halt(GatherLook look) =>
            _p.StopRequested() || _eyes.ShotStopped || _eyes.InviteEnd == GatherEnd.Stopped ? (MoveEnd.Stopped, "")
            : look.Kind == GatherScreen.NoShot ? (MoveEnd.Lost, $"화면을 못 찍어서 멈춰요 ({_eyes.ShotProblem})")
            : _eyes.InviteEnd is not null ? (MoveEnd.Lost, "초대 창이 끝까지 안 사라져서 멈춰요 — 받거나 거절한 뒤 다시 시작해 주세요")
            : null;
        bool There(GatherLook look) => look.Kind == GatherScreen.Map && look.Kingdom!.Id == to.Id;

        // 1) 큰 지도
        var look = await _eyes.LookAsync(ct);
        if (Halt(look) is { } off) return off;
        if (look.Kind == GatherScreen.World)
        {
            look = (await _eyes.OpenMapAsync(look, ct))!;
            if (Halt(look) is { } off1) return off1;
        }
        if (look.Kind != GatherScreen.Map && !OtherMap(look)) return (null, "큰 지도를 못 열었어요");
        if (There(look) && BigMap.ViewBox(look.Frame!) is not null) return (MoveEnd.There, "");

        // 2) 나라 단추 → 지도가 그 나라로
        for (int n = 0; n < GatherRunner.MaxDoorTaps && !There(look); n++)
        {
            if (look.Kind != GatherScreen.Map && !OtherMap(look)) return (null, "나라 단추를 눌렀더니 다른 화면이 나왔어요");
            if (NationRow.Find(look.Frame!, label) is not var (x, y)) return (null, $"큰 지도에서 {name} 단추를 못 찾았어요");
            await _eyes.TapAsync(x, y, 9, $"{name} 단추", ct);
            look = await _eyes.WaitAsync(There, GatherRunner.DoorWaitMs, ct);
            if (Halt(look) is { } off2) return off2;
        }
        if (!There(look)) return (null, $"{name} 단추를 눌렀는데 지도가 안 바뀌었어요");

        // 3) 차원문 표시 → 「차원문」 창
        bool Open(GatherLook at) => at.Frame is { } frame && GateWindow.Shown(frame, gate);
        for (int pans = 0, taps = 0; !Open(look);)
        {
            if (!There(look)) return (null, "차원문을 눌렀더니 모르는 창이 떴어요");
            var portals = BigMap.Portals(look.Frame!);
            var near = portals.OrderBy(p => Math.Abs(p.X - WorldView.MidX) + Math.Abs(p.Y - WorldView.MidY)).ToList();
            if (near.FindIndex(p => GatherRunner.MapTappable(p.X, p.Y)) is >= 0 and var first)
            {
                if (taps++ >= GatherRunner.MaxDoorTaps) return (null, "차원문을 눌렀는데 창이 안 떴어요");
                await _eyes.TapAsync(near[first].X, near[first].Y, 4, "차원문", ct);
                look = await _eyes.WaitAsync(Open, WindowWaitMs, ct);
            }
            else
            {
                // 누를 수 있는 곳에 없다 → 가장자리에 보이는 표시(없으면 나라 가운데)가 화면 가운데로 오게 끈다
                if (pans++ >= MaxPan) return (null, "지도에서 차원문을 못 찾았어요");
                var goal = near.Count > 0 ? near[0] : look.Fix!.PixelOf(to.Width / 2, to.Height / 2);
                if (Math.Max(Math.Abs(goal.X - WorldView.MidX), Math.Abs(goal.Y - WorldView.MidY)) < MinPan) return (null, "지도에서 차원문을 못 찾았어요");
                await _eyes.DragMapAsync(goal, ct);
                await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 1000, 1400)), ct);
                look = await _eyes.WaitAsync(There, GatherRunner.MapSettleMs, ct);
            }
            if (Halt(look) is { } off3) return off3;
        }

        // 4) 「전송」 → 불러오기 → 도착
        for (int n = 0; n < GatherRunner.MaxDoorTaps && Open(look); n++)
        {
            await _eyes.TapAsync(GateWindow.Send.X, GateWindow.Send.Y, 14, "「전송」", ct);
            look = await _eyes.WaitAsync(at => !Open(at), GatherRunner.DoorWaitMs, ct);
            if (Halt(look) is { } off4) return off4;
        }
        if (Open(look)) return (null, "「전송」 을 눌렀는데 창이 그대로예요");
        look = await _eyes.WaitAsync(GatherScreen.World, LoadWaitMs, ct);
        if (Halt(look) is { } off5) return off5;
        if (look.Kind != GatherScreen.World) return (null, $"「전송」 뒤 {LoadWaitMs / 1000}초가 지나도 맵 탐색 화면이 안 나왔어요");
        // 막 도착한 화면은 밝아지는 중이라 글이 안 읽힐 수 있다 → 잠깐 더 본다 (그래도 나라 이름이 없으면 큰 지도로)
        look = await _eyes.WaitAsync(at => at.Kind == GatherScreen.World && Named(at) is not null, GatherRunner.DoorWaitMs, ct);
        if (Halt(look) is { } off6) return off6;
        var place = await WhereAsync(ct);
        if (Halt(place.Look) is { } off7) return off7;
        if (place.Nation != to.Id) return (null, "전송했는데 다른 나라예요");
        _p.Say($"  {name}에 왔어요");
        return (MoveEnd.There, "");
    }

    /// <summary>
    /// 손으로 옮기기를 기다린다. 보기만 하고, 미니맵 아래 글에 그 나라 이름이 뜨면 (또는 그 나라의 큰 지도에 흰 네모가 보이면) 온 것이다.
    /// 나라 이름이 없는 곳에 가만히 서 있을 때만 큰 지도를 한 번 열어 본다.
    /// </summary>
    private async Task<(MoveEnd End, string Why)> ByHandAsync(GatherKingdom to, string name, Action<DateTime> waiting, CancellationToken ct)
    {
        var until = _p.Clock.Now.AddMilliseconds(HandWaitMs);
        _p.Say($"{name}로 옮겨 주세요 — 옮기면 저절로 이어서 해요 ({HandWaitMs / 60_000}분까지 기다려요)");
        waiting(until);
        string last = "";
        int still = 0;
        var peeked = DateTime.MinValue;
        while (true)
        {
            if (!await _eyes.PauseAsync(HandLookMs, ct)) return (MoveEnd.Stopped, "");
            if (_p.Clock.Now >= until) return (MoveEnd.TooLong, $"{HandWaitMs / 60_000}분 동안 {name}로 안 옮겨져서 멈춰요");
            // 초대 창이 떠 있어도 기다리지 않고 본다 (여기서는 누르지 않으니 — 답은 사람이 한다)
            var look = await _eyes.LookAsync(ct, hold: false);
            if (look.Kind == GatherScreen.NoShot) return _eyes.ShotStopped ? (MoveEnd.Stopped, "") : (MoveEnd.Lost, $"화면을 못 찍어서 멈춰요 ({_eyes.ShotProblem})");
            if (look.Kind == GatherScreen.Map && look.Kingdom!.Id == to.Id && BigMap.ViewBox(look.Frame!) is not null) return Arrived();
            if (look.Kind != GatherScreen.World)
            {
                still = 0;
                continue;
            }
            var texts = _p.Reader.Read(look.Frame!, WorldReader.PositionField);
            if (GatherNames.KingdomIn(texts) is { } read)
            {
                if (read == to.Id) return Arrived();
                still = 0;
                continue;
            }
            if (_p.StopRequested()) return (MoveEnd.Stopped, "");
            string label = texts.FirstOrDefault(t => t.Length > 0) ?? "";
            still = label.Length > 0 && label == last ? still + 1 : 0;
            last = label;
            if (still < StillLooks || look.Invite || (_p.Clock.Now - peeked).TotalMilliseconds < PeekMs) continue;
            peeked = _p.Clock.Now;
            still = 0;
            _p.Say("  나라 이름이 안 적힌 곳이라 큰 지도로 봐요");
            if (await _eyes.OpenMapAsync(look, ct) is not { Kind: GatherScreen.Map } map) continue;
            if (map.Kingdom!.Id == to.Id) return Arrived();
            await _eyes.CloseMapAsync(map, ct);
        }

        (MoveEnd, string) Arrived()
        {
            _p.Say($"{name}예요 — 이어서 해요");
            return (MoveEnd.There, "");
        }
    }

    /// <summary>고르지 않은 나라의 큰 지도인가 — 지도로는 못 읽었지만 맨 아래에 나라 단추가 있다.</summary>
    private bool OtherMap(GatherLook look) => look is { Kind: GatherScreen.Other, Unlocated: true, Frame: { } frame } && labels.Values.Any(l => NationRow.Find(frame, l) is not null);

    private int? Named(GatherLook look) => GatherNames.KingdomIn(_p.Reader.Read(look.Frame!, WorldReader.PositionField));
}
