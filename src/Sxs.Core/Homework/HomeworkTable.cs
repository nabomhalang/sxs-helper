using Sxs.Core.Screens;

namespace Sxs.Core.Homework;

/// <summary>과금 단계 하나 (무과금 · 소과금 · 중과금 · 핵과금).</summary>
public sealed record HomeworkTier(string Id, string Name, string Sub);

/// <summary>등급을 고르는 숙제의 등급 하나 (예: 길드 도구 150 · 450).</summary>
public sealed record HomeworkOption(string Id, string Name, string Tip, IReadOnlyList<int> Prices);

/// <summary>숙제를 대신 사는 흐름의 종류.</summary>
public enum BuyKind
{
    /// <summary>수량을 맞추고 합계가 적힌 단추를 한 번 (재료 비경 · 아레나 티켓).</summary>
    Buy,

    /// <summary>수량 막대(− · +)를 맞추고 단추 한 번 · 산 만큼 늘었는지는 여는 화면의 횟수로 (일일 던전 보상 횟수).</summary>
    Slide,

    /// <summary>한 번씩 누름 · 루나가 드는 번째엔 확인 창 (길드 기부).</summary>
    Donate,
}

/// <summary>
/// 숙제를 대신 사는 흐름 (homework.toml 의 [paid.buy]). 자리는 900 x 1600 화면 기준 · 화면 id 는 화면 지도(atlas)의 것.
/// 창은 지도의 Screen → Dialog 길로 열고 Dialog 의 나가는 법으로 닫는다.
/// </summary>
/// <param name="Read">data/shop.toml 의 읽을 칸 id.</param>
/// <param name="Plus">수량 「+」 (Buy · Slide).</param>
/// <param name="Confirm">확인 창 (지도의 팝업 · Donate 만) · ConfirmRead = 그 창의 읽을 칸 · ConfirmOk = 「확인」 자리.</param>
/// <param name="Verified">실제 게임에서 끝까지 본 흐름인가.</param>
public sealed record HomeworkBuy(
    BuyKind Kind, string Screen, string Dialog, string Read, (int X, int Y)? Plus, (int X, int Y) Button,
    string? Confirm, string? ConfirmRead, (int X, int Y)? ConfirmOk, bool Verified)
{
    /// <summary>끝까지 본 것은 아니지만 창에서 고를 수 있나 (「시험 중」). 숫자가 하나라도 생각과 다르면 안 사고 멈추는 것은 같다.</summary>
    public bool Trial { get; init; }

    /// <summary>창에서 고를 수 있나.</summary>
    public bool Open => Verified || Trial;

    /// <summary>수량 「−」 (Slide 만).</summary>
    public (int X, int Y)? Minus { get; init; }

    /// <summary>여는 화면에서 남은 횟수를 읽을 칸 id (data/shop.toml · Slide 만).</summary>
    public string? Room { get; init; }
}

/// <summary>루나가 드는 숙제 하나.</summary>
/// <param name="Prices">그날 n번째에 드는 루나 (등급이 있는 숙제는 빈 목록 — 등급마다 따로).</param>
/// <param name="Preset">단계 id → 기본 횟수 (없는 단계는 0).</param>
/// <param name="OptionPreset">단계 id → 기본 등급 id.</param>
/// <param name="Guild">길드가 있어야 하는 숙제.</param>
/// <param name="Unsure">게임 화면으로 아직 다 확인 못 한 값이면 그 까닭 (없으면 빈칸).</param>
/// <param name="Limit">게임에서 하루에 살 수 있는 최대 (구매 창의 「n/N」 의 N). 값을 아는 것(사다리 길이)보다 클 수 있다 — 재료 비경은 20 인데 값은 10번째까지만 안다.</param>
/// <param name="Buy">대신 사는 흐름 (없으면 대신 못 삼).</param>
public sealed record HomeworkItem(
    string Id, string Group, string Name, string Sub, IReadOnlyList<int> Prices,
    IReadOnlyDictionary<string, int> Preset, IReadOnlyList<HomeworkOption> Options, IReadOnlyDictionary<string, string> OptionPreset,
    bool Guild, string Unsure, int Limit, HomeworkBuy? Buy = null)
{
    /// <summary>등급 id 로 찾기 (없거나 모르는 id 면 첫 등급 · 등급이 없는 숙제면 null).</summary>
    public HomeworkOption? Option(string? id) =>
        Options.Count == 0 ? null : Options.FirstOrDefault(o => o.Id == id) ?? Options[0];

    /// <summary>그 등급(등급이 없으면 숙제)의 값 사다리.</summary>
    public IReadOnlyList<int> PricesFor(string? optionId) => Option(optionId)?.Prices ?? Prices;

    public int PresetFor(string tierId) => Preset.GetValueOrDefault(tierId);
}

