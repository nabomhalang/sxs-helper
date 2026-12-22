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
    private static readonly string[] FullWords = ["충분", "남겨", "한도", "횟수", "더이상", "최대"];

    /// <summary>하루 한도가 찼다는 알림으로 보이나 (「이미 충분히 … 다른 사람을 위해 남겨 …」 — 정확한 글은 아직 못 봄).</summary>
    public bool Full => FullWords.Any(word => Notice.Contains(word, StringComparison.Ordinal));

    /// <summary>
    /// 알림이 문장인가 (열 글자 넘고 「…요」 · 「…다」 로 끝난다). 걸어가다 뜨는 구역 이름(「소원 꽃바다」 · 「숲의 나라 2」)은 짧아서 아니다.
    /// 재료에 닿았는데 문장이 뜨면 못 캔다는 말로 본다 (한도 · 가방 가득 — 정확한 글을 몰라서).
    /// </summary>
    public bool Sentence => Notice.TrimEnd('.', '!', '~', '。') is { Length: >= 10 } text && text[^1] is '요' or '다';

    /// <summary>좌표 칸에서 읽힌 글 그대로 (빈칸 뺌 · 배율마다 읽은 것을 이음). 숫자로 못 읽혀도 「아까와 같은가」 는 볼 수 있다 — 서 있는지 볼 때.</summary>
    public string Label { get; init; } = "";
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

    /// <summary>둘째 조각(「탐색 N회」 단추의 사과 그림 · data/gather/world2.png)이 놓인 자리.</summary>
    public const int Mark2X = 782, Mark2Y = 1482;

    /// <summary>
    /// 「탐색」 단추가 **하나만** 있을 때 그 단추의 사과 그림(첫째 조각과 같은 그림)이 놓이는 자리.
    /// 탐색 횟수(사과)가 모자라면 「탐색 N회」 단추가 없어지고 「탐색」 단추가 그 자리(오른쪽)로 옮겨 앉는다
    /// (12-21 실제 게임: 사과 1개 → 단추 하나 · 첫째 조각을 이 자리에 대면 차이 3.4 · 기준 6. 단추 둘의 자리만 보던 `0.11.0-beta.9` 는
    /// 「맵 탐색 화면을 띄운 뒤 다시 해 주세요」 라며 시작도 못 했다).
    /// </summary>
    public const int LoneX = 783, LoneY = 1490;

    /// <summary>
    /// 셋째 조각(탐색 단추 위쪽의 얼굴 단추 · data/gather/world3.png)이 놓인 자리. 탐색 단추에서 세로로 190점 넘게 떨어져 있어서
    /// 얼굴 말풍선(몸통 70점 · 빛까지 100점쯤 · 화면 아래 · 오른쪽 가장자리를 따라 뜬다)이 탐색 단추와 이것을 한꺼번에 덮지 못한다
    /// (실제 월드 화면에서 말풍선이 가린 곳: 아래 가장자리 y 1476 ~ 1597 · 오른쪽 가장자리 x 780 ~ 878 — 이 조각의 오른쪽 끝 733 에서 47점 밖).
    /// 실제 월드 화면 926장에서 차이 0.00 (바탕이 불투명하다) · 큰 지도 · 뜬 창 · 다른 화면 260여 장에서 55 넘음.
    /// </summary>
    public const int Mark3X = 686, Mark3Y = 1252;

    /// <summary>
    /// 월드 화면인가: 탐색 단추 둘 · 하나 남은 탐색 단추 · 얼굴 단추 중 **하나라도** 그림이 제자리에 있다 (큰 지도 · 다른 화면에는 하나도 없다).
    /// 캐릭터가 화면 밖에 있으면 캐릭터 쪽을 가리키는 얼굴 말풍선이 화면 가장자리를 따라 뜨는데, 그것이 단추 하나를 덮는다
    /// (12-20 실제 게임: 감자를 캔 뒤 다음 자리로 화면을 옮기자 왼쪽 단추가 덮여 「월드 화면이 아닌 화면」 으로 보고 멈췄다 — 차이 31.6 · 기준 6).
    /// 두 조각 사이가 82점이고 말풍선은 70점쯤이라 둘을 한꺼번에 덮지는 못한다 (실제 월드 화면 243장: 하나가 덮인 것 4장 · 둘 다 덮인 것 없음).
    /// <para>
    /// 탐색 단추가 하나만 있는 화면(<see cref="LoneX"/>)도 월드 화면이다. 그때는 말풍선이 그 하나를 덮으면 탐색 단추로는 알 길이 없어서,
    /// 셋째 조각(얼굴 단추)이 제자리에 있으면 월드 화면으로 본다 — 뜬 창은 그 자리를 덮거나 어둡게 해서 이 조각도 같이 어긋난다
    /// (「공허의 틈」 창은 흰 몸통이 덮어서 76 · 어둡게만 된 메뉴 화면 64 · 검은 막이 5% 만 끼어도 6 을 넘는다).
    /// </para>
    /// </summary>
    /// <param name="mark2">둘째 조각. 없으면 첫째만 본다.</param>
    /// <param name="mark3">셋째 조각 (얼굴 단추). 없으면 탐색 단추만 본다.</param>
    public static bool IsWorld(Picture frame, Picture mark, Picture? mark2 = null, Picture? mark3 = null) =>
        At(frame, mark, MarkX, MarkY) || At(frame, mark2, Mark2X, Mark2Y) || At(frame, mark, LoneX, LoneY) || At(frame, mark3, Mark3X, Mark3Y);

    /// <summary>월드 화면으로 본 까닭 (기록 · 명령줄용): 「탐색」 · 「탐색 N회」 · 「탐색(하나)」 · 「얼굴 단추」 중 맞은 것. 하나도 안 맞으면 빈 글.</summary>
    public static string WorldBy(Picture frame, Picture mark, Picture? mark2 = null, Picture? mark3 = null) => string.Join(" · ", new[]
    {
        At(frame, mark, MarkX, MarkY) ? "탐색" : "", At(frame, mark2, Mark2X, Mark2Y) ? "탐색 N회" : "",
        At(frame, mark, LoneX, LoneY) ? "탐색(하나)" : "", At(frame, mark3, Mark3X, Mark3Y) ? EmoteOnly : "",
    }.Where(by => by.Length > 0));

    /// <summary><see cref="WorldBy"/> 가 얼굴 단추만 맞았을 때 내는 글.</summary>
    public const string EmoteOnly = "얼굴 단추";

    private static bool At(Picture frame, Picture? mark, int x, int y) => mark is not null && Matcher.Diff(frame, mark, x, y) <= Screens.ScreenTable.Threshold;

    /// <summary>자료 폴더에서 둘째 조각을 읽는다. 없거나 못 읽으면 null (첫째 조각만으로 돈다).</summary>
    public static Picture? LoadMark2(string dataDir) => LoadExtra(dataDir, "world2.png");

    /// <summary>자료 폴더에서 셋째 조각(얼굴 단추)을 읽는다. 없거나 못 읽으면 null (탐색 단추만으로 돈다).</summary>
    public static Picture? LoadMark3(string dataDir) => LoadExtra(dataDir, "world3.png");

    /// <summary>자료 폴더에서 초대 띠의 수락 단추 그림을 읽는다 (<see cref="InviteBanner"/>). 없거나 못 읽으면 null (초대 띠를 못 알아본다).</summary>
    public static Picture? LoadInvite(string dataDir) => LoadExtra(dataDir, "invite.png");

    internal static Picture? LoadExtra(string dataDir, string name)
    {
        try
        {
            string file = Path.Combine(dataDir, "gather", name);
            return File.Exists(file) ? Picture.Load(file) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>자료 폴더에서 그 조각을 읽는다. 못 읽으면 null 과 까닭.</summary>
    public static (Picture? Mark, string Problem) LoadMark(string dataDir)
    {
        try
        {
            return (Picture.Load(Path.Combine(dataDir, "gather", "world.png")), "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return (null, e.Message);
        }
    }

    public static WorldSight Read(Picture frame, IShopTextReader reader)
    {
        var notice = reader.Read(frame, NoticeField);
        var label = reader.Read(frame, PositionField);
        return new(Position(label), Loot(reader.Read(frame, LootField)), Refused(notice),
            notice.Select(Squeeze).OrderByDescending(t => t.Length).FirstOrDefault() ?? "") { Label = string.Join("|", label.Select(Squeeze)).Trim('|') };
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
