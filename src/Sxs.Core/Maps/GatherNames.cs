namespace Sxs.Core.Maps;

/// <summary>
/// 채집 지도의 우리말. 왕국 이름은 한국 서버에서 쓰는 말이고, 재료 이름은 한국어 자료를 못 찾아 영어판을 옮긴 것이다 (지어낸 이름은 소리 나는 대로)
/// — 그래서 창에 게임 그림을 같이 보인다. 모르는 이름은 적힌 그대로 둔다.
/// </summary>
public static class GatherNames
{
    /// <summary>왕국 이름: 짧게(고르는 칸) · 다.</summary>
    public static (string Short, string Full) Kingdom(GatherKingdom kingdom) => kingdom.Id switch
    {
        11 => ("숲", "숲의 나라"),
        12 => ("바위", "바위의 나라"),
        13 => ("안개", "안개의 나라"),
        14 => ("비늘", "비늘의 나라"),
        17 => ("바람", "바람의 나라"),
        19 => ("하파디", "하파디"),
        21 => ("이그니스", "이그니스"),
        23 => ("에페리스", "에페리스"),        // 12-23 에 지도 자료에 생긴 나라 (Aeperis) — 한국 서버 이름을 아직 몰라 소리 나는 대로. 그래서 화면에서 읽는 이름(KnownKingdoms)에는 안 넣는다
        _ => (kingdom.Name, kingdom.Name),
    };

    /// <summary>우리가 이름을 아는 나라들 (게임 화면의 「숲의 나라 16 (25, 125)」 에 적히는 말).</summary>
    public static readonly IReadOnlyList<string> KnownKingdoms = ["숲의 나라", "바위의 나라", "안개의 나라", "비늘의 나라", "바람의 나라", "하파디", "이그니스"];

    private static readonly IReadOnlyList<int> KnownIds = [11, 12, 13, 14, 17, 19, 21];

    /// <summary>화면에서 읽은 글(여러 번 읽은 것)에 적힌 나라의 번호. 아무 나라도 못 읽었거나 두 나라가 섞여 읽혔으면 null.</summary>
    public static int? KingdomIn(IEnumerable<string> texts)
    {
        var read = texts.Select(t => string.Concat(t.Where(c => !char.IsWhiteSpace(c)))).ToList();
        var found = KnownIds.Where((_, n) => read.Any(t => t.Contains(KnownKingdoms[n].Replace(" ", ""), StringComparison.Ordinal))).ToList();
        return found.Count == 1 ? found[0] : null;
    }

