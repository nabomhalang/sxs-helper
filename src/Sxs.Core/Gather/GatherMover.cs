using Sxs.Core.Emulators;
using Sxs.Core.Maps;
using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>지금 있는 곳. Nation = 나라 번호 (모르면 null) · Look = 그것을 알아본 마지막 화면 · LookOnly = 보기만 하는 판이라 큰 지도를 못 열어 봤다.</summary>
public sealed record GatherPlace(int? Nation, GatherLook Look, bool LookOnly = false);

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
public sealed class GatherMover(GatherParts parts, IReadOnlyList<GatherKingdom> kingdoms, IReadOnlyDictionary<int, Picture> labels)
{
    /// <summary>손으로 옮기기를 기다리는 가장 긴 시간 · 그동안 화면을 보는 사이.</summary>
    public const int HandWaitMs = 180_000, HandLookMs = 2_000;

    /// <summary>나라 이름이 없는 곳에 이만큼(장면) 가만히 서 있으면 큰 지도를 열어 본다 · 그것도 이 시간에 한 번까지 (옮기는 중인 손을 방해하지 않게).</summary>
    public const int StillLooks = 5, PeekMs = 15_000;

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
        if (look is { Kind: GatherScreen.Map, Kingdom: { } shown } && BigMap.ViewBox(look.Frame!) is not null) return new(shown.Id, look);
        if (look.Kind == GatherScreen.Map || OtherMap(look))
        {
            if (!_p.Press) return new(null, look, LookOnly: true);
            if (_p.StopRequested()) return new(null, look);
            look = await _eyes.CloseMapAsync(look with { Kind = GatherScreen.Map }, ct);
        }
        if (look.Kind != GatherScreen.World) return new(null, look);
        if (Named(look) is { } read) return new(read, look);
        if (await _eyes.OpenMapAsync(look, ct) is not { } map) return new(null, look, LookOnly: true);
        return new(map.Kingdom?.Id, map);
    }

    /// <summary>쉰다 (<see cref="GatherEyes.PauseAsync"/>).</summary>
    public Task<bool> PauseAsync(int ms, CancellationToken ct) => _eyes.PauseAsync(ms, ct);

    /// <summary>그 나라로 옮긴다. waiting = 손으로 옮기기를 기다리기 시작했다 (언제까지).</summary>
    public async Task<(MoveEnd End, string Why)> GoAsync(GatherKingdom to, Action<DateTime> waiting, CancellationToken ct)
    {
        string name = GatherNames.Kingdom(to).Full;
        if (_p.StopRequested()) return (MoveEnd.Stopped, "");
        if (!_p.Press) return (MoveEnd.LookOnly, $"보기만 하는 판이라 여기까지예요 (다음 = {name}로 옮기기)");
        return await ByHandAsync(to, name, waiting, ct);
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
