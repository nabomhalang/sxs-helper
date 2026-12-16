using System.Globalization;
using System.Text.RegularExpressions;

namespace Sxs.Core.Maps;

/// <summary>앱 안에서 누른 링크를 어디서 열까.</summary>
public enum MapLink
{
    /// <summary>앱 안에서 그대로 (지도 사이트의 글).</summary>
    Stay,

    /// <summary>쓰던 브라우저에서 (다른 사이트 · 로그인).</summary>
    Browser,

    /// <summary>열지 않는다 (웹 주소가 아닌 것).</summary>
    Block,
}

/// <summary>
/// 채집 지도: Purrwikimania 의 「Gathering map」 을 **그 사이트 그대로** 보여 준다.
/// 자료를 베껴 담지 않는다 — 늘 사이트에서 바로 가져오고, 어디 지도인지 창에 적고, 원래 쪽으로 가는 단추를 둔다.
/// </summary>
public static partial class GatherMap
{
    public const string SiteName = "Purrwikimania";
    public const string Domain = "purrwikimania.com";

    /// <summary>사이트의 첫 왕국 (Verdantglade). 사이트가 주소에 적는 번호 그대로.</summary>
    public const int FirstKingdom = 11;

    /// <summary>불러온 뒤 위쪽 소개글을 지나 지도 자리로 굴린다 (그 자리가 없으면 아무 일도 없다).</summary>
    public const string ScrollToMap = "(function(){var m=document.getElementById('gm_app');if(m){m.scrollIntoView();return 'map';}return 'none';})()";

    /// <summary>지도 주소. 마지막에 보던 왕국부터 · 정제 재료(refined)도 같이.</summary>
    public static Uri Page(int? kingdom) => new($"https://www.{Domain}/gathering-map#map={(kingdom is > 0 and < 1000 ? kingdom : FirstKingdom)}&show=refined");

    /// <summary>지금 지도 쪽을 보고 있나 (사이트 안의 다른 글로 넘어가지 않았나).</summary>
    public static bool IsMap(Uri? at) => at is not null && OnSite(at) && at.AbsolutePath.TrimEnd('/').EndsWith("/gathering-map", StringComparison.Ordinal);

    /// <summary>주소에 적힌 왕국 번호 (지도 쪽이 아니거나 안 적혀 있으면 null).</summary>
    public static int? Kingdom(Uri? at) =>
        IsMap(at) && KingdomPattern().Match(at!.Fragment) is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    public static MapLink Decide(Uri? to) =>
        to is null || !to.IsAbsoluteUri ? MapLink.Block
        : OnSite(to) || to.AbsoluteUri == "about:blank" ? MapLink.Stay
        : to.Scheme is "https" or "http" ? MapLink.Browser
        : MapLink.Block;

    private static bool OnSite(Uri at) =>
        at.IsAbsoluteUri && at.Scheme == Uri.UriSchemeHttps && at.IsDefaultPort
        && (at.Host == Domain || at.Host.EndsWith("." + Domain, StringComparison.Ordinal));

    [GeneratedRegex(@"^#(?:[^&]*&)*map=(\d{1,3})(?:&|$)")]
    private static partial Regex KingdomPattern();
}
