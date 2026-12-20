using Sxs.Core.Calc;
using Sxs.Core.Homework;

namespace Sxs.Core.Accounts;

/// <summary>
/// 등록해 둔 게임 계정 하나 (settings.json 의 accounts). 계정마다 서버가 열린 날 · 과금 단계 · 고른 던전이 달라서 그 설정을 계정별로 둔다.
/// **지금 쓰는 계정의 설정은 <see cref="AppSettings"/> 맨 위 칸(dungeon · homework · calc)이 진짜**이고, 여기의 세 칸은 쉬고 있는 계정의 것만 든다
/// (계정을 바꿀 때 서로 옮겨 담는다 — <see cref="AccountBook.Switch"/>). 그래서 계정을 모르는 옛 판이 이 파일을 읽어도 지금 계정으로 그대로 돈다.
/// </summary>
public sealed record Account
{
    /// <summary>폴더 이름으로도 쓰는 짧은 글자 (영어 소문자 · 숫자). 첫 계정은 <see cref="AccountBook.FirstId"/>.</summary>
    public string Id { get; init; } = "";

    /// <summary>사람이 붙인 이름 (「본캐」 · 「부캐」).</summary>
    public string Name { get; init; } = "";

    public DungeonSettings? Dungeon { get; init; }

    public HomeworkSettings? Homework { get; init; }

    public CalcSettings? Calc { get; init; }
}

/// <summary>계정을 더하거나 고친 결과. <see cref="Problem"/> 이 비어 있지 않으면 아무것도 안 바뀐 것 (그 까닭).</summary>
public sealed record AccountChange(AppSettings Settings, string Id, string Problem)
{
    public bool Ok => Problem.Length == 0;
}

/// <summary>
/// 계정 목록 다루기: 더하기 · 바꾸기 · 이름 · 지우기. 값은 다 새로 만들어 돌려준다 (파일은 안 건드린다 — 파일은 <see cref="AccountFiles"/>).
/// </summary>
public static class AccountBook
{
    /// <summary>첫 계정의 id. 이 계정의 기록 파일은 옛 판과 같은 자리(자료 폴더 바로 아래)에 둔다.</summary>
    public const string FirstId = "main";

    /// <summary>계정을 한 번도 안 만든 사람의 계정 이름.</summary>
    public const string FirstName = "기본 계정";

    public const int MaxAccounts = 8;

    public const int MaxName = 16;

    /// <summary>id 로 써도 되는 글자인가 (폴더 이름이 되므로 좁게 — 영어 소문자 · 숫자 1 ~ 16자).</summary>
    public static bool ValidId(string? id) => id is { Length: >= 1 and <= 16 } && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9');

    /// <summary>
    /// 읽은 설정을 쓸 수 있는 꼴로: 계정이 하나도 없으면(옛 파일) 지금 설정이 「기본 계정」 이 된다.
    /// id 가 이상하거나 겹치는 줄은 버리고, 이름이 빈 줄은 「계정 n」, 지금 계정이 목록에 없으면 첫 계정. 지금 계정 줄의 세 칸은 비운다 (맨 위 칸이 진짜).
    /// </summary>
    public static AppSettings Normalize(AppSettings s)
    {
        var list = new List<Account>();
        foreach (var a in s.Accounts ?? [])
        {
            if (a is null || !ValidId(a.Id) || list.Any(x => x.Id == a.Id)) continue;
            string name = Clean(a.Name);
            list.Add(a with { Name = name.Length > 0 ? name : $"계정 {list.Count + 1}" });
        }
        if (list.Count == 0) list.Add(new Account { Id = FirstId, Name = FirstName });
        string now = list.Any(a => a.Id == s.AccountId) ? s.AccountId! : list[0].Id;
        for (int i = 0; i < list.Count; i++)
            if (list[i].Id == now && (list[i].Dungeon is not null || list[i].Homework is not null || list[i].Calc is not null))
                list[i] = list[i] with { Dungeon = null, Homework = null, Calc = null };
        bool same = s.AccountId == now && s.Accounts is { } old && old.Count == list.Count && old.Zip(list).All(p => ReferenceEquals(p.First, p.Second) || p.First == p.Second);
        return same ? s : s with { Accounts = list, AccountId = now };
    }

