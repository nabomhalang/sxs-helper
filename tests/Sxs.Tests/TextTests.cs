using Sxs.Core;
using Sxs.Core.Updates;

namespace Sxs.Tests;

public sealed class TextTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(-5, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(20 * 1024, "20 KB")]
    [InlineData(3_355_443, "3.2 MB")]
    [InlineData(68L * 1024 * 1024, "68 MB")]
    [InlineData(1536L * 1024 * 1024, "1.5 GB")]
    public void 크기를_읽기_쉽게(long bytes, string expected) => Assert.Equal(expected, ByteSize.Format(bytes));

    [Fact]
    public void 바뀐_점은_제목과_목록_표시를_걷어_낸다()
    {
        var md = "## 0.0.2\r\n\r\n- 업데이트 알림 창을 **넣었어요**\n* `설정` 이 남아요\n그냥 줄\n";
        Assert.Equal(["0.0.2", "· 업데이트 알림 창을 넣었어요", "· 설정 이 남아요", "그냥 줄"], ReleaseNotes.ToLines(md));
    }

    [Theory]
    [InlineData("0.0.2", "0.0.1", true)]
    [InlineData("0.1.0", "0.0.9", true)]
    [InlineData("0.0.10", "0.0.9", true)]
    [InlineData("v1.0.0", "0.9.9", true)]
    [InlineData("0.0.2+abc123", "0.0.1", true)]
    [InlineData("0.0.1", "0.0.1", false)]
    [InlineData("0.0.1", "0.0.2", false)]
    [InlineData("0.0.1", "0.0.0-dev", true)]
    [InlineData("0.0.0-dev", "0.0.1", false)]
    [InlineData("이상한 글", "0.0.1", false)]
    [InlineData("0.0.1", null, false)]
    public void 새_버전인지(string? version, string? than, bool expected) =>
        Assert.Equal(expected, VersionOrder.IsNewer(version, than));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n \n")]
    public void 바뀐_점이_비면_빈_목록(string? md) => Assert.Empty(ReleaseNotes.ToLines(md));
}
