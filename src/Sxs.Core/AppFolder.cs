namespace Sxs.Core;

/// <summary>
/// 앱이 깔린 폴더. 앱은 이 폴더 안에서 켜지고, 앱이 띄운 프로그램은 그 자리를 이어받는다.
/// adb 서버는 앱이 꺼져도 남으므로, 그대로 두면 이 폴더를 계속 쥐고 있어 다시 깔기 · 업데이트가 막힌다 (12-23 블루스택).
/// </summary>
public static class AppFolder
{
    /// <summary>앱 폴더 안에 서 있으면 윈도우 폴더로 옮겨 선다. 다른 프로그램을 띄우기 전에 부른다.</summary>
    public static void StepOut()
    {
        if (Holds(Environment.CurrentDirectory, AppContext.BaseDirectory)) Environment.CurrentDirectory = Environment.SystemDirectory;
    }

    /// <summary>dir 가 앱 폴더(깔린 앱이면 Update.exe 가 있는 한 칸 위까지) 안인가.</summary>
    public static bool Holds(string dir, string appDir)
    {
        string app = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir));
        if (Path.GetDirectoryName(app) is { } up && File.Exists(Path.Combine(up, "Update.exe"))) app = up;
        return (Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)) + Path.DirectorySeparatorChar)
            .StartsWith(Path.TrimEndingDirectorySeparator(app) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
