using Sxs.Core.People;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>그린 수락 화면: 진한 회색 글자 획 둘레에 흰 테두리 (게임의 이름 글자 꼴). 이름은 지어낸 모양.</summary>
internal static class NamePaint
{
    public static readonly (byte R, byte G, byte B) Ink = (34, 34, 34), Outline = (225, 225, 225), Yellow = (250, 214, 60), Ground = (96, 120, 140);

    public static Picture Screen()
    {
        var rgb = new byte[900 * 1600 * 3];
        for (int i = 0; i < rgb.Length; i += 3)
        {
            rgb[i] = Ground.R;
            rgb[i + 1] = Ground.G;
            rgb[i + 2] = Ground.B;
        }
        return new Picture(900, 1600, rgb);
    }

    public static void Rect(this Picture p, int x, int y, int w, int h, (byte R, byte G, byte B) color)
    {
        for (int yy = y; yy < y + h; yy++)
            for (int xx = x; xx < x + w; xx++)
            {
                int o = (yy * p.Width + xx) * 3;
                p.Rgb[o] = color.R;
                p.Rgb[o + 1] = color.G;
                p.Rgb[o + 2] = color.B;
            }
    }

    /// <summary>획 하나: 흰 테두리 2점 안에 진한 회색.</summary>
    public static void Stroke(this Picture p, int x, int y, int w, int h)
    {
        p.Rect(x - 2, y - 2, w + 4, h + 4, Outline);
        p.Rect(x, y, w, h, Ink);
    }

    /// <summary>글자처럼 보이는 획 묶음 (pattern 마다 모양이 다르다). 왼쪽 위가 (x, y), 높이 18.</summary>
    public static void Name(this Picture p, int x, int y, int pattern)
    {
        for (int i = 0; i < 5; i++)
        {
            int gx = x + i * 16;
            p.Stroke(gx, y, 3, 18);
            if (((pattern >> i) & 1) == 1) p.Stroke(gx, y, 10, 3);
            if (((pattern >> (i + 5)) & 1) == 1) p.Stroke(gx, y + 15, 10, 3);
            if (((pattern >> (i + 10)) & 1) == 1) p.Stroke(gx + 7, y + 6, 3, 9);
        }
    }
}

public class NameReaderTests
{
    private static Area Slot(int k) => NameReader.Slots[k];

    [Fact]
    public void 이름_칸은_넷이고_가로로_나란하다()
    {
        Assert.Equal([new Area(4, 1118, 217, 108), new Area(229, 1118, 217, 108), new Area(454, 1118, 217, 108), new Area(679, 1118, 217, 108)], NameReader.Slots);
    }

    [Fact]
    public void 이름_줄과_이름_그림을_찾는다()
    {
        var screen = NamePaint.Screen();
        screen.Name(Slot(1).X + 60, 1160, 0b101_01011_10110);
        var band = NameReader.FindBand(screen, Slot(1));
        Assert.Equal(new Area(Slot(1).X + 60, 1160, 74, 18), band);
        var sig = NameReader.Sig(screen, band!.Value);
        Assert.Equal((78, 22), (sig!.Width, sig.Height));       // 둘레 2점 여백
        Assert.False(sig.At(0, 0));
        Assert.True(sig.At(2, 2));
        Assert.Null(NameReader.FindBand(screen, Slot(0)));      // 빈 칸
    }

    [Fact]
    public void 흰_테두리가_없는_검은_선은_글자로_보지_않는다()
    {
        // 캐릭터 그림의 칼 · 무기 선: 진한 회색이지만 테두리가 없다
        var screen = NamePaint.Screen();
        screen.Rect(Slot(2).X + 40, 1130, 6, 80, NamePaint.Ink);
        Assert.Null(NameReader.FindBand(screen, Slot(2)));
        // 그 옆에 이름이 있으면 이름만 잡는다
        screen.Name(Slot(2).X + 90, 1170, 0b00110_10001_01110);
        Assert.Equal(new Area(Slot(2).X + 90, 1170, 74, 18), NameReader.FindBand(screen, Slot(2)));
    }