/// <summary>루나가 안 드는 숙제 (창에서 손으로 체크만).</summary>
/// <param name="Id">오늘 한 것 기록(homework-today.json)의 열쇠 — 이름이 바뀌어도 체크가 안 풀리게.</param>
public sealed record FreeHomework(string Id, string Name, string Sub, bool Guild);

/// <summary>
/// 일일 숙제 표 (data/homework.toml). PowerShell 판 homework\homework.psd1 자리 — 값은 같다.
/// 숙제가 늘면 이 파일에 줄을 더하면 된다 (창 코드는 그대로).
/// </summary>
public sealed class HomeworkTable
{
    public const string FileName = "homework.toml";

    /// <summary>창의 단계 고르기 맨 끝 「직접」 (손으로 고친 횟수).</summary>
    public const string CustomTier = "custom";

    /// <summary>매일 이 시각에 횟수 · 값이 처음으로 돌아간다.</summary>
    public int ResetHour { get; }

    public IReadOnlyList<HomeworkTier> Tiers { get; }
    public IReadOnlyList<HomeworkItem> Paid { get; }
    public IReadOnlyList<FreeHomework> Free { get; }

    private HomeworkTable(int resetHour, IReadOnlyList<HomeworkTier> tiers, IReadOnlyList<HomeworkItem> paid, IReadOnlyList<FreeHomework> free)
    {
        ResetHour = resetHour;
        Tiers = tiers;
        Paid = paid;
        Free = free;
    }

    public HomeworkTier? Tier(string id) => Tiers.FirstOrDefault(t => t.Id == id);

    public HomeworkItem? Item(string id) => Paid.FirstOrDefault(i => i.Id == id);

    public FreeHomework? FreeItem(string id) => Free.FirstOrDefault(f => f.Id == id);

    /// <param name="dir">data 폴더.</param>
    /// <exception cref="GameDataException">파일이 없거나 칸이 틀렸을 때 (어느 칸인지 적어서).</exception>
    public static HomeworkTable Load(string dir)
    {
        var root = TomlNode.Read(Path.Combine(dir, FileName), FileName);
        int resetHour = root.NumberOr("reset_hour", 8);
        if (resetHour is < 0 or > 23) throw new GameDataException($"{FileName} 의 reset_hour 는 0 ~ 23 이어야 해요.");

        var tiers = root.Tables("tiers", (t, i) => $"단계 {i + 1}")
            .Select(t => new HomeworkTier(t.Text("id"), t.Text("name"), t.TextOr("sub", "")))
            .ToList();
        if (tiers.Count == 0) throw new GameDataException($"{FileName} 에 단계([[tiers]])가 없어요.");
        Unique(tiers.Select(t => t.Id).Append(CustomTier), "단계 id");
        var tierIds = tiers.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);

        var paid = new List<HomeworkItem>();
        foreach (var p in root.Tables("paid", (t, i) => t.TryGetValue("id", out var id) ? $"숙제 '{id}'" : $"숙제 {i + 1}"))
        {
            var options = p.Tables("options", (t, i) => t.TryGetValue("id", out var id) ? $"등급 '{id}'" : $"등급 {i + 1}")
                .Select(o => new HomeworkOption(o.Text("id"), o.Text("name"), o.TextOr("tip", ""), Prices(o)))
                .ToList();
            Unique(options.Select(o => o.Id), p.Where + " 의 등급 id");
            IReadOnlyList<int> prices = options.Count > 0 ? [] : Prices(p);

            var preset = new Dictionary<string, int>(StringComparer.Ordinal);
            if (p.Table("preset", "preset") is { } pt)
                foreach (var key in pt.Keys)
                {
                    if (!tierIds.Contains(key)) throw new GameDataException($"{pt.Where} 의 {key} 는 없는 단계예요.");
                    int n = pt.Number(key);
                    int max = options.Count > 0 ? options.Min(o => o.Prices.Count) : prices.Count;
                    if (n < 0 || n > max) throw new GameDataException($"{pt.Where} 의 {key} 는 0 ~ {max} 이어야 해요.");
                    preset[key] = n;
                }

            var optionPreset = new Dictionary<string, string>(StringComparer.Ordinal);
            if (p.Table("option_preset", "option_preset") is { } ot)
                foreach (var key in ot.Keys)
                {
                    if (!tierIds.Contains(key)) throw new GameDataException($"{ot.Where} 의 {key} 는 없는 단계예요.");
                    string id = ot.Text(key);
                    if (options.All(o => o.Id != id)) throw new GameDataException($"{ot.Where} 의 {key} = '{id}' 는 없는 등급이에요.");
                    optionPreset[key] = id;
                }

            // 하루 최대: 없으면 값 사다리 길이 (등급이 있으면 가장 긴 것). 사다리보다 작으면 틀린 것
            int ladder = options.Count > 0 ? options.Max(o => o.Prices.Count) : prices.Count;
            int limit = p.NumberOr("limit", ladder);
            if (limit < ladder) throw new GameDataException($"{p.Where} 의 limit 는 값 사다리 길이({ladder})보다 작을 수 없어요.");

            var buy = p.Table("buy", "buy") is { } bt ? Buy(bt, options.Count > 0) : null;

            paid.Add(new HomeworkItem(
                p.Text("id"), p.Text("group"), p.Text("name"), p.TextOr("sub", ""), prices,
                preset, options, optionPreset, p.Flag("guild"), p.TextOr("unsure", ""), limit, buy));
        }
        if (paid.Count == 0) throw new GameDataException($"{FileName} 에 루나 숙제([[paid]])가 없어요.");
        Unique(paid.Select(p => p.Id), "숙제 id");

