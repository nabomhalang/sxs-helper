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

    [Fact]
    public void 바뀐_점의_링크는_글만_남긴다() =>
        Assert.Equal(["· 윈도우 10: SxsHelper-win-Setup.exe", "[괄호] 는 그대로"],
            ReleaseNotes.ToLines("- **윈도우** 10: [**SxsHelper-win-Setup.exe**](https://example.com/a.exe)\n[괄호] 는 그대로"));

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
    [InlineData("0.10.0-beta.3", "0.10.0-beta.2", true)]
    [InlineData("0.10.0-beta.10", "0.10.0-beta.9", true)]
    [InlineData("0.10.0", "0.10.0-beta.9", true)]
    [InlineData("0.10.0-beta.9", "0.10.0", false)]
    [InlineData("0.10.0-beta.2", "0.10.0-beta.2", false)]
    [InlineData("0.10.0-beta.1", "0.10.0-dev", true)]
    [InlineData("이상한 글", "0.0.1", false)]
    [InlineData("0.0.1", null, false)]
    public void 새_버전인지(string? version, string? than, bool expected) =>
        Assert.Equal(expected, VersionOrder.IsNewer(version, than));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n \n")]
    public void 바뀐_점이_비면_빈_목록(string? md) => Assert.Empty(ReleaseNotes.ToLines(md));

    [Fact]
    public void 한글_낱말은_띄어쓰기에서만_줄이_넘어가게_잇는다()
    {
        const string J = "\u2060";
        Assert.Equal($"눌{J}러 주{J}세{J}요", Korean.KeepWords("눌러 주세요"));
        // 한글과 붙은 기호 · 영어도 같이 잇는다. 영어끼리는 안 잇는다
        Assert.Equal($"(LD{J}플{J}레{J}이{J}어 · macro.log)", Korean.KeepWords("(LD플레이어 · macro.log)"));
        Assert.Equal($"「{J}보{J}상 수{J}령{J}」", Korean.KeepWords("「보상 수령」"));
        Assert.Equal("C:\\LDPlayer\\LDPlayer9", Korean.KeepWords("C:\\LDPlayer\\LDPlayer9"));
        Assert.Equal("", Korean.KeepWords(""));
        // 두 번 해도 같다 · 걷어 내면 원래 글
        string once = Korean.KeepWords("게임을 저택 · 노트 화면에 두고 시작하기를 눌러 주세요");
        Assert.Equal(once, Korean.KeepWords(once));
        Assert.Equal("게임을 저택 · 노트 화면에 두고 시작하기를 눌러 주세요", Korean.Plain(once));
        // (글자 그대로 견준다 — 문화권 비교는 이 안 보이는 글자를 없는 것으로 친다)
        Assert.DoesNotContain(J + " ", once, StringComparison.Ordinal);
        Assert.DoesNotContain(" " + J, once, StringComparison.Ordinal);
    }
}
