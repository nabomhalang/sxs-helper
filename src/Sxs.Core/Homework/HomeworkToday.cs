using System.Text.Json;

namespace Sxs.Core.Homework;

/// <summary>오늘 한 숙제 체크 하나.</summary>
/// <param name="Id">숙제 id (루나 숙제 · 루나 안 드는 숙제).</param>
/// <param name="At">체크한 시각.</param>
/// <param name="UpTo">그날 몇 번째까지 했나 (체크할 때의 횟수). 그 뒤 횟수를 올리면 다시 할 숙제로 보인다 · 루나 안 드는 숙제는 1.</param>
/// <param name="Auto">대신 사기가 체크했다 (아니면 사람이 눌렀다).</param>
public sealed record HomeworkTick(string Id, DateTime At, int UpTo, bool Auto);

/// <summary>그 게임 날짜(매일 reset_hour 에 바뀜)에 한 숙제. 자료 폴더 homework-today.json — 설정(settings.json)과 따로 둔다.</summary>
public sealed record HomeworkToday(DateOnly Day, IReadOnlyList<HomeworkTick> Ticks)
{
    public HomeworkTick? Tick(string id) => Ticks.FirstOrDefault(t => t.Id == id);
}

/// <summary>숙제 한 줄의 할 일 모습.</summary>
/// <param name="Target">오늘 할 것: 루나 숙제 = 고른 횟수 · 루나 안 드는 숙제 = 1 · 안 하는 줄(횟수 0 · 길드 없음) = 0.</param>
public readonly record struct TodoState(int Target, HomeworkTick? Tick)
{
    /// <summary>오늘 할 숙제인가 (체크할 수 있고 진행에 셈).</summary>
    public bool IsTodo => Target > 0;

    /// <summary>오늘 고른 횟수까지 했다.</summary>
    public bool Done => Target > 0 && Tick is { } t && t.UpTo >= Target;
}

/// <param name="Done">한 숙제 수 · Total = 오늘 할 숙제 수.</param>
/// <param name="LeftLuna">아직 안 한 루나 숙제에 남은 루나 (몇 번째까지 한 것은 빼고).</param>
public sealed record TodoProgress(int Done, int Total, int LeftLuna)
{
    public bool AllDone => Total > 0 && Done == Total;
}

/// <summary>
/// 일일 숙제 할 일 목록: 숙제마다 오늘 했나 (사람이 체크 · 대신 사기가 끝까지 산 숙제는 저절로). 매일 reset_hour 에 비워진다.
/// 체크는 「그 횟수까지」 — 체크한 뒤 횟수를 올리면 다시 안 한 숙제로 보이고 대신 사기도 다시 산다.
/// </summary>
public static class HomeworkTodo
{
    public const string FileName = "homework-today.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>지금 게임 날짜의 기록: 저장된 것이 다른 날이면 빈 것.</summary>
    public static HomeworkToday For(HomeworkToday? saved, DateTime now, int resetHour)
    {
        var day = Ledger.GameDay(now, resetHour);
        return saved is not null && saved.Day == day ? saved : new HomeworkToday(day, []);
    }

    /// <summary>오늘 할 것 (<see cref="TodoState.Target"/>). 표에 없는 id 면 0.</summary>
    public static int Target(HomeworkTable table, HomeworkSettings settings, string id)
    {
        var s = HomeworkPlan.Normalize(table, settings);
        if (table.Item(id) is { } item) return HomeworkPlan.IsOn(item, s) ? s.Counts![id] : 0;
        if (table.FreeItem(id) is { } free) return !free.Guild || s.Guild ? 1 : 0;
        return 0;
    }

    public static TodoState State(HomeworkTable table, HomeworkSettings settings, HomeworkToday today, string id) =>
        new(Target(table, settings, id), today.Tick(id));

