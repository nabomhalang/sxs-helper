using System.Text.Json.Serialization;

namespace Sxs.Core.Layout;

/// <summary>화면 위의 네모 (창 · 모니터에서 쓸 수 있는 자리). 단위는 부르는 쪽이 하나로 맞춘다.</summary>
public readonly record struct Area(double X, double Y, double Width, double Height)
{
    [JsonIgnore]
    public double Right => X + Width;

    [JsonIgnore]
    public double Bottom => Y + Height;

    public double Overlap(Area other) =>
        Math.Max(0, Math.Min(Right, other.Right) - Math.Max(X, other.X)) * Math.Max(0, Math.Min(Bottom, other.Bottom) - Math.Max(Y, other.Y));
}

/// <summary>창 크기 · 자리 · 작은 창 (settings.json 의 window).</summary>
public sealed record WindowSettings
{
    /// <summary>마지막 자리 · 크기 (보이는 창 · 최대화하기 전 값). 없으면 처음 켠 것.</summary>
    public Area? Main { get; init; }

    public bool Maximized { get; init; }

    /// <summary>작은 창을 끌어다 둔 자리 (왼쪽 위).</summary>
    public Area? Mini { get; init; }

    /// <summary>최소화하면 작은 창을 띄운다. 처음엔 꺼져 있다.</summary>
    public bool MiniOnMinimize { get; init; }
}

/// <summary>창을 어디에 놓나: 적어 둔 자리가 지금 모니터들 안에 보이게.</summary>
public static class WindowPlace
{
    private const double Edge = 4, MiniEdge = 16;

    /// <param name="saved">적어 둔 자리 (없으면 main 한가운데)</param>
    /// <param name="screens">모니터마다 쓸 수 있는 자리 (작업 표시줄 · 메뉴 막대 빼고 · 첫째가 주 모니터)</param>
    public static Area Open(Area? saved, double width, double height, double minWidth, double minHeight, IReadOnlyList<Area> screens)
    {
        var box = saved is { } s && Sane(s) ? s : new Area(double.NaN, double.NaN, width, height);
        var screen = double.IsNaN(box.X) ? null : Holding(box, screens);
        var room = screen ?? screens[0];
        double w = Math.Clamp(box.Width, minWidth, Math.Max(minWidth, room.Width - Edge * 2)), h = Math.Clamp(box.Height, minHeight, Math.Max(minHeight, room.Height - Edge * 2));
        return screen is null
            ? new Area(room.X + (room.Width - w) / 2, room.Y + (room.Height - h) / 2, w, h)
            : Inside(new Area(box.X, box.Y, w, h), room);
    }

    /// <summary>작은 창 자리: 끌어다 둔 곳 · 없으면 큰 창이 있던 모니터의 오른쪽 위.</summary>
    public static Area Mini(Area? saved, Area? main, double width, double height, IReadOnlyList<Area> screens)
    {
        if (saved is { } s && double.IsFinite(s.X) && double.IsFinite(s.Y))
        {
            var box = new Area(s.X, s.Y, width, height);
            if (Holding(box, screens) is { } on) return Inside(box, on);
        }
        var room = main is { } m && Holding(m, screens) is { } same ? same : screens[0];
        return new Area(room.Right - width - MiniEdge, room.Y + MiniEdge, width, height);
    }

    /// <summary>그 창이 (잡아서 옮길 수 있을 만큼) 걸쳐 있는 모니터. 여럿이면 가장 많이 걸친 곳.</summary>
    private static Area? Holding(Area box, IReadOnlyList<Area> screens)
    {
        Area? best = null;
        double most = Math.Min(60 * 40, box.Width * box.Height / 3);
        foreach (var screen in screens)
            if (screen.Overlap(box) is var shared && shared >= most) (best, most) = (screen, shared);
        return best;
    }

    private static Area Inside(Area box, Area room) => box with
    {
        X = Math.Max(room.X, Math.Min(box.X, room.Right - box.Width)),
        Y = Math.Max(room.Y, Math.Min(box.Y, room.Bottom - box.Height)),
    };

    private static bool Sane(Area a) => double.IsFinite(a.X) && double.IsFinite(a.Y) && a.Width is > 0 and < 20000 && a.Height is > 0 and < 20000;
}
