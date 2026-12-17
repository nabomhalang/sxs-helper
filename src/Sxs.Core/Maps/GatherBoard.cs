namespace Sxs.Core.Maps;

/// <summary>칸마다 색 하나인 바탕 그림 (BGRA · 위에서 아래로). 바뀌면 새로 만든다 — 그리는 쪽은 같은 것이면 다시 안 만든다.</summary>
public sealed record GatherRaster(int Width, int Height, byte[] Pixels);

/// <summary>구역 경계선 한 토막 (칸 자리).</summary>
public readonly record struct GatherLine(int X1, int Y1, int X2, int Y2);

/// <summary>지도를 그리는 붓. 윈도우(WPF) · 맥(Avalonia)이 저마다 만들고, 무엇을 어디에 그릴지는 <see cref="GatherBoard"/> 가 정한다. 색은 0xAARRGGBB.</summary>
public interface IGatherPen
{
    /// <summary>칸이 또렷하게 (번지지 않게) 늘려 그린다.</summary>
    void Raster(GatherRaster image, double x, double y, double width, double height);

    /// <summary>칸 자리를 <paramref name="scale"/> 배 해서 (x, y) 만큼 옮겨 그린다.</summary>
    void Lines(IReadOnlyList<GatherLine> lines, double scale, double x, double y, uint color, double width);

    /// <summary>가운데가 (x, y) 인 굵은 글자. 둘레에 <paramref name="halo"/> 색을 두른다.</summary>
    void Text(string text, double x, double y, double size, uint color, uint halo);

    /// <summary>갈래마다 다른 모양: 보석 = 마름모 · 정제 광석 = 네모 · 나머지 = 동그라미.</summary>
    void Mark(GatherKind kind, double x, double y, double r, uint color, uint rim, double rimWidth);

    void Ring(double x, double y, double r, uint color, double width);

    /// <summary>재료 그림을 둥근 바탕 위에. 그림이 아직 없으면 아무것도 안 그리고 false.</summary>
    bool Icon(string icon, double x, double y, double size, uint back, uint rim);
}

/// <summary>가리킨 채집 자리.</summary>
public sealed record GatherHit(GatherLayer Layer, GatherSpot Spot);

/// <summary>
/// 채집 지도 판: 어느 왕국 · 어느 재료 · 어느 구역을 어디서부터 얼마나 크게 보는지. 창을 모른다 — 창은 크기와 마우스를 넘기고 그려 달라고만 한다.
/// </summary>
public sealed class GatherBoard
{
    private const double MaxScale = 44, IconScale = 11;
    private readonly HashSet<GatherKind> _off = [];
    private readonly Dictionary<int, List<GatherLine>> _borders = [];
    private readonly Dictionary<int, (int Area, double X, double Y)[]> _labels = [];
    private GatherRaster? _raster;
    private double _s = 1, _x, _y, _w = 1, _h = 1;
    private bool _fitted = true;

    public GatherKingdom? Kingdom { get; private set; }

    /// <summary>골라 본 구역 (없으면 -1 = 왕국 전체).</summary>
    public int Area { get; private set; } = -1;

    public GatherHit? Hover { get; private set; }

    /// <summary>끈 갈래.</summary>
    public IReadOnlyCollection<GatherKind> Off => _off;

    /// <summary>다시 그려야 한다.</summary>
    public event Action? Dirty;

    public static uint ColorOf(GatherKind kind) => kind switch
    {
        GatherKind.Gem => 0xFFC49BFF,
        GatherKind.Rare => 0xFF63D47A,
        GatherKind.Epic => 0xFF6DB5FF,
        GatherKind.Legendary => 0xFFFFB04D,
        _ => 0xFFF08CC0,
    };

    // ---------- 고르기

    public void Show(GatherKingdom kingdom)
    {
        Kingdom = kingdom;
        Area = -1;
        Hover = null;
        _raster = null;
        Fit();
    }

    public bool IsOn(GatherKind kind) => !_off.Contains(kind);

    public void Turn(GatherKind kind, bool on)
    {
        if (on ? !_off.Remove(kind) : !_off.Add(kind)) return;
        Hover = null;
        _raster = null;
        Dirty?.Invoke();
    }

