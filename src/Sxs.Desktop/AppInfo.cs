using System.Reflection;

namespace Sxs.Desktop;

internal static class AppInfo
{
    public const string RepoUrl = "https://github.com/nabomhalang/sxs-helper";

    /// <summary>빌드할 때 박힌 버전 (예: 0.10.0). 개발 빌드는 0.0.0-dev.</summary>
    public static string Version { get; } = ReadVersion();

    /// <summary>…/소드 x 스태프 도우미.app (앱으로 묶여 있을 때만 · 개발 빌드 · 리눅스는 null).</summary>
    public static string? BundlePath { get; } = ReadBundle();

    /// <summary>같이 든 맥 일꾼 (Swift: 글자 읽기 · 채팅). 묶음 안 Contents/MacOS.</summary>
    public static string HelperFile { get; } = Path.Combine(AppContext.BaseDirectory, "sxs-mac-helper");

    /// <summary>화면 자료 폴더: 묶음 안 Contents/Resources/data, 아니면 실행 파일 옆 data.</summary>
    public static string DataDir
    {
        get
        {
            string resources = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "data"));
            bool overridden = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Sxs.Core.GameFiles.DataVariable));
            return !overridden && BundlePath is not null && Directory.Exists(resources) ? resources : Sxs.Core.GameFiles.DefaultDir;
        }
    }

    private static string? ReadBundle()
    {
        var macos = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        return macos.Name == "MacOS" && macos.Parent is { Name: "Contents", Parent: { } app } && app.Extension == ".app" ? app.FullName : null;
    }

    private static string ReadVersion()
    {
        var text = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var plus = text.IndexOf('+');          // 0.0.1+커밋 → 0.0.1
        return plus < 0 ? text : text[..plus];
    }
}
