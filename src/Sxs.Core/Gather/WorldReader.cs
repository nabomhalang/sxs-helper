using System.Text.RegularExpressions;
using Sxs.Core.Homework;
using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>
/// 월드 화면(맵 탐색)에서 읽은 것.
/// </summary>
/// <param name="Position">미니맵 아래 좌표 — **캐릭터가 서 있는 칸** (화면이 비추는 곳이 아니다). 못 읽으면 null.</param>
/// <param name="Loot">방금 캔 것 (「감자x4」 띠). 안 떠 있으면 null.</param>
/// <param name="Refused">「현재 상태에서 할 수 없어요.」 가 떠 있나 — 멀리 있는 재료를 바로 눌렀을 때.</param>
/// <param name="Notice">알림 한 줄에서 읽은 글 (없으면 빈칸).</param>
public sealed record WorldSight((int X, int Y)? Position, (string Item, int Count)? Loot, bool Refused, string Notice = "")
{
    /// <summary>하루 한도가 찼다는 알림으로 보이나 (「이미 충분히 … 다른 사람을 위해 남겨 …」 — 정확한 글은 아직 못 봄).</summary>
    public bool Full => Notice.Contains("충분", StringComparison.Ordinal) || Notice.Contains("남겨", StringComparison.Ordinal) || Notice.Contains("한도", StringComparison.Ordinal);
}

/// <summary>월드 화면의 글자 읽기 — 누르지 않고 보기만 한다. 자리는 900 × 1600 화면 기준.</summary>
public static partial class WorldReader
{
    /// <summary>미니맵 아래 「숲의 나라 16 (25, 125)」.</summary>
    public static readonly ShopField PositionField = new(new Area(600, 322, 300, 40), ShopInk.Light);

    /// <summary>캤을 때 뜨는 띠의 글자 「감자x4」 (아이콘 오른쪽).</summary>
    public static readonly ShopField LootField = new(new Area(395, 498, 330, 48), ShopInk.Light);

    /// <summary>화면 위쪽 알림 한 줄 (「현재 상태에서 할 수 없어요.」 · 들어선 구역 이름).</summary>
    public static readonly ShopField NoticeField = new(new Area(240, 392, 420, 48), ShopInk.Light);

    /// <summary>월드 화면인지 알아보는 조각(탐색 단추의 사과 그림 · data/gather/world.png)이 놓인 자리.</summary>
    public const int MarkX = 640, MarkY = 1490;

    /// <summary>월드 화면인가: 탐색 단추의 그림이 제자리에 있다 (큰 지도 · 다른 화면에는 없다).</summary>
    public static bool IsWorld(Picture frame, Picture mark) => Matcher.Diff(frame, mark, MarkX, MarkY) <= Screens.ScreenTable.Threshold;

    public static WorldSight Read(Picture frame, IShopTextReader reader)
    {
        var notice = reader.Read(frame, NoticeField);
        return new(Position(reader.Read(frame, PositionField)), Loot(reader.Read(frame, LootField)), Refused(notice),
            notice.Select(Squeeze).OrderByDescending(t => t.Length).FirstOrDefault() ?? "");
    }

    /// <summary>
    /// 좌표: 여러 번(배율) 읽은 것 중 가장 많이 나온 값. 닫는 괄호까지 읽힌 것만 센다 —
    /// 끝 숫자와 괄호가 한 글자로 뭉개져 읽히는 일이 있어서 (「(32,5기」), 그런 것은 버린다.
    /// </summary>
    public static (int X, int Y)? Position(IReadOnlyList<string> texts) => Most(texts.Select(text =>
        PositionPattern().Match(Squeeze(text)) is { Success: true } m ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) : ((int, int)?)null));

    /// <summary>캔 것: 「이름x수」 가 통째로 읽힌 것 중 가장 많이 나온 값.</summary>
    public static (string Item, int Count)? Loot(IReadOnlyList<string> texts) => Most(texts.Select(text =>
        LootPattern().Match(Squeeze(text)) is { Success: true } m ? (m.Groups[1].Value, int.Parse(m.Groups[2].Value)) : ((string, int)?)null));

    public static bool Refused(IReadOnlyList<string> texts) => texts.Any(text => Squeeze(text).Contains("할수없", StringComparison.Ordinal));

    private static string Squeeze(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    private static T? Most<T>(IEnumerable<T?> values) where T : struct =>
        values.Where(v => v is not null).GroupBy(v => v!.Value).OrderByDescending(g => g.Count()).Select(g => (T?)g.Key).FirstOrDefault();

    [GeneratedRegex(@"\((\d{1,3})[,.](\d{1,3})\)$")]
    private static partial Regex PositionPattern();

    [GeneratedRegex(@"^([가-힣]{1,12})[xX×](\d{1,4})$")]
    private static partial Regex LootPattern();
}
