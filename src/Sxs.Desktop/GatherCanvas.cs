using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Sxs.Core.Maps;

namespace Sxs.Desktop;

/// <summary>채집 지도를 그리는 칸. 끌기 · 휠 · 벌리기 · 누르기를 <see cref="GatherBoard"/> 에 넘기고, 그려 달라는 것을 Avalonia 로 그린다.</summary>
internal sealed class GatherCanvas : Control, IGatherPen
{
    private readonly GatherBoard _board;
    private readonly Func<string, byte[]?> _icon;
    private readonly Dictionary<string, Bitmap?> _icons = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, IBrush> _brushes = [];
    private DrawingContext? _to;
    private (GatherRaster Of, WriteableBitmap Bitmap)? _raster;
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
        // 맥 트랙패드에서 두 손가락으로 벌리기
        AddHandler(Gestures.PointerTouchPadGestureMagnifyEvent, (_, e) =>
        {
            var at = e.GetPosition(this);
            _board.Zoom(1 + Math.Clamp(e.Delta.X, -0.5, 0.5), at.X, at.Y);
            Moved?.Invoke();
            e.Handled = true;
        });
    }

    /// <summary>새 그림이 왔다.</summary>
    public void IconArrived(string icon)
    {
        _icons.Remove(icon);
        InvalidateVisual();
    }

    // ---------- 마우스

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        (_down, _pressed, _dragging) = (_last = e.GetPosition(this), true, false);
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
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

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_pressed) return;
        bool dragged = _dragging;       // 붙잡은 것을 놓으면 OnPointerCaptureLost 가 먼저 와서 지운다
        _pressed = false;
        e.Pointer.Capture(null);
        SetDragging(false);
        if (dragged) return;
        var at = e.GetPosition(this);
        if (_board.Tap(at.X, at.Y)) AreaPicked?.Invoke();
        else Moved?.Invoke();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pressed = false;
        SetDragging(false);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _board.Leave();
        Moved?.Invoke();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var at = e.GetPosition(this);
        _board.Wheel(e.Delta.Y, at.X, at.Y);
        Moved?.Invoke();
        e.Handled = true;
    }

    private void SetDragging(bool on)
    {
        if (_dragging == on) return;
        _dragging = on;
        Cursor = on ? new Cursor(StandardCursorType.SizeAll) : Cursor.Default;
        if (!on) return;
        _board.Leave();
        Moved?.Invoke();
    }

    // ---------- 그리기

    public override void Render(DrawingContext context)
    {
        _to = context;
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));       // 빈 곳도 마우스를 받게
        _board.Paint(this);
        _to = null;
    }

    private IBrush Fill(uint color) => _brushes.TryGetValue(color, out var brush) ? brush : _brushes[color] = new SolidColorBrush(Color.FromUInt32(color)).ToImmutable();

    void IGatherPen.Raster(GatherRaster image, double x, double y, double width, double height)
    {
        if (_raster is not { } made || !ReferenceEquals(made.Of, image))
        {
            _raster?.Bitmap.Dispose();
            var bitmap = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
            using (var buffer = bitmap.Lock())
                for (int row = 0; row < image.Height; row++)
                    Marshal.Copy(image.Pixels, row * image.Width * 4, buffer.Address + row * buffer.RowBytes, image.Width * 4);
            _raster = made = (image, bitmap);
        }
        using (_to!.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
            _to!.DrawImage(made.Bitmap, new Rect(0, 0, image.Width, image.Height), new Rect(x, y, width, height));
    }

    void IGatherPen.Lines(IReadOnlyList<GatherLine> lines, double scale, double x, double y, uint color, double width)
    {
        if (_lines is not { } made || !ReferenceEquals(made.Of, lines))
        {
            var shape = new StreamGeometry();
            using (var open = shape.Open())
                foreach (var line in lines)
                {
                    open.BeginFigure(new Point(line.X1, line.Y1), false);
                    open.LineTo(new Point(line.X2, line.Y2));
                    open.EndFigure(false);
                }
            _lines = made = (lines, shape);
        }
        using (_to!.PushTransform(new Matrix(scale, 0, 0, scale, x, y)))
            _to!.DrawGeometry(null, new Pen(Fill(color), width / scale, lineCap: PenLineCap.Square), made.Shape);
    }

    void IGatherPen.Text(string text, double x, double y, double size, uint color, uint halo)
    {
        _face ??= new Typeface(Avalonia.Controls.Documents.TextElement.GetFontFamily(this), FontStyle.Normal, FontWeight.Bold);
        var made = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _face.Value, size, Fill(color));
        var at = new Point(x - made.Width / 2, y - made.Height / 2);
        if (made.BuildGeometry(at) is { } shape) _to!.DrawGeometry(null, new Pen(Fill(halo), 3.5, lineJoin: PenLineJoin.Round), shape);
        _to!.DrawText(made, at);
    }

    void IGatherPen.Mark(GatherKind kind, double x, double y, double r, uint color, uint rim, double rimWidth)
    {
        var pen = rim == 0 ? null : new Pen(Fill(rim), rimWidth);
        switch (kind)
        {
            case GatherKind.Gem:
                var shape = new StreamGeometry();
                using (var open = shape.Open())
                {
                    open.BeginFigure(new Point(x, y - r * 1.3), true);
                    open.LineTo(new Point(x + r * 1.1, y));
                    open.LineTo(new Point(x, y + r * 1.3));
                    open.LineTo(new Point(x - r * 1.1, y));
                    open.EndFigure(true);
                }
                _to!.DrawGeometry(Fill(color), pen, shape);
                break;
            case GatherKind.Refined:
                _to!.DrawRectangle(Fill(color), pen, new Rect(x - r * 0.9, y - r * 0.9, r * 1.8, r * 1.8), 1.5, 1.5);
                break;
            default:
                _to!.DrawEllipse(Fill(color), pen, new Point(x, y), r, r);
                break;
        }
    }

    void IGatherPen.Ring(double x, double y, double r, uint color, double width) => _to!.DrawEllipse(null, new Pen(Fill(color), width), new Point(x, y), r, r);

    bool IGatherPen.Icon(string icon, double x, double y, double size, uint back, uint rim)
    {
        if (Picture(icon) is not { } picture) return false;
        _to!.DrawEllipse(Fill(back), new Pen(Fill(rim), 2), new Point(x, y), size * 0.62, size * 0.62);
        double fit = size / Math.Max(picture.Size.Width, picture.Size.Height), w = picture.Size.Width * fit, h = picture.Size.Height * fit;
        using (_to!.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            _to!.DrawImage(picture, new Rect(x - w / 2, y - h / 2, w, h));
        return true;
    }

    /// <summary>재료 그림 (못 푸는 그림이면 없는 것으로).</summary>
    public Bitmap? Picture(string icon)
    {
        if (_icons.TryGetValue(icon, out var known)) return known;
        if (_icon(icon) is not { } body) return null;       // 아직 안 왔다 — 오면 IconArrived
        Bitmap? picture = null;
        try { picture = Bitmap.DecodeToWidth(new MemoryStream(body), 96, BitmapInterpolationMode.HighQuality); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or NotSupportedException) { }
        return _icons[icon] = picture;
    }
}