    /// <summary>
    /// 화면에서 읽은 글(여러 번 읽은 것)에 **다른** 나라 이름이 적혀 있으면 그 이름. 이 나라 이름이 읽혔거나 아무 나라도 못 읽었으면 null.
    /// </summary>
    public static string? OtherKingdom(IEnumerable<string> texts, GatherKingdom kingdom)
    {
        static string Squeeze(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
        var read = texts.Select(Squeeze).ToList();
        string mine = Squeeze(Kingdom(kingdom).Full);
        if (read.Any(t => t.Contains(mine, StringComparison.Ordinal))) return null;
        return KnownKingdoms.FirstOrDefault(name => Squeeze(name) != mine && read.Any(t => t.Contains(Squeeze(name), StringComparison.Ordinal)));
    }

    /// <summary>구역 이름: 「Verdantglade XVII」 → 「숲의 나라 17」.</summary>
    public static string Area(GatherKingdom kingdom, int area) =>
        AreaNumber(kingdom, area) is { } n ? $"{Kingdom(kingdom).Full} {n}" : kingdom.Areas[area];

    /// <summary>지도 위에 적을 구역 번호 (번호가 아닌 이름이면 null).</summary>
    public static int? AreaNumber(GatherKingdom kingdom, int area)
    {
        string name = kingdom.Areas[area];
        return name.StartsWith(kingdom.Name + " ", StringComparison.Ordinal) ? Roman(name[(kingdom.Name.Length + 1)..]) : null;
    }

    public static string Item(string english) => Items.GetValueOrDefault(english, english);

    /// <summary>
    /// 그 재료의 우리 이름이 **게임에서 캤을 때 뜨는 이름 그대로**인가 (캔 것의 띠로 확인한 것만 — 나머지는 영어 이름을 옮긴 짐작이다).
    /// 확인한 이름의 자리에서 다른 이름이 캐지면 다른 것을 캔 것이고, 짐작한 이름의 자리에서는 우리 표가 틀린 것일 수 있다.
    /// </summary>
    public static bool Confirmed(string english) => english is "Potato" or "Rounberry" or "Chestnut" or "Petal Fish" or "Prickle Pear" or "Oasis Star";

    public static int? Roman(string text)
    {
        int sum = 0, last = 0;
        for (int i = text.Length - 1; i >= 0; i--)
        {
            int value = text[i] switch { 'I' => 1, 'V' => 5, 'X' => 10, 'L' => 50, _ => 0 };
            if (value == 0) return null;
            sum += value < last ? -value : value;
            last = Math.Max(last, value);
        }
        return sum > 0 ? sum : null;
    }

    private static readonly Dictionary<string, string> Items = new(StringComparer.Ordinal)
    {
        ["Mine"] = "보석 광산", ["T1 Gem"] = "1티어 보석", ["Refined Ore"] = "정제 광석",
        ["Potato"] = "감자", ["Sweet Potato"] = "고구마",
        ["Rounberry"] = "두두베리", ["Plump Rounberry"] = "통통한 두두베리",      // 게임에 뜨는 이름 (캤을 때 「두두베리x2」)
        ["Bird Egg"] = "새알", ["Blue Bird Egg"] = "파란 새알", ["Cobalt Bird Egg"] = "코발트 새알",
        ["Prickle Pear"] = "가시열매", ["Thorn Pear"] = "뾰족가시열매",             // 게임에 뜨는 이름 (12-22 에 캤을 때)
        ["Chestnut"] = "갑각밤", ["Ferrous Chestnut"] = "무쇠 갑각밤",              // 게임에 뜨는 이름 (캤을 때 「갑각밤x2」) — 윗등급 이름은 짐작
        ["Oasis Star"] = "오아시스의 별", ["Oasis Nova"] = "오아시스 노바",        // 게임에 뜨는 이름 (캤을 때 「오아시스의별」) — 윗등급 이름은 짐작
        ["Aqua Dancer"] = "아쿠아 댄서", ["Dancing Leaf"] = "춤추는 잎",
        ["Petal Fish"] = "꽃잎어", ["Fresh Petal Fish"] = "싱싱한 꽃잎어",          // 게임에 뜨는 이름 (캤을 때 「꽃잎어x2」) — 윗등급 이름은 짐작
        ["Octopus"] = "문어", ["Tidal Octopus"] = "파도 문어",
        ["Beans"] = "콩", ["Crunchy Beans"] = "아삭한 콩",
        ["Bamboo Shoot"] = "죽순", ["Prime Bamboo Shoot"] = "최상급 죽순",
        ["Bigclaw Crab"] = "왕집게 게", ["Giant Claws"] = "왕집게발", ["Archclaw Crab"] = "아치클로 게",
        ["Orchid Spore"] = "난초 포자", ["Starlit Orchid Spore"] = "별빛 난초 포자",
        ["Cloud Conch"] = "구름 소라", ["Cloud Conch Fillets"] = "구름 소라살", ["Anemo Conch Fillets"] = "바람 소라살",
        ["Solberry"] = "솔베리", ["Golden Solberry"] = "황금 솔베리",
        ["Pumpkin"] = "호박", ["Giant Pumpkin"] = "왕호박",
        ["Bounceberry"] = "바운스베리",
        ["Crystal Pineapple"] = "수정 파인애플", ["Sunlit Crystal Pineapple"] = "햇살 수정 파인애플",
        ["Dragon Fruit"] = "용과", ["Succulent Dragon Fruit"] = "즙 많은 용과",
        ["Frozen Shrimp"] = "얼음 새우", ["Deep-Frozen Shrimp"] = "꽁꽁 언 새우",
        ["Cryo Berry"] = "크라이오 베리", ["Azure Cryo Berry"] = "푸른 크라이오 베리",
        ["Azurite Blueberry"] = "아주라이트 블루베리", ["Sweet Azurite Blueberry"] = "달콤한 아주라이트 블루베리",
        ["Obsidian Sea Cucumber"] = "흑요석 해삼", ["Premium Obsidian Sea Cucumber"] = "최상급 흑요석 해삼",
        ["Pink Diamond Fruit"] = "핑크 다이아 열매", ["Radiant Pink Diamond Fruit"] = "찬란한 핑크 다이아 열매",
    };
}
