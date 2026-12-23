using Sxs.Core.Vision;

namespace Sxs.Core.Screens;

/// <summary>화면 표의 한 줄 (자료의 화면 줄을 고른 던전에 맞춰 푼 것).</summary>
/// <param name="TapRef">이 그림을 찾은 자리만큼 Tap 을 세로로 옮긴다 (목록 카드). 없으면 빈 글자.</param>
/// <param name="Via">다른 던전 카드로 들어가는 줄이면 그 던전 id.</param>
public sealed record ScreenRow(
    string Name, IReadOnlyList<string> Need, string Do, Box? Tap, string TapRef, string Via,
    int After, bool Rest, bool Dawdle, Box? Decline, bool Partner, Box? Claim, string Say);

/// <summary>던전 화면 제목으로 알아보는 (던전, 난이도) 하나.</summary>
public sealed record Combo(string Dungeon, string DungeonName, int Order, string Difficulty, string DiffName, Box Tab, Picture Title)
{
    public string Shown => $"{DungeonName} · {DiffName}";

    /// <summary>글자만 맞춰 보는 제목이면 그 글자들.</summary>
    public TitleLetters? Letters { get; init; }
}

/// <summary>알아본 화면. Dy = 목록 카드가 원래 자리에서 세로로 밀린 양.</summary>
public readonly record struct Found(ScreenRow Row, int Dy);

public enum StepKind { Match, Tab, Prev, Next }

/// <summary>던전 화면에서 고른 곳까지 다음 한 걸음.</summary>
public sealed record Step(StepKind Kind, Box? Box, string Say);

/// <summary>
/// 고른 (던전, 난이도)의 화면 표: 찍은 화면이 어느 화면인지 고르고 (위에서부터 먼저 맞는 줄), 누를 칸을 준다.
/// PowerShell 판의 Import-Screens · Find-State · Get-TapBox · Find-Combo · Get-DungeonStep 을 그대로 옮긴 것.
/// </summary>
public sealed class ScreenTable
{
    /// <summary>기준 그림과의 평균 색 차이가 이 값 이하면 맞음.</summary>
    public const double Threshold = 6;

    /// <summary>화면 줄의 do 에 쓸 수 있는 말.</summary>
    public static readonly string[] Dos = ["must", "wait", "accept", "result", "ready_up", "lobby_vote", "dungeon", "locked", "wait_match", "claim"];

    public required DungeonDef Dungeon { get; init; }
    public required string DifficultyId { get; init; }

    /// <summary>기준 그림 이름 → 화면에서의 왼쪽 위 자리.</summary>
    public required IReadOnlyDictionary<string, (int X, int Y)> Pos { get; init; }

    /// <summary>기준 그림 이름 → 그림.</summary>
    public required IReadOnlyDictionary<string, Picture> Templates { get; init; }

    /// <summary>제자리 대신 세로로 훑어 찾는 그림 (목록 카드) → 훑는 높이 (y0 ~ y1).</summary>
    public required IReadOnlyDictionary<string, (int Y0, int Y1)> Scan { get; init; }

    public required (int Top, int Bottom) ListArea { get; init; }
    public required IReadOnlyList<ScreenRow> Rows { get; init; }

    /// <summary>모든 던전 · 모든 난이도 (다른 던전 화면에 있어도 어디인지 알아야 길을 찾는다).</summary>
    public required IReadOnlyList<Combo> Combos { get; init; }

    /// <summary>고른 (던전, 난이도).</summary>
    public required Combo Target { get; init; }

    public required (int X, int Y) TitleAt { get; init; }
    public required Box Prev { get; init; }
    public required Box Next { get; init; }