    [Fact]
    public void 이름_위에_붙은_큰_덩어리는_떼어_내고_이름_줄만_고른다()
    {
        // 칼 끝이 이름 바로 위에 닿은 경우: 테두리 있는 긴 선(높이 40 초과)이 틈 3줄을 두고 이름과 이어진다
        var screen = NamePaint.Screen();
        screen.Stroke(Slot(0).X + 100, 1122, 3, 36);
        screen.Name(Slot(0).X + 70, 1163, 0b11111_11111_00100);
        var band = NameReader.FindBand(screen, Slot(0));
        Assert.Equal((1163, 18), (band!.Value.Y, band.Value.H));
    }

    [Fact]
    public void 노란_이름이_있는_칸이_내_칸이다()
    {
        var screen = NamePaint.Screen();
        screen.Rect(Slot(2).X + 50, 1160, 100, 18, NamePaint.Yellow);
        screen.Name(Slot(0).X + 60, 1160, 0b101_01011_10110);
        screen.Name(Slot(3).X + 60, 1164, 0b010_10100_01001);
        Assert.Equal(1800, NameReader.CountYellow(screen, Slot(2)));
        var read = NameReader.Read(screen);
        Assert.Equal(2, read.Me);
        Assert.Equal([0, 1, 3], read.Others.Select(o => o.Slot));
        Assert.NotNull(read.Others[0].Sig);
        Assert.Null(read.Others[1].Sig);        // 이름이 없는 칸 (빈 자리)
        Assert.NotNull(read.Others[2].Sig);
    }

    [Fact]
    public void 이름이_아직_안_그려졌으면_내_칸을_모른다()
    {
        Assert.Equal(-1, NameReader.Read(NamePaint.Screen()).Me);
    }

    private static NameSig SigOf(int pattern, int dx = 0, int dy = 0)
    {
        var screen = NamePaint.Screen();
        screen.Name(Slot(1).X + 60 + dx, 1160 + dy, pattern);
        return NameReader.Sig(screen, NameReader.FindBand(screen, Slot(1))!.Value)!;
    }

    [Fact]
    public void 같은_사람의_이름_그림은_자리가_달라도_같다()
    {
        Assert.Equal(1.0, NameReader.Same(SigOf(0b101_01011_10110), SigOf(0b101_01011_10110, dx: 7, dy: -5)));
        Assert.Equal(SigOf(0b101_01011_10110).Fingerprint(), SigOf(0b101_01011_10110, dx: 7, dy: -5).Fingerprint());
    }