    /// <summary>구역 하나만 크게 (-1 = 왕국 전체).</summary>
    public void Focus(int area)
    {
        if (Kingdom is null) return;
        Area = area >= 0 && area < Kingdom.Areas.Count ? area : -1;
        Hover = null;
        _raster = null;
        Fit();
    }

    /// <summary>켠 재료의 채집 자리 수 (구역 -1 = 왕국 전체).</summary>
    public int Count(int area) => Kingdom?.Layers.Where(l => IsOn(l.Kind)).Sum(l => l.Spots.Count(s => area < 0 || s.Area == area)) ?? 0;

    /// <summary>채집 자리가 있는 구역을 많은 차례로.</summary>
    public IReadOnlyList<(int Area, int Count)> Areas() =>
        Kingdom is null ? [] : [.. Enumerable.Range(0, Kingdom.Areas.Count).Select(a => (Area: a, Count: Count(a))).Where(a => a.Count > 0).OrderByDescending(a => a.Count).ThenBy(a => a.Area)];

    // ---------- 보는 자리

    public void Resize(double width, double height)
    {
        if (width < 1 || height < 1 || (width == _w && height == _h)) return;
        double dx = (width - _w) / 2, dy = (height - _h) / 2;
        (_w, _h) = (width, height);
        if (_fitted) { Fit(); return; }
        Place(_s, _x + dx, _y + dy);
    }

    /// <summary>고른 구역(없으면 왕국 전체)이 꽉 차게.</summary>
    public void Fit()
    {
        if (Kingdom is not { } k) return;
        var (left, top, right, bottom) = Bounds(k, Area);
        double pad = Area < 0 ? 1.5 : 4, w = right - left + pad * 2, h = bottom - top + pad * 2;
        _s = Math.Min(Math.Min(_w / w, _h / h), MaxScale);
        _x = _w / 2 - (left + right) / 2.0 * _s;
        _y = _h / 2 - (top + bottom) / 2.0 * _s;
        _fitted = true;
        Dirty?.Invoke();
    }

    public void Pan(double dx, double dy) => Place(_s, _x + dx, _y + dy);

    /// <summary>(x, y) 밑에 있던 칸이 그 자리에 남게 키우거나 줄인다.</summary>
    public void Zoom(double factor, double x, double y)
    {
        double s = Math.Clamp(_s * factor, Math.Min(WholeScale() * 0.9, MaxScale), MaxScale), f = s / _s;
        Place(s, x - (x - _x) * f, y - (y - _y) * f);
    }

    /// <summary>휠 한 칸(1) 을 굴린 만큼.</summary>
    public void Wheel(double notches, double x, double y) => Zoom(Math.Pow(1.25, Math.Clamp(notches, -4, 4)), x, y);

    /// <summary>단추로: 가운데를 두고.</summary>
    public void ZoomStep(bool closer) => Zoom(closer ? 1.6 : 1 / 1.6, _w / 2, _h / 2);

    private double WholeScale() => Kingdom is { } k ? Math.Min(_w / (k.Width + 3), _h / (k.Height + 3)) : 1;

    private void Place(double s, double x, double y)
    {
        if (Kingdom is not { } k) return;
        // 지도를 창 밖으로 잃어버리지 않게: 화면 가운데에는 늘 지도의 어딘가가 온다
        (_s, _x, _y) = (s, Math.Clamp(x, _w / 2 - k.Width * s, _w / 2), Math.Clamp(y, _h / 2 - k.Height * s, _h / 2));
        _fitted = false;
        Dirty?.Invoke();
    }