    internal static ScreenTable Build(GameData data, string dungeonId, string difficultyId, HashSet<string> options)
    {
        var common = data.Common;
        var mine = data.Dungeons.FirstOrDefault(d => d.Id == dungeonId)
            ?? throw new GameDataException($"'{dungeonId}' 라는 던전이 없어요 (있는 것: {string.Join(" · ", data.Dungeons.Select(d => d.Id))}).");
        var card = mine.Card ?? throw new GameDataException($"dungeons/{dungeonId}/dungeon.toml 에 [card] 가 없어요.");
        if (mine.Difficulties.All(d => d.Id != difficultyId))
            throw new GameDataException($"{mine.Name} 에는 '{difficultyId}' 라는 난이도가 없어요 (있는 것: {string.Join(" · ", mine.Difficulties.Select(d => d.Id))}).");

        // 다른 던전의 목록 카드: 고른 던전 카드가 안 보일 때 가까운 던전 카드로 들어가 화살표로 넘긴다 (order 가 가까운 것부터)
        var others = data.Dungeons.Where(d => d.Id != dungeonId && d.Card is not null)
            .OrderBy(d => Math.Abs(d.Order - mine.Order)).ThenBy(d => d.Order).ToList();

        // 기준 그림: 공통(ref/) + 고른 던전 카드 + 다른 던전 카드
        var pos = new Dictionary<string, (int X, int Y)>(StringComparer.Ordinal);
        var templates = new Dictionary<string, Picture>(StringComparer.Ordinal);
        var scan = new Dictionary<string, (int Y0, int Y1)>(StringComparer.Ordinal);
        void Add(string key, string path, string shown, int x, int y)
        {
            pos[key] = (x, y);
            templates[key] = data.Picture(path, shown);
            // 목록 카드는 목록이 밀려 있을 수 있어서 보이는 높이 안을 세로로 훑는다
            if (key.StartsWith("list_card", StringComparison.Ordinal)) scan[key] = (common.ListTop, common.ListBottom - templates[key].Height);
        }
        foreach (var (key, r) in common.Refs) Add(key, Path.Combine(data.Root, "ref", r.File), $"ref/{r.File}", r.X, r.Y);
        Add("list_card", Path.Combine(mine.Dir, "ref", card.File), $"dungeons/{mine.Id}/ref/{card.File}", card.X, card.Y);
        foreach (var o in others) Add("list_card_" + o.Id, Path.Combine(o.Dir, "ref", o.Card!.File), $"dungeons/{o.Id}/ref/{o.Card.File}", o.Card.X, o.Card.Y);

        // 던전 화면 제목: 모든 던전 · 모든 난이도
        var combos = new List<Combo>();
        foreach (var d in data.Dungeons)
            foreach (var df in d.Difficulties)
            {
                var title = data.Picture(Path.Combine(d.Dir, "ref", df.Title), $"dungeons/{d.Id}/ref/{df.Title}");
                combos.Add(new Combo(d.Id, d.Name, d.Order, df.Id, df.Name, df.Tab, title) { Letters = df.Letters ? new TitleLetters(title) : null });
            }

        // 화면: 던전 것 먼저, 그다음 공통. tap = "card_other" 인 줄은 다른 던전마다 한 줄씩으로 늘린다
        var rows = new List<ScreenRow>();
        foreach (var s in mine.Screens.Concat(common.Screens))
        {
            if (s.Opt.Length > 0 && !options.Contains(s.Opt)) continue;
            var vias = s.TapKind == TapKind.CardOther ? others.Select(o => (DungeonDef?)o) : [null];
            foreach (var via in vias)
            {
                var need = s.Need;
                var tap = s.Tap;
                string tapRef = "", viaId = "", viaName = "";
                if (via is not null)
                {
                    viaId = via.Id;
                    viaName = via.Name;
                    need = need.Select(n => n == "list_card_other" ? "list_card_" + viaId : n).ToList();
                    tap = via.Card!.Tap;
                    tapRef = "list_card_" + viaId;
                }
                else if (s.TapKind == TapKind.Card)
                {
                    tap = card.Tap;
                    tapRef = "list_card";
                }
                foreach (var n in need)
                    if (!pos.ContainsKey(n)) throw new GameDataException($"화면 '{s.Name}' 의 기준 그림 '{n}' 이 refs 에 없어요.");
                rows.Add(new ScreenRow(s.Name, need, s.Do, tap, tapRef, viaId, s.After, s.Rest, s.Dawdle, s.Decline, s.Partner, s.Claim,
                    s.Say.Replace("{dungeon}", mine.Name).Replace("{via}", viaName)));
            }
        }

        return new ScreenTable
        {
            Dungeon = mine,
            DifficultyId = difficultyId,
            Pos = pos,
            Templates = templates,
            Scan = scan,
            ListArea = (common.ListTop, common.ListBottom),
            Rows = rows,
            Combos = combos,
            Target = combos.First(c => c.Dungeon == dungeonId && c.Difficulty == difficultyId),
            TitleAt = (common.TitleX, common.TitleY),
            Prev = common.Prev,
            Next = common.Next,
        };
    }

    /// <summary>
    /// 표를 글로 적는다 (점검 · 시험용): 기준 그림 자리(P) · 목록 높이 · 던전 화면 자리 · 제목(COMBO) · 고른 곳 · 화면 줄(ROW) ·
    /// 던전 화면의 제목마다 다음 한 걸음(STEP · 맨 끝 줄은 모르는 제목).
    /// PowerShell 판에서 뽑은 표(tools/parity/dump-golden.ps1)와 글자까지 같은 꼴이라 그대로 맞춰 볼 수 있다.
    /// </summary>
    public IReadOnlyList<string> Describe()
    {
        static int Bit(bool flag) => flag ? 1 : 0;
        var lines = new List<string>();
        foreach (var key in Pos.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var (x, y) = Pos[key];
            string scan = Scan.TryGetValue(key, out var range) ? $"{range.Y0},{range.Y1}" : "";
            lines.Add($"P {key} {x},{y} {Templates[key].Width}x{Templates[key].Height} scan={scan}");
        }
        lines.Add($"LISTAREA {ListArea.Top},{ListArea.Bottom}");
        lines.Add($"DS title={TitleAt.X},{TitleAt.Y} prev={Prev} next={Next}");
        for (int i = 0; i < Combos.Count; i++)
        {
            var c = Combos[i];
            lines.Add($"COMBO {i} {c.Dungeon}:{c.Difficulty} order={c.Order} tab={c.Tab} size={c.Title.Width}x{c.Title.Height} name={c.Shown}");
        }
        lines.Add($"TARGET {Target.Dungeon}:{Target.Difficulty}");
        for (int i = 0; i < Rows.Count; i++)
        {
            var r = Rows[i];
            lines.Add($"ROW {i} | {r.Name} | need={string.Join(',', r.Need)} | do={r.Do} | tap={r.Tap} | tapref={r.TapRef} | via={r.Via} | after={r.After}"
                + $" | rest={Bit(r.Rest)} | dawdle={Bit(r.Dawdle)} | decline={r.Decline} | partner={Bit(r.Partner)} | claim={r.Claim} | say={r.Say}");
        }
        foreach (var now in Combos.Append(null))
        {
            var step = NextStep(now);
            string at = now is null ? "-" : $"{now.Dungeon}:{now.Difficulty}";
            lines.Add($"STEP {at} kind={step.Kind.ToString().ToLowerInvariant()} box={step.Box} say={step.Say}");
        }
        return lines;
    }

