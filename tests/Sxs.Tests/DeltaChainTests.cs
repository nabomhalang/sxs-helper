using Sxs.Core.Updates;

namespace Sxs.Tests;

public class DeltaChainTests
{
    private static Version V(string text) => Version.Parse(text);
    private static Version[] Vs(params string[] texts) => texts.Select(Version.Parse).ToArray();

    [Fact]
    public void 바로_앞_버전에서_올라오면_이어진다()
    {
        Assert.True(DeltaChain.IsComplete(Vs("0.0.4", "0.0.5"), Vs("0.0.4", "0.0.5"), V("0.0.4"), V("0.0.5")));
    }

    [Fact]
    public void 여러_버전을_건너뛰어도_사이가_다_있으면_이어진다()
    {
        var all = Vs("0.0.1", "0.0.2", "0.0.3", "0.0.4", "0.0.5");
        Assert.True(DeltaChain.IsComplete(all, Vs("0.0.2", "0.0.3", "0.0.4", "0.0.5"), V("0.0.1"), V("0.0.5")));
    }

    [Fact]
    public void 가장_새_릴리스만_보이면_건너뛴_것인지_알_수_없어_안_이어진다()
    {
        // releases/latest/download 에는 가장 새 버전의 전체 · delta 하나씩만 있다
        Assert.False(DeltaChain.IsComplete(Vs("0.0.5"), Vs("0.0.5"), V("0.0.3"), V("0.0.5")));
        Assert.False(DeltaChain.IsComplete(Vs("0.0.5"), Vs("0.0.5"), V("0.0.4"), V("0.0.5")));
    }

    [Fact]
    public void 사이에_delta_가_없는_버전이_있으면_안_이어진다()
    {
        var all = Vs("0.0.3", "0.0.4", "0.0.5");
        Assert.False(DeltaChain.IsComplete(all, Vs("0.0.5"), V("0.0.3"), V("0.0.5")));
    }

    [Fact]
    public void 깔린_버전이_목록보다_오래됐으면_안_이어진다()
    {
        // 목록은 가장 새 릴리스 열 개만 온다
        var all = Vs("0.1.0", "0.1.1", "0.1.2");
        Assert.False(DeltaChain.IsComplete(all, Vs("0.1.0", "0.1.1", "0.1.2"), V("0.0.9"), V("0.1.2")));
    }

    [Fact]
    public void 받을_버전이_깔린_버전과_같으면_이어질_것이_없다()
    {
        Assert.False(DeltaChain.IsComplete(Vs("0.0.4", "0.0.5"), Vs("0.0.5"), V("0.0.5"), V("0.0.5")));
    }

    [Fact]
    public void 받으려는_버전보다_새_것은_따지지_않는다()
    {
        // 0.0.6 은 delta 가 없지만 0.0.5 까지만 받는다
        Assert.True(DeltaChain.IsComplete(Vs("0.0.4", "0.0.5", "0.0.6"), Vs("0.0.5"), V("0.0.4"), V("0.0.5")));
    }
}
