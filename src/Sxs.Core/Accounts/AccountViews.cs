using System.Globalization;
using Sxs.Core.Calc;
using Sxs.Core.Homework;

namespace Sxs.Core.Accounts;

/// <summary>계정 한 줄: 이름 · 아래의 작은 글(서버가 열린 날 · 며칠째 · 과금 단계) · 지금 쓰는 계정인가 · 메뉴가 아이콘만일 때 보일 첫 글자.</summary>
public sealed record AccountRow(string Id, string Name, string Sub, bool Current, string Initial);

/// <summary>설정 › 계정 · 왼쪽 메뉴의 계정 목록이 그릴 것.</summary>
/// <param name="Count">묶음 제목 옆의 글 (「2개」).</param>
/// <param name="Locked">매크로가 도는 중이라 바꾸기 · 더하기 · 지우기를 못 한다.</param>
/// <param name="Tier">지금 계정의 과금 단계 id (「직접」 이면 <see cref="HomeworkTable.CustomTier"/> · 숙제 표가 없으면 빈 글).</param>
public sealed record AccountsView(IReadOnlyList<AccountRow> Rows, string Count, bool Many, bool CanAdd, string AddTip, bool CanRemove, bool Locked, string Tier, string TierSub)
{
    public AccountRow Current => Rows.First(r => r.Current);
}

/// <summary>계정 화면의 글과 셈 (윈도우 · 맥 창이 같이 쓴다 — 창은 칸을 놓고 그리기만).</summary>
public static class AccountViews
{
    public const string Foot =
        "계정마다 따로 적어 둬요: 계산기(서버가 열린 날 · 레벨 · 별) · 일일 숙제(단계 · 횟수 · 오늘 한 것 · 대신 산 기록) · 던전에서 고른 것. " +
        "에뮬레이터 · 채팅 · 채집 지도 · 블랙리스트는 모든 계정이 같이 써요. 게임에서 계정을 바꾸면 여기서도 같은 계정으로 바꿔 주세요.";

    public const string AddSub = "키우는 계정마다 하나씩 등록해요";

    public const string LockTip = "매크로가 도는 동안에는 계정을 바꿀 수 없어요";

    public const string RemoveSub = "계산기 · 숙제에 적어 둔 것과 오늘 한 것 기록이 같이 지워져요";

    public const string RemoveAsk = "정말 지우기";

    /// <summary>「지우기」 를 누른 뒤 한 번 더 누르기를 기다리는 시간.</summary>
    public static readonly TimeSpan RemoveWait = TimeSpan.FromSeconds(6);

    public static AccountsView Build(AppSettings settings, HomeworkTable? table, DateOnly today, bool running)
    {
        var s = AccountBook.Normalize(settings);
        var rows = new List<AccountRow>();
        foreach (var a in s.Accounts!)
        {
            var (_, homework, calc) = AccountBook.Of(s, a.Id)!.Value;
            rows.Add(new AccountRow(a.Id, a.Name, Sub(calc, homework, table, today), a.Id == s.AccountId, Initial(a.Name)));
        }
        bool full = rows.Count >= AccountBook.MaxAccounts;
        string tier = table is null ? "" : HomeworkPlan.Normalize(table, s.Homework).Tier;
        string tierSub = tier == HomeworkTable.CustomTier ? "일일 숙제에서 횟수를 직접 골랐어요" : "일일 숙제의 단계와 같은 것이에요";
        return new AccountsView(rows, $"{rows.Count}개", rows.Count > 1, !running && !full,
            running ? LockTip : full ? $"계정은 {AccountBook.MaxAccounts}개까지 둘 수 있어요" : "", !running && rows.Count > 1, running, tier, tierSub);
    }

    /// <summary>「11/20 열림 · 31일째 · 소과금」. 열린 날을 안 적었거나 못 읽으면 단계만, 아직 안 열렸으면 며칠째는 뺀다.</summary>
    public static string Sub(CalcSettings calc, HomeworkSettings homework, HomeworkTable? table, DateOnly today)
    {
        var parts = new List<string>();
        if (CalcText.Date(calc.Open, today) is { } open)
        {
            parts.Add($"{open.Month}/{open.Day} 열림");
            int day = today.DayNumber - open.DayNumber + 1;
            if (day >= 1) parts.Add($"{day.ToString("#,0", CultureInfo.InvariantCulture)}일째");
        }
        else parts.Add("서버가 열린 날 없음");
        if (table is not null)
        {
            string tier = HomeworkPlan.Normalize(table, homework).Tier;
            parts.Add(table.Tier(tier)?.Name ?? "직접 고름");
        }
        return string.Join(" · ", parts);
    }

    /// <summary>이름의 첫 글자 (왼쪽 메뉴가 아이콘만일 때). 영어는 대문자로.</summary>
    public static string Initial(string name)
    {
        string s = name.Trim();
        return s.Length == 0 ? "?" : StringInfo.GetNextTextElement(s).ToUpperInvariant();
    }

    /// <summary>화면 제목 아래 글 앞에 붙일 계정 이름: 계정이 둘 이상일 때만 (하나뿐이면 빈 글).</summary>
    public static string Tag(AppSettings settings) => AccountBook.Many(settings) ? AccountBook.Current(settings).Name : "";

    /// <summary>제목 아래 글에 계정 이름을 붙인다 (「본캐 · 일일 던전」). 하나뿐이면 그대로.</summary>
    public static string Tagged(AppSettings settings, string sub) =>
        Tag(settings) is { Length: > 0 } tag ? (sub.Length > 0 ? $"{tag} · {sub}" : tag) : sub;
}
