using Sxs.Core;
using Sxs.Core.Layout;
using Sxs.Core.Run;

namespace Sxs.Tests;

/// <summary>창 폭마다 놓는 법 · 창 자리 기억 · 작은 창에 보이는 말.</summary>
public class WindowLayoutTests
{
    private static readonly Area Main = new(0, 0, 1920, 1040), Second = new(1920, 0, 1280, 984);

    [Theory]
    [InlineData(480, true, true, false)]
    [InlineData(719.9, true, true, false)]
    [InlineData(720, true, false, false)]
    [InlineData(899.9, true, false, false)]
    [InlineData(900, false, false, false)]
    [InlineData(1359.9, false, false, false)]
    [InlineData(1360, false, false, true)]
    [InlineData(3840, false, false, true)]
    public void 폭마다_놓는_법(double width, bool rail, bool narrow, bool wide)
    {
        var shape = WindowShape.Of(width);
        Assert.Equal((rail, narrow, wide), (shape.Rail, shape.Narrow, shape.Wide));
        Assert.Same(shape, WindowShape.Of(width));      // 같은 모양이면 다시 안 놓는다
        Assert.All(new[] { shape.Status, shape.Dungeon, shape.Black, shape.Homework, shape.Gather, shape.Screens, shape.Forms }, s => Assert.Equal(narrow, s.Stacked));
        Assert.Equal(rail, shape.Calc.Stacked);     // 달력 · 레벨 표는 메뉴 글자가 나오는 폭부터 두 칸
    }

    /// <summary>그 모양이 시작하는 가장 좁은 폭에서도 두 칸의 최소 폭이 들어가야 오른쪽이 안 잘린다.</summary>
    [Theory]
    [InlineData(720, 76)]
    [InlineData(900, 204)]
    [InlineData(1360, 204)]
    public void 두_칸이_창_안에_들어간다(double width, double side)
    {
        var shape = WindowShape.Of(width);
        double room = width - 14 - side - 24 - 16;
        foreach (var split in new[] { shape.Dungeon, shape.Black, shape.Homework, shape.Screens, shape.Forms }.Concat(shape.Calc.Stacked ? [] : [shape.Calc]))
            Assert.True(split.Left.Min + split.Gap + split.Right.Min <= room, $"{split} > {room}");
        foreach (var split in new[] { shape.Status, shape.Gather })
            Assert.True(split.Right.Size + split.Gap + 200 <= room, $"{split} > {room}");
        if (!shape.Options.Stacked) Assert.True((shape.Dungeon.Left.Min - shape.Options.Gap) / 2 >= 368);       // 던전 넷이 한 줄에
    }

    [Theory]
    [InlineData(460, 250)]
    [InlineData(640, 350)]
    [InlineData(2000, 620)]
    public void 좁을_때_지도_높이(double window, double map) => Assert.Equal(map, WindowShape.MapHeight(window));

    [Fact]
    public void 처음_켜면_한가운데() =>
        Assert.Equal(new Area(434, 124, 1052, 792), WindowPlace.Open(null, 1052, 792, 480, 460, [Main]));

    [Fact]
    public void 화면이_작으면_줄여서() =>
        Assert.Equal(new Area(4, 4, 1016, 720), WindowPlace.Open(null, 1052, 792, 480, 460, [new Area(0, 0, 1024, 728)]));

    [Fact]
    public void 적어_둔_자리로()
    {
        var saved = new Area(2000, 50, 900, 700);
        Assert.Equal(saved, WindowPlace.Open(saved, 1052, 792, 480, 460, [Main, Second]));
        // 둘째 모니터를 뺐으면 주 모니터 한가운데 (크기는 그대로)
        Assert.Equal(new Area(510, 170, 900, 700), WindowPlace.Open(saved, 1052, 792, 480, 460, [Main]));
    }

    [Fact]
    public void 삐져나간_창은_안으로()
    {
        Assert.Equal(new Area(1020, 340, 900, 700), WindowPlace.Open(new Area(1500, 800, 900, 700), 1052, 792, 480, 460, [Main]));
        Assert.Equal(new Area(0, 0, 900, 700), WindowPlace.Open(new Area(-300, -20, 900, 700), 1052, 792, 480, 460, [Main]));
        // 너무 작게 적혀 있어도 최소 크기로
        Assert.Equal(new Area(10, 10, 480, 460), WindowPlace.Open(new Area(10, 10, 100, 100), 1052, 792, 480, 460, [Main]));
    }

    [Fact]
    public void 망가진_값이면_처음처럼()
    {
        Assert.Equal(new Area(434, 124, 1052, 792), WindowPlace.Open(new Area(10, 10, 0, 500), 1052, 792, 480, 460, [Main]));
        Assert.Equal(new Area(434, 124, 1052, 792), WindowPlace.Open(new Area(10, double.NaN, 900, 500), 1052, 792, 480, 460, [Main]));
    }

    [Fact]
    public void 작은_창은_큰_창이_있던_모니터_오른쪽_위()
    {
        Assert.Equal(new Area(1552, 16, 352, 64), WindowPlace.Mini(null, new Area(100, 100, 900, 700), 352, 64, [Main, Second]));
        Assert.Equal(new Area(2832, 16, 352, 64), WindowPlace.Mini(null, new Area(2000, 50, 900, 700), 352, 64, [Main, Second]));
        Assert.Equal(new Area(1552, 16, 352, 64), WindowPlace.Mini(null, null, 352, 64, [Main]));
    }

    [Fact]
    public void 작은_창은_옮겨_둔_자리로()
    {
        Assert.Equal(new Area(2500, 900, 352, 64), WindowPlace.Mini(new Area(2500, 900, 352, 64), null, 352, 64, [Main, Second]));
        // 그 모니터가 없어졌으면 처음 자리로 · 조금 삐져나갔으면 안으로
        Assert.Equal(new Area(1552, 16, 352, 64), WindowPlace.Mini(new Area(2500, 900, 352, 64), null, 352, 64, [Main]));
        Assert.Equal(new Area(1568, 976, 352, 64), WindowPlace.Mini(new Area(1700, 990, 352, 64), null, 352, 64, [Main]));
    }

    [Fact]
    public void 창_설정은_적고_다시_읽는다()
    {
        var dir = Directory.CreateTempSubdirectory("sxs-window").FullName;
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"));
            var window = new WindowSettings { Main = new Area(10, 20, 900, 700), Maximized = true, Mini = new Area(5, 6, 352, 64), MiniOnMinimize = true };
            store.Save(store.Load() with { Window = window });
            string text = File.ReadAllText(Path.Combine(dir, "settings.json"));
            Assert.DoesNotContain("bottom", text, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(window, store.Load().Window);
            // 옛 설정(칸이 없음) · 손으로 null 을 적은 설정
            File.WriteAllText(Path.Combine(dir, "settings.json"), "{}");
            Assert.Equal(new WindowSettings(), store.Load().Window);
            File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"window\":null,\"Window\":null}");
            Assert.Equal(new WindowSettings(), store.Load().Window);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
