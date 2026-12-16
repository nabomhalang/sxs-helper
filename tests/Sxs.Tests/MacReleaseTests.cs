using System.Text.Json;
using Sxs.Core.Updates;

namespace Sxs.Tests;

/// <summary>맥 판 새 버전 확인: 맥 묶음이 붙은 더 새 릴리스만 알린다.</summary>
public class MacReleaseTests
{
    private static string Json(string tag, params string[] assets) =>
        JsonSerializer.Serialize(new { tag_name = tag, body = "- 고친 것", assets = assets.Select(a => new { name = a, size = 61_000_000L }) });

    [Fact]
    public void NewerReleaseWithMacBundleIsOffered()
    {
        var offer = MacRelease.Offer(Json("v0.10.1", "SxsHelper-win-Setup.exe", "SxsHelper-0.10.1-mac.zip"), "0.10.0");
        Assert.Equal(new UpdateOffer("0.10.1", "- 고친 것", 61_000_000), offer);
    }

    [Theory]
    [InlineData("v0.10.0")]   // 같은 버전
    [InlineData("v0.9.9")]    // 더 옛 버전
    public void SameOrOlderIsNot(string tag) => Assert.Null(MacRelease.Offer(Json(tag, "SxsHelper-mac.zip"), "0.10.0"));

    [Fact]
    public void WindowsOnlyReleaseIsNot() => Assert.Null(MacRelease.Offer(Json("v0.11.0", "SxsHelper-win-Setup.exe"), "0.10.0"));

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"tag_name":3}""")]
    [InlineData("<html>")]
    public void OtherShapesAreErrors(string json) => Assert.ThrowsAny<JsonException>(() => MacRelease.Offer(json, "0.10.0"));
}