    [Fact]
    public void 다른_사람의_이름_그림은_다르다()
    {
        double score = NameReader.Same(SigOf(0b101_01011_10110), SigOf(0b010_10100_01001));
        Assert.True(score < NameReader.SameMin, score.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(0, NameReader.Same(SigOf(1), null));
    }

    [Fact]
    public void 점_하나_어긋난_그림은_같은_사람으로_본다()
    {
        var a = SigOf(0b101_01011_10110);
        // 한 줄을 통째로 1점 민 그림 (흐리게 그려져 반 점 밀린 경우)
        var shifted = new bool[a.Ink.Length];
        for (int y = 0; y < a.Height; y++)
            for (int x = 1; x < a.Width; x++)
                shifted[y * a.Width + x] = a.Ink[y * a.Width + x - 1];
        Assert.True(NameReader.Same(a, new NameSig(a.Width, a.Height, shifted)) >= 0.99);
    }

    [Fact]
    public void 크기가_많이_다르면_같은_사람이_아니다()
    {
        var a = new NameSig(10, 10, [.. Enumerable.Repeat(true, 100)]);
        var b = new NameSig(14, 10, [.. Enumerable.Repeat(true, 140)]);
        Assert.Equal(0, NameReader.Same(a, b));
        Assert.Equal(0, NameReader.Same(a, new NameSig(10, 10, new bool[100])));      // 글자 점이 없음
    }

    [Fact]
    public void 이름_그림은_그림으로_바꿨다가_되돌려도_같다()
    {
        var sig = SigOf(0b101_01011_10110);
        var back = NameSig.FromPicture(sig.ToPicture());
        Assert.Equal(sig.Fingerprint(), back.Fingerprint());
        Assert.Equal(1.0, NameReader.Same(sig, back));
    }

    [Fact]
    public void 글자_읽기에_넘길_회색_그림을_만든다()
    {
        var screen = NamePaint.Screen();
        screen.Name(Slot(1).X + 60, 1160, 0b101_01011_10110);
        var band = NameReader.FindBand(screen, Slot(1))!.Value;
        var (w, h, dark) = NameReader.ReadableGray(screen, band, 0);
        Assert.Equal((band.W + 12, band.H + 12), (w, h));
        Assert.Equal(0, dark[6 * w + 6]);               // 글자 점 = 검정
        Assert.Equal(255, dark[0]);                     // 바탕(색 있는 점) = 흰색
        var (_, _, inkOnly) = NameReader.ReadableGray(screen, band, 2);
        Assert.Equal(0, inkOnly[6 * w + 6]);
        Assert.Equal(255, inkOnly[4 * w + 4]);          // 테두리 = 흰색
        // 방식 0 의 중간 밝기: 50 넘고 90 아래는 비례해서
        screen.Rect(band.X + 3, band.Y + 20, 2, 2, (70, 70, 70));
        var (w2, _, mid) = NameReader.ReadableGray(screen, band, 0);
        Assert.Equal((70 - 50) * 255 / 40, mid[(6 + 20) * w2 + 6 + 3]);
    }
}

public class NameMatchTests
{
    [Theory]
    [InlineData("  Abc 'D' ", "abcd")]
    [InlineData("가·나.다|라", "가나다라")]
    [InlineData("“Lu:na”", "luna")]
    [InlineData("", "")]
    public void 견줄_때는_빈칸과_문장_부호를_빼고_소문자로(string text, string key)
    {
        Assert.Equal(key, NameMatch.Key(text));
    }

    [Theory]
    [InlineData("kitten", "sitting", 3)]
    [InlineData("가나다", "가다", 1)]
    [InlineData("", "abc", 3)]
    [InlineData("same", "same", 0)]
    public void 편집_거리(string a, string b, int distance)
    {
        Assert.Equal(distance, NameMatch.EditDistance(a, b));
    }

    [Theory]
    [InlineData("별빛기사", "별빛기사", true)]
    [InlineData("별빛기사", "별 빛 기 사.", true)]        // 빈칸 · 부호
    [InlineData("별빛기사", "별빛기시", true)]            // 한 글자 틀림
    [InlineData("별빛기사", "l별빛기사|", true)]          // 군더더기 두 글자까지
    [InlineData("별빛기사", "xx별빛기사x", false)]        // 군더더기 세 글자
    [InlineData("별빛기사", "달빛기시", false)]           // 두 글자 틀림 (여섯 글자 미만)
    [InlineData("달빛아래기사", "달빚아래기시", true)]    // 여섯 글자 넘으면 두 글자까지
    [InlineData("달빛아래기사", "달빚아래가시", false)]
    [InlineData("루나", "루나", true)]
    [InlineData("루나", "루니", false)]                   // 두 글자 이름은 똑같을 때만
    [InlineData("루나", "루나틱", false)]
    [InlineData("", "루나", false)]
    [InlineData("루나", "", false)]
    public void 적은_이름과_읽은_글자가_같은_사람인가(string want, string read, bool same)
    {
        Assert.Equal(same, NameMatch.IsSame(want, read));
    }
}
