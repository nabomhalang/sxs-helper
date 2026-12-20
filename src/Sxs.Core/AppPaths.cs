namespace Sxs.Core;

/// <summary>
/// 쓰는 사람 자료(설정 등)를 두는 곳.
/// 설치 폴더(%LocalAppData%\SxsHelper)는 업데이트 때 통째로 바뀌므로 거기에 두지 않는다.
/// </summary>
public static class AppPaths
{
    /// <summary>설치 묶음 이름. 설치 폴더 · 자료 폴더 이름에 같이 쓴다.</summary>
    public const string AppId = "SxsHelper";

    /// <summary>자료 폴더를 다른 곳으로 돌릴 때 쓰는 환경 변수 (시험용).</summary>
    public const string DataDirVariable = "SXS_DATA_DIR";

    /// <summary>자료 폴더. 기본은 %AppData%\SxsHelper · 맥은 ~/Library/Application Support/SxsHelper (프로그램을 지워도 남는다).</summary>
    public static string DataRoot
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable(DataDirVariable);
            if (!string.IsNullOrWhiteSpace(overridden)) return Path.GetFullPath(overridden);
            // 맥: ~/Library/Application Support/SxsHelper (맥 채팅 도우미 mac-chat.json 도 같은 곳)
            if (OperatingSystem.IsMacOS())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", AppId);
            var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(roaming, AppId);
        }
    }

    public static string SettingsFile => Path.Combine(DataRoot, "settings.json");

    /// <summary>블랙리스트 · 최근 만난 사람 장부 (다른 사람 닉네임 · 이름 그림이 든다 — 이 PC 에만).</summary>
    public static string PeopleDir => Path.Combine(DataRoot, "people");

    /// <summary>모르는 화면을 모아 두는 곳 (찍은 화면 그대로 — 다른 사람 닉네임이 찍힐 수 있다 · 이 PC 에만).</summary>
    public static string UnknownDir => Path.Combine(DataRoot, "captures", "unknown");

    /// <summary>자동 채집이 헷갈린 장면 (찍은 화면 그대로 — 다른 사람 닉네임 · 채팅이 찍힐 수 있다 · 이 PC 에만 · 가장 새것 몇십 장만).</summary>
    public static string GatherShotsDir => Path.Combine(DataRoot, "captures", "gather");

    /// <summary>채집 지도 자료 (사이트에서 받아 둔 것 · 지워도 다시 받는다).</summary>
    public static string GatherDir => Path.Combine(DataRoot, "gather");

    /// <summary>일일 숙제를 대신 산 장부 (누르기 직전 · 다시 열어 본 횟수 — 같은 날 두 번 사지 않게 · 이 PC 에만).</summary>
    public static string HomeworkLedger => Path.Combine(DataRoot, Accounts.AccountFiles.LedgerName);

    /// <summary>그 계정의 대신 산 장부 (계정마다 따로 — 한 계정에서 샀다고 다른 계정에서 못 사면 안 되므로 · 첫 계정은 위와 같은 파일).</summary>
    public static string HomeworkLedgerOf(string? accountId) => Accounts.AccountFiles.Ledger(DataRoot, accountId ?? Accounts.AccountBook.FirstId);
}
