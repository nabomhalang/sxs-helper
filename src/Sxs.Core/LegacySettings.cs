using System.Globalization;
using System.Text.Json;

namespace Sxs.Core;

/// <summary>옛 판 설정을 읽은 결과: 새 판 던전 설정 + 그대로 둔 것 · 못 가져온 것의 까닭 (한 줄씩).</summary>
public sealed record LegacyImport(DungeonSettings Dungeon, IReadOnlyList<string> Notes);

/// <summary>
/// PowerShell 판 창(gui.ps1)이 적은 <c>gui-settings.json</c> 을 새 판 던전 설정으로 옮긴다.
/// 옛 판 꼴: <c>{"emulator":"ld","dungeon":"haesingung","difficulty":"hard","partner":true,"breaks":true,"thumbs":true,"claim":false,"hours":2,"cycles":-1,"custom":"50", …}</c>
/// (cycles -1 = 「직접」 → custom · collect = 화면 지도의 「모르는 화면 모으기」). 일일 숙제 칸은 여기서 안 읽는다.
/// 모르는 값 · 새 판 자료에 없는 던전은 지금 값 그대로 두고 까닭을 남긴다.
/// </summary>
public static class LegacySettings
{
    public const string FileName = "gui-settings.json";

    /// <param name="known">(던전 id, 난이도 id) 가 새 판 화면 자료에 있나.</param>
    /// <exception cref="JsonException">JSON 이 아니거나 맨 바깥이 { } 가 아닐 때.</exception>
    public static LegacyImport Read(string json, DungeonSettings current, Func<string, string, bool> known)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException("옛 설정 파일의 맨 바깥이 { } 가 아니에요");

        var d = current;
        var notes = new List<string>();

        if (Text(root, "emulator") is { Length: > 0 } emulator && !string.Equals(emulator, "ld", StringComparison.OrdinalIgnoreCase))
            notes.Add(emulator.ToLowerInvariant() switch
            {
                "mumu" => "옛 판은 MuMu 플레이어였어요 — 새 판은 아직 LD플레이어만 돼요",
                "bluestacks" => "옛 판은 블루스택이었어요 — 새 판은 아직 LD플레이어만 돼요",
                _ => "옛 판 에뮬레이터를 몰라서 LD플레이어로 둬요",
            });

        string? dungeon = Text(root, "dungeon"), difficulty = Text(root, "difficulty");
        if (dungeon is { Length: > 0 } || difficulty is { Length: > 0 })
        {
            string wantDungeon = dungeon is { Length: > 0 } ? dungeon : d.DungeonId;
            string wantDifficulty = difficulty is { Length: > 0 } ? difficulty : d.DifficultyId;
            if (known(wantDungeon, wantDifficulty)) d = d with { DungeonId = wantDungeon, DifficultyId = wantDifficulty };
            else notes.Add($"옛 판 던전({wantDungeon} · {wantDifficulty})이 새 판 자료에 없어서 던전은 그대로 둬요");
        }

        if (Flag(root, "partner") is { } partner) d = d with { Partner = partner };
        if (Flag(root, "breaks") is { } breaks) d = d with { Breaks = breaks };
        if (Flag(root, "thumbs") is { } thumbs) d = d with { Thumbs = thumbs };
        if (Flag(root, "claim") is { } claim) d = d with { ClaimReward = claim };
        if (Flag(root, "collect") is { } collect)       // 화면 지도 → 모르는 화면 모으기 (새 판은 처음에 꺼 둔다 → 켜지면 알린다)
        {
            if (collect && !d.CollectUnknown) notes.Add("옛 판에서 「모르는 화면 모으기」 가 켜져 있어서 켰어요 (화면 지도에서 끌 수 있어요)");
            d = d with { CollectUnknown = collect };
        }

        if (Number(root, "hours") is { } hours)
        {
            if (DungeonSettings.HourPresets.Contains(hours)) d = d with { MaxHours = hours };
            else notes.Add($"옛 판 시간 제한({hours}시간)은 새 판에 없는 값이라 그대로 둬요");
        }

        if (Number(root, "cycles") is { } cycles)
        {
            if (cycles == -1)
            {
                // 「직접」: 옛 판처럼 custom 칸의 수 (1 ~ 9999)
                if (Number(root, "custom") is { } custom && custom is >= 1 and <= DungeonSettings.MaxCustomCycles) d = d with { MaxCycles = custom };
                else notes.Add("옛 판 바퀴 제한(직접)의 수를 읽지 못해서 그대로 둬요");
            }
            else if (cycles is >= 0 and <= DungeonSettings.MaxCustomCycles) d = d with { MaxCycles = cycles };
            else notes.Add($"옛 판 바퀴 제한({cycles})을 몰라서 그대로 둬요");
        }

        return new LegacyImport(d, notes);
    }

    private static JsonElement? Get(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) ? value : null;

    private static string? Text(JsonElement root, string name) =>
        Get(root, name) is { ValueKind: JsonValueKind.String } v ? (v.GetString() ?? "").Trim() : null;

    /// <summary>true · false · "True" · "false" (PowerShell 이 글자로 적었어도).</summary>
    private static bool? Flag(JsonElement root, string name) => Get(root, name) switch
    {
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.False } => false,
        { ValueKind: JsonValueKind.String } v when bool.TryParse(v.GetString(), out var b) => b,
        _ => null,
    };

    /// <summary>정수 · 정수를 적은 글자 ("50").</summary>
    private static int? Number(JsonElement root, string name) => Get(root, name) switch
    {
        { ValueKind: JsonValueKind.Number } v when v.TryGetInt32(out var n) => n,
        { ValueKind: JsonValueKind.String } v when int.TryParse(v.GetString()?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) => n,
        _ => null,
    };
}
