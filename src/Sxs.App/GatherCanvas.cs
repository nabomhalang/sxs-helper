using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sxs.Core.Maps;

namespace Sxs.App;

/// <summary>채집 지도를 그리는 칸. 끌기 · 휠 · 누르기를 <see cref="GatherBoard"/> 에 넘기고, 그려 달라는 것을 WPF 로 그린다.</summary>
internal sealed class GatherCanvas : FrameworkElement, IGatherPen
{
    private readonly GatherBoard _board;
    private readonly Func<string, byte[]?> _icon;
    private readonly Dictionary<string, BitmapSource?> _icons = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, Brush> _brushes = [];
    private DrawingContext? _to;
    private (GatherRaster Of, BitmapSource Bitmap)? _raster;
    private (IReadOnlyList<GatherLine> Of, StreamGeometry Shape)? _lines;
    private Typeface? _face;
    private Point _down, _last;
    private bool _pressed, _dragging;

    /// <summary>가리킨 자리나 고른 구역이 바뀌었다.</summary>
    public event Action? Moved;

    /// <summary>눌러서 구역을 바꿨다.</summary>
    public event Action? AreaPicked;

    /// <param name="icon">재료 그림 (아직 없으면 null)</param>
    public GatherCanvas(GatherBoard board, Func<string, byte[]?> icon)
    {
        _board = board;
        _icon = icon;
        ClipToBounds = true;
        _board.Dirty += InvalidateVisual;
        SizeChanged += (_, e) => _board.Resize(e.NewSize.Width, e.NewSize.Height);
    }

