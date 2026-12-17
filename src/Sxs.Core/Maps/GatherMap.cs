namespace Sxs.Core.Maps;

/// <summary>
/// 채집 지도의 자료가 오는 곳: Purrwikimania 의 「Gathering map」.
/// 자료(칸 · 구역 · 채집 자리)만 받아 우리 창에 직접 그린다. 저장소에는 담지 않고 쓰는 사람 컴퓨터가 사이트에서 바로 받으며,
/// 창에 출처와 원래 쪽으로 가는 단추를 둔다 (사이트가 바라는 것: 이름을 적고 링크를 걸 것).
/// </summary>
public static class GatherMap
{
    public const string SiteName = "Purrwikimania";

    private const string Root = "https://www.purrwikimania.com/";

    /// <summary>지도 자료 한 벌 (왕국마다 칸 · 구역 · 채집 자리).</summary>
    public static Uri Data { get; } = new(Root + "assets/gathermap.json");

    /// <summary>재료 그림. 이름은 <see cref="GatherAtlas"/> 가 꼴을 확인한 것만 온다.</summary>
    public static Uri Icon(string icon) => new(Root + "assets/materials/" + icon);

    /// <summary>원래 지도 (브라우저로 열 때).</summary>
    public static Uri Page(int? kingdom) => new($"{Root}gathering-map{(kingdom is > 0 and < 1000 ? $"#map={kingdom}&show=refined" : "")}");
}
