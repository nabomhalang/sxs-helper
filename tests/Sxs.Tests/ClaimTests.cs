using Sxs.Core.Run;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>보상 수령 확인 창을 알아보는 규칙 (글자를 실제로 읽는 부분은 빼고 — 읽힌 줄을 넣어 준다).</summary>
public class ClaimRulesTests
{
    private static TextLine L(string text, int y) => new(text, y);

    private static readonly TextLine[] ConfirmText =
    [
        L("확인", 12),
        L("보상 수령 횟수 1회를 소모하여 이번 던전 보상을 1회", 148),
        L("수령하시겠습니까?", 196),
        L("수령 가능 횟수: 2", 262),
        L("취소 확인", 371),
    ];

    /// <summary>화면에 노란 「확인」 단추를 그린다 (칸의 오른쪽 · 아래 끝은 안 들어감).</summary>
    private static Picture WithButton(Picture frame, int x0, int y0, int x1, int y1) =>
        frame.WithRect(x0, y0, x1 - x0, y1 - y0, 245, 200, 60);

    [Fact]
    public void 확인_창의_글이면_수령하시겠습니까_줄의_위쪽을_돌려준다()
    {
        Assert.Equal(196, ClaimRules.TextY(ConfirmText));
    }

    [Fact]
    public void 글자_사이가_벌어져_읽혀도_알아본다()
    {
        TextLine[] lines = [L("보상 수령 횟수 1회를 소 모 하 여", 40), L("수령 하시 겠습니까 ?", 88)];
        Assert.Equal(88, ClaimRules.TextY(lines));
    }

    [Fact]
    public void 꼭_있어야_하는_말이_줄을_넘어_이어져도_된다()
    {
        // 「소모하여」 는 줄을 다 이어 붙인 데서 찾는다 (줄이 「소모」 「하여」 로 갈려 읽혀도)
        TextLine[] lines = [L("보상 수령 횟수 1회를 소모", 40), L("하여 이번 던전 보상을", 60), L("수령하시겠습니까?", 88)];
        Assert.Equal(88, ClaimRules.TextY(lines));
    }

    [Theory]
    [InlineData("루나 100 을 소모하여")]
    [InlineData("보상 수령 횟수를 구매 하시겠습니까")]
    [InlineData("길드에 기부 하시겠습니까")]
    [InlineData("임 대 하시겠습니까")]
    public void 다른_창의_말이_보이면_확인_창이_아니다(string other)
    {
        TextLine[] lines = [L(other, 20), L("보상 수령 횟수 1회를 소모하여", 40), L("수령하시겠습니까?", 88)];
        Assert.Equal(ClaimRules.OtherDialog, ClaimRules.TextY(lines));
    }

    [Fact]
    public void 소모하여가_없거나_수령하시겠습니까가_없으면_아니다()
    {
        Assert.Equal(ClaimRules.NotConfirm, ClaimRules.TextY([L("수령하시겠습니까?", 88)]));
        Assert.Equal(ClaimRules.NotConfirm, ClaimRules.TextY([L("보상 수령 횟수 1회를 소모하여", 40)]));
        Assert.Equal(ClaimRules.NotConfirm, ClaimRules.TextY([]));
        // 「수령하시겠습니까」 는 한 줄 안에 다 있어야 한다 (그 줄의 자리를 쓰니까)
        Assert.Equal(ClaimRules.NotConfirm, ClaimRules.TextY([L("소모하여 수령하시", 40), L("겠습니까", 60)]));
    }

    [Fact]
    public void 노란_덩어리는_가장_두꺼운_묶음을_고른다()
    {
        var frame = Paint.Blank()
            .WithRect(500, 700, 200, 10, 245, 200, 60)      // 얇은 노란 줄
            .WithRect(480, 800, 240, 60, 245, 200, 60);     // 단추
        Assert.Equal(new Area(480, 800, 240, 60), ClaimRules.YellowBox(frame, new Area(420, 600, 420, 380), 120, 15));
    }

    [Fact]
    public void 노란_점이_모자라면_덩어리가_없다()
    {
        // 한 줄에 120 점이 넘어야 한다 (딱 120 은 안 됨)
        var narrow = Paint.Blank().WithRect(500, 800, 120, 60, 245, 200, 60);
        Assert.Null(ClaimRules.YellowBox(narrow, new Area(420, 600, 420, 380), 120, 15));
        var enough = Paint.Blank().WithRect(500, 800, 121, 60, 245, 200, 60);
        Assert.Equal(new Area(500, 800, 121, 60), ClaimRules.YellowBox(enough, new Area(420, 600, 420, 380), 120, 15));
        // 노랑이 아닌 밝은 색(흰색 · 회색)은 안 센다
        var white = Paint.Blank().WithRect(480, 800, 240, 60, 240, 240, 240);
        Assert.Null(ClaimRules.YellowBox(white, new Area(420, 600, 420, 380), 120, 15));
        // 범위가 화면 밖이면 없다
        Assert.Null(ClaimRules.YellowBox(Paint.Blank(), new Area(420, 1700, 420, 380), 120, 15));
    }

    [Fact]
    public void 덩어리의_왼쪽_오른쪽은_노란_점이_넉넉한_칸까지만()
    {
        // 단추 왼쪽에 붙은 얇은 노란 조각(세로 10점)은 가로 끝으로 안 친다 (칸마다 15 점이 넘어야 한다)
        var frame = Paint.Blank().WithRect(480, 800, 240, 60, 245, 200, 60).WithRect(440, 820, 40, 10, 245, 200, 60);
        Assert.Equal(new Area(480, 800, 240, 60), ClaimRules.YellowBox(frame, new Area(420, 600, 420, 380), 120, 15));
    }

