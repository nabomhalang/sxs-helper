using System.Text.Json;
using Sxs.Core.Updates;

namespace Sxs.Tests;

/// <summary>맥 판 새 버전 확인: 맥 묶음이 붙은 더 새 릴리스만 알린다. 시험판은 시험판을 쓰는 사람에게만.</summary>
public class MacReleaseTests
{
    private sealed record Rel(string Tag, bool Pre = false, bool Draft = false, string Asset = "SxsHelper-mac.zip");

    private static string Json(params Rel[] releases) => JsonSerializer.Serialize(releases.Select(r => new
    {
        tag_name = r.Tag, prerelease = r.Pre, draft = r.Draft, body = "- 고친 것",
        assets = new[] { new { name = "SxsHelper-win-Setup.exe", size = 1L }, new { name = r.Asset, size = 61_000_000L } },
    }));

    private static string? Found(string current, params Rel[] releases) => MacRelease.Offer(Json(releases), current)?.Version;

    [Fact]
    public void NewerReleaseWithMacBundleIsOffered() =>
        Assert.Equal(new UpdateOffer("0.10.1", "- 고친 것", 61_000_000), MacRelease.Offer(Json(new Rel("v0.10.1")), "0.10.0"));

    private static string OneAsset(string extra) =>
        """[{"tag_name":"v0.10.1","assets":[{"name":"SxsHelper-0.10.1-mac.zip","size":5""" + extra + "}]}]";

    [Fact]
    public void AddressAndDigestComeWithTheBundle()
    {
        string sha = new('A', 64);
        var found = MacRelease.Find(OneAsset(""","browser_download_url":"https://example.com/a.zip","digest":"sha256:""" + sha + "\""), "0.10.0");
        Assert.Equal(new MacPackage(new UpdateOffer("0.10.1", "", 5), "https://example.com/a.zip", sha.ToLowerInvariant()), found);
    }

    [Theory]
    [InlineData("")]
    [InlineData(""","digest":null""")]
    [InlineData(""","digest":"md5:abc" """)]
    [InlineData(""","digest":"sha256:abc" """)]
    public void WithoutAUsableDigestItIsStillOfferedButNotReplaceable(string extra)
    {
        var found = MacRelease.Find(OneAsset(extra), "0.10.0");
        Assert.Equal("0.10.1", found?.Offer.Version);
        Assert.Equal("", found?.Sha256);
    }

    [Theory]
    [InlineData("v0.10.0")]   // 같은 버전
    [InlineData("v0.9.9")]    // 더 옛 버전
    public void SameOrOlderIsNot(string tag) => Assert.Null(Found("0.10.0", new Rel(tag)));

    [Fact]
    public void WindowsOnlyReleaseIsSkippedAndAnOlderMacOneIsFound() =>
        Assert.Equal("0.10.1", Found("0.10.0", new Rel("v0.11.0", Asset: "RELEASES"), new Rel("v0.10.1")));

    [Fact]
    public void BetaUserIsToldAboutTheNextBeta() =>
        Assert.Equal("0.10.0-beta.10", Found("0.10.0-beta.2", new Rel("v0.10.0-beta.10", Pre: true), new Rel("v0.10.0-beta.9", Pre: true), new Rel("v0.9.0")));

    [Fact]
    public void BetaUserIsToldAboutTheFinalOne() =>
        Assert.Equal("0.10.0", Found("0.10.0-beta.2", new Rel("v0.10.0-beta.3", Pre: true), new Rel("v0.10.0")));

    [Fact]
    public void FinalUserIsNotToldAboutBetas() => Assert.Null(Found("0.10.0", new Rel("v0.11.0-beta.1", Pre: true)));

    [Fact]
    public void SameOrOlderBetaIsNot() =>
        Assert.Null(Found("0.10.0-beta.2", new Rel("v0.10.0-beta.2", Pre: true), new Rel("v0.10.0-beta.1", Pre: true)));

    [Fact]
    public void DraftsAndUnreadableTagsAreSkipped() =>
        Assert.Null(Found("0.10.0", new Rel("v0.12.0", Draft: true), new Rel("이상한 글")));

    [Fact]
    public void NoReleasesIsNot() => Assert.Null(MacRelease.Offer("[]", "0.10.0"));

    [Theory]
    [InlineData("{}")]
    [InlineData("[3]")]
    [InlineData("""[{"tag_name":3}]""")]
    [InlineData("<html>")]
    public void OtherShapesAreErrors(string json) => Assert.ThrowsAny<JsonException>(() => MacRelease.Offer(json, "0.10.0"));
}