    public static IReadOnlyList<Account> All(AppSettings s) => Normalize(s).Accounts!;

    /// <summary>지금 쓰는 계정.</summary>
    public static Account Current(AppSettings s)
    {
        s = Normalize(s);
        return s.Accounts!.First(a => a.Id == s.AccountId);
    }

    /// <summary>계정이 둘 이상인가 (하나뿐이면 창은 계정 이름을 굳이 보이지 않는다).</summary>
    public static bool Many(AppSettings s) => All(s).Count > 1;

    /// <summary>그 계정의 설정 (지금 계정이면 맨 위 칸 · 쉬는 계정이면 담아 둔 것 · 없으면 기본값). 모르는 id 면 null.</summary>
    public static (DungeonSettings Dungeon, HomeworkSettings Homework, CalcSettings Calc)? Of(AppSettings s, string id)
    {
        s = Normalize(s);
        if (s.Accounts!.FirstOrDefault(a => a.Id == id) is not { } a) return null;
        return a.Id == s.AccountId
            ? (s.Dungeon, s.Homework, s.Calc)
            : (a.Dungeon ?? new DungeonSettings(), a.Homework ?? new HomeworkSettings(), a.Calc ?? new CalcSettings());
    }

    /// <summary>
    /// 계정 바꾸기: 지금 설정(던전 · 숙제 · 계산기)을 지금 계정 줄에 담아 두고, 고른 계정의 것을 맨 위 칸으로 꺼낸다.
    /// 「모르는 화면 모으기」 는 계정이 아니라 이 PC 의 설정이라 그대로 따라온다. 모르는 id · 이미 그 계정이면 그대로.
    /// </summary>
    public static AppSettings Switch(AppSettings s, string id)
    {
        s = Normalize(s);
        if (id == s.AccountId || s.Accounts!.FirstOrDefault(a => a.Id == id) is not { } to) return s;
        var list = s.Accounts!.Select(a =>
            a.Id == s.AccountId ? a with { Dungeon = s.Dungeon, Homework = s.Homework, Calc = s.Calc }
            : a.Id == id ? a with { Dungeon = null, Homework = null, Calc = null }
            : a).ToList();
        return s with
        {
            Accounts = list,
            AccountId = id,
            Dungeon = (to.Dungeon ?? new DungeonSettings()) with { CollectUnknown = s.Dungeon.CollectUnknown },
            Homework = to.Homework ?? new HomeworkSettings(),
            Calc = to.Calc ?? new CalcSettings(),
        };
    }

    /// <summary>
    /// 새 계정을 목록 끝에 더한다 (바꾸지는 않는다). 이름을 안 주면 「계정 n」.
    /// 던전에서 고른 것(쉬기 · 따봉 같은 버릇)은 지금 계정 것을 베끼고, 숙제 · 계산기는 처음 값에서 시작한다.
    /// </summary>
    public static AccountChange Add(AppSettings s, string? name = null)
    {
        s = Normalize(s);
        var list = s.Accounts!;
        if (list.Count >= MaxAccounts) return new AccountChange(s, "", $"계정은 {MaxAccounts}개까지 둘 수 있어요");
        string given = Clean(name);
        if (given.Length == 0)
            for (int n = list.Count + 1; ; n++)
                if (!Taken(list, given = $"계정 {n}", "")) break;
        if (NameProblem(s, given, "") is { Length: > 0 } problem) return new AccountChange(s, "", problem);
        string id = "";
        for (int n = 2; ; n++)
            if (list.All(a => a.Id != (id = $"a{n}"))) break;
        var added = new Account { Id = id, Name = given, Dungeon = s.Dungeon, Homework = new HomeworkSettings(), Calc = new CalcSettings { Tab = s.Calc.Tab } };
        return new AccountChange(s with { Accounts = [.. list, added] }, id, "");
    }