    /// <summary>
    /// 위에서부터 먼저 맞는 화면 하나 (need 의 기준 그림이 다 문턱 이하로 맞아야). 없으면 null.
    /// 목록 카드 그림은 제자리 대신 세로로 훑어 찾고, 찾은 자리가 원래 자리에서 밀린 양을 Dy 에 담는다.
    /// </summary>
    public Found? Find(Picture frame)
    {
        foreach (var row in Rows)
        {
            bool ok = true;
            int dy = 0;
            foreach (var n in row.Need)
            {
                var (x, y) = Pos[n];
                if (Scan.TryGetValue(n, out var range))
                {
                    int found = Matcher.FindY(frame, Templates[n], x, range.Y0, range.Y1, Threshold);
                    if (found < 0) { ok = false; break; }
                    if (n == row.TapRef) dy = found - y;
                }
                else if (Matcher.Diff(frame, Templates[n], x, y) > Threshold) { ok = false; break; }
            }
            if (ok) return new Found(row, dy);
        }
        return null;
    }

    /// <summary>
    /// 이 화면에서 누를 칸. 밀린 목록의 카드는 밀린 만큼 같이 옮기고, 목록이 보이는 높이 안으로 자른다
    /// (카드 이름 그림은 그 높이 안에서만 찾으니 자르고 나도 이름 높이만큼은 남는다).
    /// </summary>
    public Box? TapBox(Found found)
    {
        var row = found.Row;
        if (row.Tap is not { } box || row.TapRef.Length == 0 || found.Dy == 0) return row.Tap;
        return new Box(box.X0, Math.Max(box.Y0 + found.Dy, ListArea.Top), box.X1, Math.Min(box.Y1 + found.Dy, ListArea.Bottom));
    }

    /// <summary>
    /// 던전 화면의 제목 띠가 맞는 (던전, 난이도). 없으면 null. 띠째 맞는 것이 먼저고, 글자만 보는 제목은 그다음.
    /// 같은 던전의 난이도끼리는 두 글자만 달라 띠 차이가 작다 → 한계 안에 여럿이면 가장 가까운 것.
    /// </summary>
    public Combo? FindCombo(Picture frame)
    {
        Combo? best = null;
        double least = Threshold;
        foreach (var c in Combos)
        {
            double diff = Matcher.Diff(frame, c.Title, TitleAt.X, TitleAt.Y);
            if (diff > least || (best is not null && diff == least)) continue;
            (best, least) = (c, diff);
        }
        return best ?? Combos.FirstOrDefault(c => c.Letters is { } letters && letters.Worst(frame, TitleAt.X, TitleAt.Y) <= TitleLetters.Threshold);
    }

    public bool IsTarget(Combo? combo) => combo is not null && combo.Dungeon == Target.Dungeon && combo.Difficulty == Target.Difficulty;

    /// <summary>고른 난이도 탭을 누르는 한 걸음.</summary>
    public Step TabStep => new(StepKind.Tab, Target.Tab, $"「{Target.DiffName}」 탭");

    /// <summary>
    /// 지금 제목 → 고른 곳까지 다음 한 걸음.
    /// 고른 곳이면 매칭 · 같은 던전이면 고른 난이도 탭 · 다른 던전이면 화살표 (order 가 더 크면 왼쪽, 아니면 오른쪽) ·
    /// 모르는 제목(새 던전일 수 있음)이면 오른쪽 화살표.
    /// </summary>
    public Step NextStep(Combo? now)
    {
        if (IsTarget(now)) return new Step(StepKind.Match, null, "매칭");
        if (now is not null && now.Dungeon == Target.Dungeon) return TabStep;
        if (now is not null && now.Order > Target.Order) return new Step(StepKind.Prev, Prev, "왼쪽 화살표");
        return new Step(StepKind.Next, Next, "오른쪽 화살표");
    }
}
