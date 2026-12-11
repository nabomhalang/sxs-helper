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

    /// <summary>자료 폴더. 기본은 %AppData%\SxsHelper (프로그램을 지워도 남는다).</summary>
    public static string DataRoot
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable(DataDirVariable);
            if (!string.IsNullOrWhiteSpace(overridden)) return Path.GetFullPath(overridden);
            var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(roaming, AppId);
        }
    }

    public static string SettingsFile => Path.Combine(DataRoot, "settings.json");

    /// <summary>블랙리스트 · 최근 만난 사람 장부 (다른 사람 닉네임 · 이름 그림이 든다 — 이 PC 에만).</summary>
    public static string PeopleDir => Path.Combine(DataRoot, "people");
}