    [Fact]
    public void 누를_칸은_PowerShell_판처럼_반올림해서_들인다()
    {
        // 실제 확인 창에서 PowerShell 판이 낸 값: 261 x 0.18 = 46.98 → 47 (버리면 46 이라 513 · 682 가 된다)
        var frame = WithButton(Paint.Blank(), 467, 877, 728, 939);
        var found = ClaimRules.Button(frame, textY: 700);
        Assert.Equal(new ClaimConfirm(new Box(467, 877, 728, 939), new Box(514, 889, 681, 927)), found);
    }

    [Theory]
    [InlineData(250, 60, 45, 12)]
    [InlineData(325, 62, 58, 12)]       // 58.5 → 58 (절반은 짝수 쪽 · 올리면 59) · 12.4 → 12
    [InlineData(275, 65, 50, 13)]       // 49.5 → 50 (절반은 짝수 쪽 · 버리면 49)
    [InlineData(200, 50, 36, 10)]
    public void 들이는_만큼은_절반이면_짝수_쪽으로(int width, int height, int dx, int dy)
    {
        var frame = WithButton(Paint.Blank(), 450, 900, 450 + width, 900 + height);
        var found = ClaimRules.Button(frame, textY: 700);
        Assert.Equal(new Box(450 + dx, 900 + dy, 450 + width - dx, 900 + height - dy), found!.Tap);
    }

    [Theory]
    [InlineData(179, 60)]       // 너무 좁다
    [InlineData(381, 60)]       // 너무 넓다
    [InlineData(240, 39)]       // 너무 얇다
    [InlineData(240, 111)]      // 너무 두껍다
    public void 단추만_한_크기가_아니면_확인_단추가_아니다(int width, int height)
    {
        var frame = WithButton(Paint.Blank(), 450, 900, 450 + width, 900 + height);
        Assert.Null(ClaimRules.Button(frame, textY: 700));
    }

    [Theory]
    [InlineData(180, 40)]
    [InlineData(380, 110)]
    public void 크기가_끝값이면_단추다(int width, int height)
    {
        var frame = WithButton(Paint.Blank(), 450, 900, 450 + width, 900 + height);
        Assert.NotNull(ClaimRules.Button(frame, textY: 700));
    }

    [Fact]
    public void 단추는_글_아래_오른쪽_절반에서만_찾는다()
    {
        // 왼쪽 절반(「취소」 자리)의 노란 덩어리는 안 본다
        Assert.Null(ClaimRules.Button(WithButton(Paint.Blank(), 120, 900, 380, 960), textY: 700));
        // 글보다 위 · 글 바로 아래 40 점 안은 안 본다
        Assert.Null(ClaimRules.Button(WithButton(Paint.Blank(), 467, 600, 728, 662), textY: 700));
        // 글 아래 420 점보다 더 아래도 안 본다
        Assert.Null(ClaimRules.Button(WithButton(Paint.Blank(), 467, 1130, 728, 1192), textY: 700));
        Assert.NotNull(ClaimRules.Button(WithButton(Paint.Blank(), 467, 1000, 728, 1062), textY: 700));
    }

    [Fact]
    public void 한_배에서_글을_찾으면_두_배로는_읽지_않는다()
    {
        var frame = WithButton(Paint.Blank(), 467, 877, 728, 939);
        var asked = new List<int>();
        var found = ClaimRules.Find(frame, scale =>
        {
            asked.Add(scale);
            return ConfirmText;
        });
        Assert.Equal([1], asked);
        // 글 = 범위 위쪽(420) + 196 = 616 → 단추는 656 ~ 1036 에서
        Assert.Equal(new Box(467, 877, 728, 939), found!.Ok);
    }

    [Theory]
    [InlineData(393, 196)]      // 196.5 → 196 (절반은 짝수 쪽)
    [InlineData(395, 198)]      // 197.5 → 198
    [InlineData(392, 196)]
    public void 두_배에서_찾은_글의_자리는_반으로_줄여_쓴다(int y, int half)
    {
        // 단추를 글 바로 아래 40 점에 붙여 두면, 글의 자리가 한 점만 달라도 단추 위쪽이 달라진다
        int top = ClaimRules.Area.Y + half + 40;
        var frame = WithButton(Paint.Blank(), 467, top - 30, 728, top + 62);
        var asked = new List<int>();
        var found = ClaimRules.Find(frame, scale =>
        {
            asked.Add(scale);
            return scale == 1 ? [] : [L("보상 수령 횟수 1회를 소모하여", y - 90), L("수령하시겠습니까?", y)];
        });
        Assert.Equal([1, 2], asked);
        Assert.Equal(new Box(467, top, 728, top + 62), found!.Ok);
    }

    [Fact]
    public void 다른_창의_말이_읽히면_크게_다시_읽지_않는다()
    {
        var frame = WithButton(Paint.Blank(), 467, 877, 728, 939);
        var asked = new List<int>();
        var found = ClaimRules.Find(frame, scale =>
        {
            asked.Add(scale);
            return [L("루나 300 을 소모하여 구매", 100), L("수령하시겠습니까?", 196)];
        });
        Assert.Null(found);
        Assert.Equal([1], asked);
    }

    [Fact]
    public void 글이_없으면_두_배까지_읽어_보고_아니라고_한다()
    {
        var frame = WithButton(Paint.Blank(), 467, 877, 728, 939);
        var asked = new List<int>();
        Assert.Null(ClaimRules.Find(frame, scale =>
        {
            asked.Add(scale);
            return [L("던전 클리어", 50)];
        }));
        Assert.Equal([1, 2], asked);
    }

    [Fact]
    public void 글은_맞아도_노란_단추가_없으면_아니다()
    {
        Assert.Null(ClaimRules.Find(Paint.Blank(), _ => ConfirmText));
    }
}