    private static (int Left, int Top, int Right, int Bottom) Bounds(GatherKingdom k, int area)
    {
        if (area < 0) return (0, 0, k.Width, k.Height);
        int left = k.Width, top = k.Height, right = 0, bottom = 0;
        for (int i = 0; i < k.AreaAt.Length; i++)
        {
            if (k.AreaAt[i] != area) continue;
            int x = i % k.Width, y = i / k.Width;
            (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
        }
        return left < right ? (left, top, right, bottom) : (0, 0, k.Width, k.Height);
    }

    /// <summary>칸 한가운데의 화면 자리.</summary>
    public (double X, double Y) At(GatherSpot spot) => (_x + (spot.X + 0.5) * _s, _y + (spot.Y + 0.5) * _s);

    /// <summary>보는 자리를 한 줄로 (시험할 때).</summary>
    public string Describe() => FormattableString.Invariant($"{Kingdom?.Id}/{Area} x{_s:0.00} {_x:0},{_y:0}");

    // ---------- 마우스

    /// <summary>마우스가 움직였다. 가리킨 자리가 바뀌었으면 true.</summary>
    public bool Point(double x, double y)
    {
        var hit = Find(x, y);
        if (hit == Hover) return false;
        Hover = hit;
        Dirty?.Invoke();
        return true;
    }

    public void Leave()
    {
        if (Hover is null) return;
        Hover = null;
        Dirty?.Invoke();
    }

    /// <summary>눌렀다: 채집 자리면 그대로 두고(창이 설명을 보인다), 구역이면 그 구역을 크게. 이미 고른 구역을 또 누르면 그대로.</summary>
    /// <returns>구역이 바뀌었나</returns>
    public bool Tap(double x, double y)
    {
        Point(x, y);
        if (Hover is not null || Kingdom is not { } k) return false;
        int cx = (int)Math.Floor((x - _x) / _s), cy = (int)Math.Floor((y - _y) / _s);
        int area = cx >= 0 && cy >= 0 && cx < k.Width && cy < k.Height ? k.AreaAt[cy * k.Width + cx] : -1;
        if (area < 0 || area == Area) return false;
        Focus(area);
        return true;
    }

    private GatherHit? Find(double x, double y)
    {
        GatherHit? best = null;
        double near = Math.Max(11, _s * 0.9);
        foreach (var layer in Kingdom?.Layers ?? [])
        {
            if (!IsOn(layer.Kind)) continue;
            foreach (var spot in layer.Spots)
            {
                if (Area >= 0 && spot.Area != Area) continue;
                var (sx, sy) = At(spot);
                double d = Math.Sqrt((sx - x) * (sx - x) + (sy - y) * (sy - y));
                if (d < near) (near, best) = (d, new GatherHit(layer, spot));
            }
        }
        return best;
    }

    // ---------- 그리기

    private const uint Back = 0xFF1B1B1F, Ink = 0xFFF5F5F7;

    public void Paint(IGatherPen pen)
    {
        if (Kingdom is not { } k) return;
        pen.Raster(_raster ??= Render(k), _x, _y, k.Width * _s, k.Height * _s);
        pen.Lines(Borders(k), _s, _x, _y, 0x66FFFFFF, _s > 6 ? 1.5 : 1);

        double size = Math.Clamp(_s * 3.4, 11, 22);
        foreach (var (area, cx, cy) in Labels(k))
        {
            double x = _x + cx * _s, y = _y + cy * _s;
            if (!Seen(x, y)) continue;
            uint fade = Area >= 0 && area != Area ? 0x66u : 0xD9u;
            pen.Text(GatherNames.AreaNumber(k, area)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? k.Areas[area], x, y, size, fade << 24 | (Ink & 0xFFFFFF), fade << 24 | (Back & 0xFFFFFF));
        }

        double r = Math.Clamp(_s * 0.7, 3.6, 9);
        foreach (var layer in k.Layers)
        {
            if (!IsOn(layer.Kind)) continue;
            uint color = ColorOf(layer.Kind);
            foreach (var spot in layer.Spots)
            {
                var (x, y) = At(spot);
                if (!Seen(x, y)) continue;
                bool away = Area >= 0 && spot.Area != Area;
                if (!away && _s >= IconScale && layer.Icon is { } icon && pen.Icon(icon, x, y, Math.Min(_s * 1.7, 34), 0xFF2A2A2F, color)) continue;
                pen.Mark(layer.Kind, x, y, r, away ? 0x40000000 | (color & 0xFFFFFF) : color, away ? 0 : Back, Math.Max(1, r * 0.26));
            }
        }
        if (Hover is { } hover)
        {
            var (x, y) = At(hover.Spot);
            pen.Ring(x, y, _s >= IconScale && hover.Layer.Icon is not null ? Math.Min(_s * 1.7, 34) * 0.62 + 4 : r + 5, Ink, 2);
        }
    }

    private bool Seen(double x, double y) => x > -30 && y > -30 && x < _w + 30 && y < _h + 30;

    /// <summary>땅 색 · 켠 재료가 다시 나는 곳만 밝게 · 구역을 골랐으면 나머지를 더 어둡게.</summary>
    private GatherRaster Render(GatherKingdom k)
    {
        var on = k.Layers.Where(l => IsOn(l.Kind)).ToList();
        var pixels = new byte[k.Width * k.Height * 4];
        for (int i = 0; i < k.Ground.Length; i++)
        {
            if (GroundColor(k.Ground[i]) is not { } color) continue;
            // 켠 재료가 안 나는 곳은 어둡게 · 하나만 켰으면 나는 곳에 그 재료 색을 옅게
            if (on.Count > 0 && !on.Any(l => l.Zone[i])) color = Mix(color, Back, 0.5);
            else if (on.Count == 1) color = Mix(color, ColorOf(on[0].Kind), 0.16);
            if (Area >= 0 && k.AreaAt[i] != Area) color = Mix(color, Back, 0.62);
            pixels[i * 4] = (byte)color;
            pixels[i * 4 + 1] = (byte)(color >> 8);
            pixels[i * 4 + 2] = (byte)(color >> 16);
            pixels[i * 4 + 3] = 255;
        }
        return new GatherRaster(k.Width, k.Height, pixels);
    }

    private static uint? GroundColor(char ground) => ground switch
    {
        ' ' => null,
        't' => 0xFF2F5A43,      // 나무
        'h' => 0xFF62543F,      // 언덕
        'w' => 0xFF235A8C,      // 물
        's' => 0xFF3A7CA6,      // 얕은 물
        'b' => 0xFF66666F,      // 바위
        'g' => 0xFF4D4D57,      // 그 밖에 못 가는 곳
        'W' => 0xFF77777F,      // 벽
        _ => 0xFF444857,        // 땅 (모르는 글자도)
    };

    private static uint Mix(uint a, uint b, double t)
    {
        uint Part(int shift) => (uint)Math.Round(((a >> shift) & 255) * (1 - t) + ((b >> shift) & 255) * t) << shift;
        return 0xFF000000 | Part(16) | Part(8) | Part(0);
    }

    /// <summary>구역이 갈리는 자리의 선. 한 줄로 이어지는 토막은 하나로 잇는다 (그릴 것이 줄게).</summary>
    private List<GatherLine> Borders(GatherKingdom k)
    {
        if (_borders.TryGetValue(k.Id, out var done)) return done;
        int A(int x, int y) => x < 0 || y < 0 || x >= k.Width || y >= k.Height ? -1 : k.AreaAt[y * k.Width + x];
        var lines = new List<GatherLine>();
        for (int x = 0; x <= k.Width; x++)
            for (int y = 0, from = -1; y <= k.Height; y++)
            {
                bool split = y < k.Height && A(x - 1, y) != A(x, y);
                if (split && from < 0) from = y;
                else if (!split && from >= 0) { lines.Add(new GatherLine(x, from, x, y)); from = -1; }
            }
        for (int y = 0; y <= k.Height; y++)
            for (int x = 0, from = -1; x <= k.Width; x++)
            {
                bool split = x < k.Width && A(x, y - 1) != A(x, y);
                if (split && from < 0) from = x;
                else if (!split && from >= 0) { lines.Add(new GatherLine(from, y, x, y)); from = -1; }
            }
        return _borders[k.Id] = lines;
    }

    /// <summary>구역 번호 자리: 구역의 한가운데에서 가장 가까운 그 구역의 칸 (가운데가 빈 구역도 번호가 안에 오게).</summary>
    private (int Area, double X, double Y)[] Labels(GatherKingdom k)
    {
        if (_labels.TryGetValue(k.Id, out var done)) return done;
        var found = new List<(int, double, double)>();
        foreach (var cells in k.AreaAt.Select((area, i) => (Area: area, X: i % k.Width, Y: i / k.Width)).Where(c => c.Area >= 0).GroupBy(c => c.Area))
        {
            double mx = cells.Average(c => c.X), my = cells.Average(c => c.Y);
            var (_, x, y) = cells.MinBy(c => (c.X - mx) * (c.X - mx) + (c.Y - my) * (c.Y - my));
            found.Add((cells.Key, x + 0.5, y + 0.5));
        }
        return _labels[k.Id] = [.. found.OrderBy(f => f.Item1)];
    }
}