        var free = root.Tables("free", (t, i) => t.TryGetValue("id", out var id) ? $"루나 안 드는 숙제 '{id}'" : $"루나 안 드는 숙제 {i + 1}")
            .Select(f => new FreeHomework(f.Text("id"), f.Text("name"), f.TextOr("sub", ""), f.Flag("guild")))
            .ToList();
        // 체크 기록은 id 하나로 찾는다 → 루나 숙제와도 겹치면 안 된다
        Unique(paid.Select(p => p.Id).Concat(free.Select(f => f.Id)), "숙제 id");

        return new HomeworkTable(resetHour, tiers, paid, free);
    }

    private static HomeworkBuy Buy(TomlNode b, bool hasOptions)
    {
        if (hasOptions) throw new GameDataException($"{b.Where}: 등급을 고르는 숙제는 아직 대신 살 수 없어요.");
        var kind = b.Text("kind") switch
        {
            "buy" => BuyKind.Buy,
            "slide" => BuyKind.Slide,
            "donate" => BuyKind.Donate,
            var other => throw new GameDataException($"{b.Where} 의 kind = \"{other}\" 를 모르겠어요 (되는 것: buy · slide · donate)."),
        };
        static (int X, int Y) Point(int[] p) => (p[0], p[1]);
        static (int X, int Y)? Maybe(int[]? p) => p is null ? null : Point(p);
        var plus = Maybe(b.Numbers("plus", 2));
        string? confirm = b.Has("confirm") ? b.Text("confirm") : null;
        string? confirmRead = b.Has("confirm_read") ? b.Text("confirm_read") : null;
        var confirmOk = Maybe(b.Numbers("confirm_ok", 2));
        var minus = Maybe(b.Numbers("minus", 2));
        string? room = b.Has("room") ? b.Text("room") : null;
        if (kind == BuyKind.Slide && (plus is null || minus is null || room is null))
            throw new GameDataException($"{b.Where}: kind = \"slide\" 에는 plus · minus · room 이 다 있어야 해요.");
        if (kind == BuyKind.Buy && plus is null) throw new GameDataException($"{b.Where}: kind = \"buy\" 에는 plus(수량 「+」 자리)가 있어야 해요.");
        if (kind == BuyKind.Donate && (confirm is null || confirmRead is null || confirmOk is null))
            throw new GameDataException($"{b.Where}: kind = \"donate\" 에는 confirm · confirm_read · confirm_ok 가 다 있어야 해요.");
        return new HomeworkBuy(kind, b.Text("screen"), b.Text("dialog"), b.Text("read"), plus, Point(b.NeedNumbers("button", 2)),
            confirm, confirmRead, confirmOk, b.Flag("verified")) { Trial = b.Flag("trial"), Minus = minus, Room = room };
    }

    private static int[] Prices(TomlNode node)
    {
        var prices = node.NumberList("prices");
        if (prices.Any(p => p < 0)) throw new GameDataException($"{node.Where} 의 prices 에 0 보다 작은 값이 있어요.");
        return prices;
    }

    private static void Unique(IEnumerable<string> ids, string what)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
            if (!seen.Add(id)) throw new GameDataException($"{FileName} 에 {what} '{id}' 가 두 번 있어요.");
    }
}
