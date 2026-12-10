using Sxs.Core.Vision;

namespace Sxs.Tests;

public class PictureTests
{
    [Fact]
    public void PNG_를_읽으면_점이_그대로_나온다()
    {
        var made = Paint.Noise(37, 21, seed: 1);
        var read = Picture.Load(Paint.Png(made));
        Assert.Equal((37, 21), (read.Width, read.Height));
        Assert.Equal(made.Rgb, read.Rgb);
    }

    [Fact]
    public void 투명도_칸이_있는_PNG_는_색만_읽는다()
    {
        // 에뮬레이터가 찍은 화면은 투명도 칸이 있다 (다 불투명)
        var made = Paint.Noise(40, 30, seed: 2);
        Assert.Equal(made.Rgb, Picture.Load(Paint.Png(made, alpha: true)).Rgb);
    }

    [Fact]
    public void 진짜_기준_그림을_읽는다()
    {
        var back = Paint.Ref("ref/back_btn.png");
        Assert.Equal((140, 76), (back.Width, back.Height));
    }

    [Theory]
    [InlineData(0.5)]       // 반쯤에서 끊김
    [InlineData(0.97)]      // 끝만 조금 끊김 (에뮬레이터에서 받다가 끊긴 화면이 이 꼴)
    public void 끝이_잘린_PNG_는_읽지_않는다(double keep)
    {
        var png = Paint.Png(Paint.Noise(200, 300, seed: 3), alpha: true);
        var cut = png[..(int)(png.Length * keep)];
        Assert.Throws<InvalidDataException>(() => Picture.Load(cut));
    }

    [Fact]
    public void PNG_가_아니면_읽지_않는다()
    {
        Assert.Throws<InvalidDataException>(() => Picture.Load(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }));
        Assert.Throws<InvalidDataException>(() => Picture.Load(Array.Empty<byte>()));
    }
}

public class MatcherTests
{
    [Fact]
    public void 똑같으면_차이가_0_이다()
    {
        var piece = Paint.Noise(60, 20, seed: 4);
        var frame = Paint.Blank(300, 200).With(piece, 100, 50);
        Assert.Equal(0, Matcher.Diff(frame, piece, 100, 50));
    }

    [Fact]
    public void 차이는_색_칸마다의_차이를_평균_낸_값이다()
    {
        var frame = Paint.Blank(50, 50, 10, 20, 30);
        var piece = Paint.Blank(8, 4, 13, 20, 24);      // 칸마다 3 · 0 · 6 → 평균 3
        Assert.Equal(3.0, Matcher.Diff(frame, piece, 5, 5));
        Assert.Equal(8 * 4 * 9, Matcher.DiffSum(frame, piece, 5, 5));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(43, 0)]     // 오른쪽으로 한 점 넘침
    [InlineData(0, 47)]     // 아래로 한 점 넘침
    public void 화면_밖으로_나가면_맞지_않는_값을_준다(int x, int y)
    {
        var frame = Paint.Blank(50, 50);
        var piece = Paint.Blank(8, 4);
        Assert.Equal(Matcher.OutOfBounds, Matcher.Diff(frame, piece, x, y));
        Assert.Equal(-1, Matcher.DiffSum(frame, piece, x, y));
    }

    [Fact]
    public void 화면_끝에_딱_붙은_자리는_된다()
    {
        var frame = Paint.Blank(50, 50);
        Assert.Equal(0, Matcher.Diff(frame, Paint.Blank(8, 4), 42, 46));
    }

    [Fact]
    public void 세로로_훑어_밀린_자리를_찾는다()
    {
        var card = Paint.Noise(80, 24, seed: 5);
        var frame = Paint.Blank(300, 900).With(card, 40, 512);
        Assert.Equal(512, Matcher.FindY(frame, card, 40, 100, 800, thr: 6));
    }

    [Fact]
    public void 맞는_자리가_없으면_못_찾는다()
    {
        var card = Paint.Noise(80, 24, seed: 5);
        Assert.Equal(-1, Matcher.FindY(Paint.Blank(300, 900), card, 40, 100, 800, thr: 6));
        // 있기는 한데 훑는 높이 밖
        var frame = Paint.Blank(300, 900).With(card, 40, 512);
        Assert.Equal(-1, Matcher.FindY(frame, card, 40, 100, 500, thr: 6));
        Assert.Equal(-1, Matcher.FindY(frame, card, 40, 520, 800, thr: 6));
    }

    [Fact]
    public void 둘_다_문턱_안이면_더_잘_맞는_자리를_고른다()
    {
        var card = Paint.Blank(40, 10, 100, 100, 100);
        var frame = Paint.Blank(100, 400, 0, 0, 0)
            .WithRect(20, 100, 40, 10, 104, 104, 104)     // 차이 4
            .WithRect(20, 300, 40, 10, 101, 101, 101);    // 차이 1
        Assert.Equal(300, Matcher.FindY(frame, card, 20, 0, 390, thr: 6));
    }

    [Fact]
    public void 똑같이_맞으면_위의_것을_고른다()
    {
        var card = Paint.Blank(40, 10, 100, 100, 100);
        var frame = Paint.Blank(100, 400, 0, 0, 0).WithRect(20, 100, 40, 10, 100, 100, 100).WithRect(20, 300, 40, 10, 100, 100, 100);
        Assert.Equal(100, Matcher.FindY(frame, card, 20, 0, 390, thr: 6));
    }

