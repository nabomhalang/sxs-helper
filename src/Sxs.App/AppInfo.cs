using System.Reflection;

namespace Sxs.App;

internal static class AppInfo
{
    public const string Title = "소드 x 스태프 도우미";

    /// <summary>새 버전을 찾아보는 곳 (GitHub Releases).</summary>
    public const string RepoUrl = "https://github.com/nabomhalang/sxs-helper";

    /// <summary>업데이트를 찾아볼 곳을 바꿀 때 쓰는 환경 변수 (시험용 · 폴더 경로나 주소).</summary>
    public const string FeedVariable = "SXS_UPDATE_FEED";

    /// <summary>빌드할 때 박힌 버전 (예: 0.0.1). 개발 빌드는 0.0.0-dev.</summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var text = typeof(AppInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var plus = text.IndexOf('+');          // 0.0.1+커밋 → 0.0.1
        return plus < 0 ? text : text[..plus];
    }
}
