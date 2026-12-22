using Sxs.Core.Maps;

namespace Sxs.Core.Gather;

/// <summary>지금 있는 곳. Nation = 나라 번호 (모르면 null) · Look = 그것을 알아본 마지막 화면 · LookOnly = 보기만 하는 판이라 큰 지도를 못 열어 봤다.</summary>
public sealed record GatherPlace(int? Nation, GatherLook Look, bool LookOnly = false);

/// <summary>지금 어느 나라에 있는지 보고, 다른 나라로 옮긴다.</summary>
/// <param name="kingdoms">이어서 도는 나라들 (큰 지도를 이 나라들에 대 본다).</param>
public sealed class GatherMover(GatherParts parts, IReadOnlyList<GatherKingdom> kingdoms)
{
    private readonly GatherParts _p = parts;
    private readonly GatherEyes _eyes = new(parts, kingdoms);

    /// <summary>
    /// 지금 어느 나라인가. 미니맵 아래 글에 나라 이름이 있으면 아무것도 누르지 않고 안다.
    /// 이름이 없는 곳(「해변 부락 (102, 192)」)이면 큰 지도를 열어 본다 — 큰 지도는 캐릭터가 있는 나라로 열린다.
    /// 처음부터 큰 지도가 열려 있으면 흰 네모가 있을 때만 그 나라로 친다 (다른 나라의 지도를 열어 본 채일 수 있다 — 그러면 닫고 본다).
    /// </summary>
    public async Task<GatherPlace> WhereAsync(CancellationToken ct)
    {
        var look = await _eyes.LookAsync(ct);
        if (look is { Kind: GatherScreen.Map, Kingdom: { } shown })
        {
            if (BigMap.ViewBox(look.Frame!) is not null) return new(shown.Id, look);
            if (!_p.Press) return new(null, look, LookOnly: true);
            look = await _eyes.CloseMapAsync(look, ct);
        }
        if (look.Kind != GatherScreen.World) return new(null, look);
        if (GatherNames.KingdomIn(_p.Reader.Read(look.Frame!, WorldReader.PositionField)) is { } read) return new(read, look);
        if (await _eyes.OpenMapAsync(look, ct) is not { } map) return new(null, look, LookOnly: true);
        return new(map.Kingdom?.Id, map);
    }
}