    [Fact]
    public void 문턱은_넘지_않으면_맞는_것이다()
    {
        var card = Paint.Blank(40, 10, 100, 100, 100);
        var at6 = Paint.Blank(100, 100, 0, 0, 0).WithRect(20, 50, 40, 10, 106, 106, 106);
        var at7 = Paint.Blank(100, 100, 0, 0, 0).WithRect(20, 50, 40, 10, 107, 107, 107);
        Assert.Equal(50, Matcher.FindY(at6, card, 20, 50, 50, thr: 6));
        Assert.Equal(-1, Matcher.FindY(at7, card, 20, 50, 50, thr: 6));
    }

    [Fact]
    public void 훑는_높이가_화면을_넘으면_화면_안으로_줄인다()
    {
        var card = Paint.Noise(40, 10, seed: 6);
        var frame = Paint.Blank(100, 200).With(card, 20, 190);      // 맨 아래에 딱 붙음
        Assert.Equal(190, Matcher.FindY(frame, card, 20, -50, 5000, thr: 6));
        Assert.Equal(-1, Matcher.FindY(frame, card, 70, 0, 190, thr: 6));       // 가로로 넘침
    }

    [Fact]
    public void 색_덩어리를_위에서부터_같은_높이면_왼쪽부터_준다()
    {
        var frame = Paint.Blank(600, 600, 0, 0, 0)
            .WithRect(400, 100, 48, 48, 204, 207, 103)
            .WithRect(100, 100, 48, 48, 204, 207, 103)
            .WithRect(250, 400, 48, 48, 204, 207, 103);
        var found = Matcher.Clusters(frame, new Area(0, 0, 600, 600), 204, 207, 103, tol: 28, step: 6, minCells: 8);
        Assert.Equal(3, found.Count);
        Assert.True(found[0].X < found[1].X);
        Assert.Equal(found[0].Y, found[1].Y);
        Assert.InRange(found[0].X, 100, 148);
        Assert.InRange(found[1].X, 400, 448);
        Assert.InRange(found[2].Y, 400, 448);
    }

    [Fact]
    public void 작은_덩어리와_색이_먼_덩어리는_버린다()
    {
        var frame = Paint.Blank(600, 600, 0, 0, 0)
            .WithRect(100, 100, 10, 10, 204, 207, 103)      // 너무 작음
            .WithRect(300, 300, 48, 48, 204, 207, 160);     // 파랑이 너무 다름
        Assert.Empty(Matcher.Clusters(frame, new Area(0, 0, 600, 600), 204, 207, 103, tol: 28, step: 6, minCells: 8));
    }

    [Fact]
    public void 덩어리는_범위_안에서만_찾고_자리는_화면_기준이다()
    {
        var frame = Paint.Blank(900, 1600, 0, 0, 0)
            .WithRect(300, 700, 48, 48, 204, 207, 103)
            .WithRect(300, 200, 48, 48, 204, 207, 103);     // 범위 위
        var found = Matcher.Clusters(frame, new Area(100, 560, 750, 640), 204, 207, 103, tol: 28, step: 6, minCells: 8);
        var only = Assert.Single(found);
        Assert.InRange(only.X, 300, 348);
        Assert.InRange(only.Y, 700, 748);
    }
}

public class MarksTests
{
    private static Picture Lobby(params (int X, int Y)[] cells)
    {
        var frame = Paint.Blank();
        foreach (var (x, y) in cells) frame = frame.WithRect(x - 24, y - 24, 48, 48, 204, 207, 103);
        return frame;
    }

    [Fact]
    public void 로비_맵에서는_맨_위_칸을_고른다()
    {
        var box = Marks.LobbyBox(Lobby((300, 1000), (500, 800)));
        Assert.NotNull(box);
        Assert.InRange(box.Value.X0 + 28, 476, 524);
        Assert.InRange(box.Value.Y0 + 28, 776, 824);
        Assert.Equal(56, box.Value.X1 - box.Value.X0);
        Assert.Equal(56, box.Value.Y1 - box.Value.Y0);
    }

    [Fact]
    public void 맨_위_줄에_칸이_여럿이면_왼쪽_칸을_고른다()
    {
        var box = Marks.LobbyBox(Lobby((600, 800), (200, 800), (400, 1000)));
        Assert.NotNull(box);
        Assert.InRange(box.Value.X0 + 28, 176, 224);
    }

    [Fact]
    public void 칸이_하나뿐이면_고르지_않는다()
    {
        // 맨 아래 칸은 지금 있는 자리 — 하나만 보이면 갈 곳이 없다
        Assert.Null(Marks.LobbyBox(Lobby((300, 1000))));
        Assert.Null(Marks.LobbyBox(Paint.Blank()));
    }

    [Fact]
    public void 결과_화면에서_아직_안_누른_따봉만_준다()
    {
        var thumb = Paint.Ref("ref/thumb_off.png");
        var frame = Paint.Blank().With(thumb, 305, 1010).With(thumb, 710, 1010);
        Assert.Equal(["305,1012,392,1039", "710,1012,797,1039"], Marks.ThumbBoxes(frame, thumb).Select(b => b.ToString()));
        Assert.Empty(Marks.ThumbBoxes(Paint.Blank(), thumb));
    }
}