    /// <summary>이름 바꾸기. 비었거나 · 다른 계정과 같거나 · 너무 길면 안 바꾼다.</summary>
    public static AccountChange Rename(AppSettings s, string id, string? name)
    {
        s = Normalize(s);
        if (s.Accounts!.All(a => a.Id != id)) return new AccountChange(s, id, "그 계정을 찾지 못했어요");
        string given = Clean(name, cut: false);
        if (NameProblem(s, given, id) is { Length: > 0 } problem) return new AccountChange(s, id, problem);
        return new AccountChange(s with { Accounts = s.Accounts!.Select(a => a.Id == id ? a with { Name = given } : a).ToList() }, id, "");
    }

    /// <summary>그 이름을 못 쓰는 까닭 (쓸 수 있으면 빈 글). <paramref name="exceptId"/> = 이름을 바꾸는 계정 (자기 이름과 겹치는 것은 괜찮다).</summary>
    public static string NameProblem(AppSettings s, string? name, string exceptId)
    {
        string given = (name ?? "").Trim();
        if (given.Length == 0) return "이름을 적어 주세요";
        if (given.Length > MaxName) return $"이름은 {MaxName}자까지예요";
        return Taken(All(s), given, exceptId) ? "같은 이름의 계정이 있어요" : "";
    }

    /// <summary>
    /// 계정 지우기. 하나 남은 계정은 못 지운다. 지금 계정을 지우면 바로 앞 계정(없으면 뒤)으로 바꾼 뒤 지운다.
    /// 그 계정의 기록 파일은 부른 쪽이 지운다 (<see cref="AccountFiles.Forget"/>).
    /// </summary>
    public static AccountChange Remove(AppSettings s, string id)
    {
        s = Normalize(s);
        var list = s.Accounts!;
        int at = list.ToList().FindIndex(a => a.Id == id);
        if (at < 0) return new AccountChange(s, id, "그 계정을 찾지 못했어요");
        if (list.Count == 1) return new AccountChange(s, id, "계정이 하나뿐이라 지울 수 없어요");
        if (s.AccountId == id) s = Switch(s, list[at > 0 ? at - 1 : 1].Id);
        return new AccountChange(s with { Accounts = s.Accounts!.Where(a => a.Id != id).ToList() }, id, "");
    }

    private static bool Taken(IReadOnlyList<Account> list, string name, string exceptId) =>
        list.Any(a => a.Id != exceptId && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));

    private static string Clean(string? name, bool cut = true)
    {
        string s = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return cut && s.Length > MaxName ? s[..MaxName].TrimEnd() : s;
    }
}

/// <summary>
/// 계정마다 따로 두는 기록 파일: 오늘 한 숙제(homework-today.json) · 대신 산 장부(homework.jsonl).
/// 첫 계정은 옛 판과 같은 자리(자료 폴더 바로 아래), 그 밖의 계정은 accounts/&lt;id&gt;/ 아래.
/// </summary>
public static class AccountFiles
{
    public const string LedgerName = "homework.jsonl";

    public static string Dir(string root, string id) =>
        id == AccountBook.FirstId || !AccountBook.ValidId(id) ? root : Path.Combine(root, "accounts", id);

    public static string Today(string root, string id) => Path.Combine(Dir(root, id), HomeworkTodo.FileName);

    public static string Ledger(string root, string id) => Path.Combine(Dir(root, id), LedgerName);

    /// <summary>
    /// 그 계정의 기록 파일을 지운다 (계정을 지울 때 · 새 계정이 지운 계정의 id 를 물려받을 때 옛 장부를 잇지 않게).
    /// 첫 계정이면 두 파일만, 그 밖은 그 계정 폴더째. 못 지우면 false (창은 그대로 쓴다).
    /// </summary>
    public static bool Forget(string root, string id)
    {
        if (!AccountBook.ValidId(id)) return false;
        try
        {
            if (id == AccountBook.FirstId)
            {
                File.Delete(Today(root, id));
                File.Delete(Ledger(root, id));
            }
            else if (Directory.Exists(Dir(root, id))) Directory.Delete(Dir(root, id), recursive: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