    public static Color ColorOf(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    /// <summary>새 그림이 왔다.</summary>
    public void IconArrived(string icon)
    {
        _icons.Remove(icon);
        InvalidateVisual();
    }

    // ---------- 마우스

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        (_down, _pressed, _dragging) = (_last = e.GetPosition(this), true, false);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var at = e.GetPosition(this);
        if (_pressed && !_dragging && Math.Max(Math.Abs(at.X - _down.X), Math.Abs(at.Y - _down.Y)) > 4) SetDragging(true);
        if (_dragging)
        {
            _board.Pan(at.X - _last.X, at.Y - _last.Y);
            _last = at;
            return;
        }
        if (!_pressed && _board.Point(at.X, at.Y)) Moved?.Invoke();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_pressed) return;
        bool dragged = _dragging;       // 붙잡은 것을 놓으면 OnLostMouseCapture 가 먼저 와서 지운다
        _pressed = false;
        ReleaseMouseCapture();
        SetDragging(false);
        e.Handled = true;
        if (dragged) return;
        var at = e.GetPosition(this);
        if (_board.Tap(at.X, at.Y)) AreaPicked?.Invoke();
        else Moved?.Invoke();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _pressed = false;
        SetDragging(false);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _board.Leave();
        Moved?.Invoke();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var at = e.GetPosition(this);
        _board.Wheel(e.Delta / 120.0, at.X, at.Y);
        Moved?.Invoke();
        e.Handled = true;
    }

    private void SetDragging(bool on)
    {
        if (_dragging == on) return;
        _dragging = on;
        Cursor = on ? Cursors.SizeAll : null;
        if (!on) return;
        _board.Leave();
        Moved?.Invoke();
    }

    // ---------- 그리기

    protected override void OnRender(DrawingContext context)
    {
        _to = context;
        context.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));       // 빈 곳도 마우스를 받게
        _board.Paint(this);
        _to = null;
    }

    private Brush Fill(uint color)
    {
        if (_brushes.TryGetValue(color, out var known)) return known;
        var brush = new SolidColorBrush(ColorOf(color));
        brush.Freeze();
        return _brushes[color] = brush;
    }

    private Pen Line(uint color, double width, PenLineCap cap = PenLineCap.Flat)
    {
        var pen = new Pen(Fill(color), width) { StartLineCap = cap, EndLineCap = cap, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    /// <summary>그림 하나를 정한 방식으로 늘려 그린다 (칸 바탕은 또렷하게 · 재료 그림은 곱게).</summary>
    private void Stretch(BitmapSource bitmap, Rect to, BitmapScalingMode how)
    {
        var group = new DrawingGroup();
        RenderOptions.SetBitmapScalingMode(group, how);
        group.Children.Add(new ImageDrawing(bitmap, to));
        group.Freeze();
        _to!.DrawDrawing(group);
    }

    void IGatherPen.Raster(GatherRaster image, double x, double y, double width, double height)
    {
        if (_raster is not { } made || !ReferenceEquals(made.Of, image))
        {
            var bitmap = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgra32, null, image.Pixels, image.Width * 4);
            bitmap.Freeze();
            _raster = made = (image, bitmap);
        }
        Stretch(made.Bitmap, new Rect(x, y, width, height), BitmapScalingMode.NearestNeighbor);
    }

    void IGatherPen.Lines(IReadOnlyList<GatherLine> lines, double scale, double x, double y, uint color, double width)
    {
        if (_lines is not { } made || !ReferenceEquals(made.Of, lines))
        {
            var shape = new StreamGeometry();
            using (var open = shape.Open())
                foreach (var line in lines)
                {
                    open.BeginFigure(new Point(line.X1, line.Y1), false, false);
                    open.LineTo(new Point(line.X2, line.Y2), true, false);
                }
            shape.Freeze();
            _lines = made = (lines, shape);
        }
        _to!.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
        _to.DrawGeometry(null, Line(color, width / scale, PenLineCap.Square), made.Shape);
        _to.Pop();
    }

    void IGatherPen.Text(string text, double x, double y, double size, uint color, uint halo)
    {
        _face ??= new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var made = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _face, size, Fill(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var at = new Point(x - made.Width / 2, y - made.Height / 2);
        _to!.DrawGeometry(null, Line(halo, 3.5), made.BuildGeometry(at));
        _to.DrawText(made, at);
    }

    void IGatherPen.Mark(GatherKind kind, double x, double y, double r, uint color, uint rim, double rimWidth)
    {
        var pen = rim == 0 ? null : Line(rim, rimWidth);
        switch (kind)
        {
            case GatherKind.Gem:
                var shape = new StreamGeometry();
                using (var open = shape.Open())
                {
                    open.BeginFigure(new Point(x, y - r * 1.3), true, true);
                    open.PolyLineTo([new Point(x + r * 1.1, y), new Point(x, y + r * 1.3), new Point(x - r * 1.1, y)], true, true);
                }
                shape.Freeze();
                _to!.DrawGeometry(Fill(color), pen, shape);
                break;
            case GatherKind.Refined:
                _to!.DrawRoundedRectangle(Fill(color), pen, new Rect(x - r * 0.9, y - r * 0.9, r * 1.8, r * 1.8), 1.5, 1.5);
                break;
            default:
                _to!.DrawEllipse(Fill(color), pen, new Point(x, y), r, r);
                break;
        }
    }

    void IGatherPen.Ring(double x, double y, double r, uint color, double width) => _to!.DrawEllipse(null, Line(color, width), new Point(x, y), r, r);

    bool IGatherPen.Icon(string icon, double x, double y, double size, uint back, uint rim)
    {
        if (Picture(icon) is not { } picture) return false;
        _to!.DrawEllipse(Fill(back), Line(rim, 2), new Point(x, y), size * 0.62, size * 0.62);
        double fit = size / Math.Max(picture.PixelWidth, picture.PixelHeight), w = picture.PixelWidth * fit, h = picture.PixelHeight * fit;
        Stretch(picture, new Rect(x - w / 2, y - h / 2, w, h), BitmapScalingMode.HighQuality);
        return true;
    }

    /// <summary>재료 그림 (못 푸는 그림이면 없는 것으로).</summary>
    public BitmapSource? Picture(string icon)
    {
        if (_icons.TryGetValue(icon, out var known)) return known;
        if (_icon(icon) is not { } body) return null;       // 아직 안 왔다 — 오면 IconArrived
        BitmapImage? picture = null;
        try
        {
            picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.DecodePixelWidth = 96;
            picture.StreamSource = new MemoryStream(body);
            picture.EndInit();
            picture.Freeze();
        }
        catch (Exception e) when (e is NotSupportedException or IOException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException) { picture = null; }
        return _icons[icon] = picture;
    }
}
