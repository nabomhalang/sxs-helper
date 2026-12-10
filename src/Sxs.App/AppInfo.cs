using System.Reflection;

namespace Sxs.App;

internal static class AppInfo
{
    public const string Title = "소드 x 스태프 도우미";

    public const string RepoUrl = "https://github.com/nabomhalang/sxs-helper";

    /// <summary>
    /// 가장 새 릴리스에 붙은 파일들의 주소. GitHub API 가 답을 안 해 줄 때 여기서 새 버전을 찾는다.
    /// (API 는 같은 인터넷 주소에서 한 시간에 60번까지만 답해서, 여럿이 같이 쓰는 곳에서는 막힐 수 있다.)
    /// 여기에는 가장 새 버전의 묶음만 있어서 늘 전체 묶음을 받게 된다.
    /// </summary>
    public const string FeedUrl = RepoUrl + "/releases/latest/download";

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