    /// <summary>사람이 체크 · 풀기. 오늘 할 숙제가 아니면(횟수 0 · 길드 없음) 그대로.</summary>
    public static HomeworkToday Set(HomeworkTable table, HomeworkSettings settings, HomeworkToday today, string id, bool done, DateTime at)
    {
        int target = Target(table, settings, id);
        if (target <= 0) return today;
        var rest = today.Ticks.Where(t => t.Id != id);
        return today with { Ticks = done ? [.. rest, new HomeworkTick(id, at, target, Auto: false)] : [.. rest] };
    }

    /// <summary>
    /// 대신 사기가 끝났을 때: 고른 횟수까지 한 숙제(Done · Already)만 체크한다 (그 요청의 횟수까지 · 대신 한 것으로).
    /// 건너뜀 · 멈춤 · 열어 보기만은 그대로 둔다. 이미 그보다 높게 체크돼 있으면 그대로.
    /// </summary>
    public static HomeworkToday FromOutcome(HomeworkToday today, BuyOutcome outcome, IReadOnlyList<BuyRequest> requests, DateTime at)
    {
        var ticks = today.Ticks.ToList();
        foreach (var item in outcome.Items)
        {
            if (item.State is not (ItemState.Done or ItemState.Already)) continue;
            if (requests.FirstOrDefault(r => r.Item == item.Item) is not { Want: > 0 } request) continue;
            int i = ticks.FindIndex(t => t.Id == item.Item);
            if (i >= 0 && ticks[i].UpTo >= request.Want) continue;
            var tick = new HomeworkTick(item.Item, at, request.Want, Auto: true);
            if (i >= 0) ticks[i] = tick;
            else ticks.Add(tick);
        }
        return today with { Ticks = ticks };
    }

    /// <summary>오늘 할 숙제 중 한 것 · 남은 루나.</summary>
    public static TodoProgress Progress(HomeworkTable table, HomeworkSettings settings, HomeworkToday today)
    {
        var s = HomeworkPlan.Normalize(table, settings);
        int done = 0, total = 0, left = 0;
        foreach (var item in table.Paid)
        {
            var state = State(table, s, today, item.Id);
            if (!state.IsTodo) continue;
            total++;
            if (state.Done) done++;
            string? option = s.Options!.GetValueOrDefault(item.Id);
            left += HomeworkPlan.Cost(item, option, state.Target) - HomeworkPlan.Cost(item, option, Math.Min(state.Tick?.UpTo ?? 0, state.Target));
        }
        foreach (var free in table.Free)
        {
            var state = State(table, s, today, free.Id);
            if (!state.IsTodo) continue;
            total++;
            if (state.Done) done++;
        }
        return new TodoProgress(done, total, left);
    }

    /// <summary>줄 설명 자리에 보일 말: 「했어요 · 16:20」 · 「대신 샀어요 · 16:20」 · 횟수를 올려서 덜 한 것은 「3번째까지 했어요 · 16:20」. 체크가 없으면 빈칸.</summary>
    public static string Text(TodoState state)
    {
        if (state.Tick is not { } t || !state.IsTodo) return "";
        string what = t.Auto ? "대신 샀어요" : "했어요";
        string upTo = state.Done ? "" : $"{t.UpTo}번째까지 ";
        return $"{upTo}{what} · {t.At:HH:mm}";
    }

    /// <summary>읽기. 없거나 깨졌거나 다른 날이면 지금 게임 날짜의 빈 기록 (이 파일은 하루치 체크라 잃어도 다시 누르면 된다).</summary>
    public static HomeworkToday Load(string path, DateTime now, int resetHour)
    {
        HomeworkToday? saved = null;
        try
        {
            if (File.Exists(path))
            {
                saved = JsonSerializer.Deserialize<HomeworkToday>(File.ReadAllText(path), Json);
                if (saved?.Ticks is null || saved.Ticks.Any(t => t is null || string.IsNullOrEmpty(t.Id))) saved = null;
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            saved = null;
        }
        return For(saved, now, resetHour);
    }

    /// <summary>임시 파일에 다 쓴 뒤 바꿔 끼운다.</summary>
    public static void Save(string path, HomeworkToday today)
    {
        if (Path.GetDirectoryName(path) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(today, Json));
        File.Move(temp, path, overwrite: true);
    }
}
