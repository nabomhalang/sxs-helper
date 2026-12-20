using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Sxs.Core.Layout;
using Sxs.Windows.Desktop;

namespace Sxs.App;

/// <summary>창 폭에 따라 칸을 다시 놓는다 (표는 <see cref="WindowShape"/>) · 창 크기를 바꾸고 · 크기와 자리를 기억한다.</summary>
public partial class MainWindow
{
    private const double Shade = 14;                            // 둘레의 그림자 자리 (XAML 의 Root)
    private const double Grip = 5;                              // 보이는 창 안쪽에서 크기를 잡을 수 있는 폭
    private const double SideWidth = 204, RailWidth = 62;

    private static readonly Geometry MaximizeIcon = Geometry.Parse("M6.5,5 H13.5 A1.5,1.5 0 0 1 15,6.5 V13.5 A1.5,1.5 0 0 1 13.5,15 H6.5 A1.5,1.5 0 0 1 5,13.5 V6.5 A1.5,1.5 0 0 1 6.5,5 Z"),
        RestoreIcon = Geometry.Parse("M5.5,7.5 H11.5 A1,1 0 0 1 12.5,8.5 V14.5 A1,1 0 0 1 11.5,15.5 H5.5 A1,1 0 0 1 4.5,14.5 V8.5 A1,1 0 0 1 5.5,7.5 Z M7.8,4.5 H13.7 A1.8,1.8 0 0 1 15.5,6.3 V12.2");

    private WindowShape? _shape;
    private DispatcherTimer? _placeLater;   // 끌고 있는 동안에는 적지 않는다
    private Point? _grabbed;                // 최대화된 창의 제목 줄을 잡은 자리

    private void InitLayout()
    {
        MinWidth = WindowShape.MinWidth + 2 * Shade;
        MinHeight = WindowShape.MinHeight + 2 * Shade;
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0,
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
            ResizeBorderThickness = new Thickness(Shade + Grip),
        });
        foreach (var bar in new FrameworkElement[] { TitleBar, Brand })
        {
            bar.MouseLeftButtonDown += OnTitleDown;
            bar.MouseMove += OnTitleMove;
            bar.MouseLeftButtonUp += (_, _) => _grabbed = null;
        }
        MaxBtn.Click += (_, _) => ToggleMaximized();
        StateChanged += (_, _) =>
        {
            FitFrame();
            PlaceLater();
        };
        Root.SizeChanged += (_, _) => FitLayout(Root.ActualWidth, Root.ActualHeight);
        SizeChanged += (_, _) => PlaceLater();
        LocationChanged += (_, _) => PlaceLater();
        foreach (var page in new[] { PageDungeon, PageBlack, PageHomework, PageMap, PageCalc }) page.PreviewMouseWheel += OnPageWheel;
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle)?.AddHook((IntPtr hwnd, int message, IntPtr _, IntPtr info, ref bool _) =>
            {
                if (message == WindowFrame.WmGetMinMaxInfo) WindowFrame.FitMaximized(hwnd, info);
                return IntPtr.Zero;
            });
            PlaceWindow();
        };
        FitLayout(Width - 2 * Shade, Height - 2 * Shade);
    }

    internal string DescribeLayout() =>
        $"rail={_shape!.Rail} narrow={_shape.Narrow} wide={_shape.Wide} side={Body.ColumnDefinitions[0].Width.Value} columns={DungeonSplit.ColumnDefinitions.Count}/{SettingsPanel.ColumnDefinitions.Count} page={PageDungeon.VerticalScrollBarVisibility} inner={SettingsScroll.VerticalScrollBarVisibility}";

    /// <param name="width">보이는 창의 폭 (그림자 자리 빼고).</param>
    internal void FitLayout(double width, double height)
    {
        var shape = WindowShape.Of(width);
        if (shape.Narrow) GatherMapBox.Height = WindowShape.MapHeight(height);
        if (ReferenceEquals(shape, _shape)) return;
        _shape = shape;

        Arrange(StatusSplit, shape.Status);
        Arrange(DungeonSplit, shape.Dungeon);
        Arrange(SettingsPanel, shape.Options);
        Arrange(BlackBody, shape.Black);
        Arrange(HomeworkBody, shape.Homework);
        Arrange(HwSideBody, shape.Today);
        Arrange(MapSite, shape.Gather);
        Arrange(MapScreens, shape.Screens);
        foreach (var calc in new[] { CalcExp, CalcServer, CalcStar }) Arrange(calc, shape.Calc);
        Arrange(ChatBody, shape.Forms);
        Arrange(SettingsBody, shape.Forms);

        // 좁으면 화면째 굴리고, 아니면 칸마다 굴린다
        foreach (var page in new[] { PageDungeon, PageBlack, PageHomework, PageMap, PageCalc })
        {
            bool whole = ReferenceEquals(page, PageCalc) ? shape.Calc.Stacked : shape.Narrow;
            page.VerticalScrollBarVisibility = whole ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            if (!whole) page.ScrollToTop();
        }
        foreach (var part in new[] { SettingsScroll, BlockedScroll, SeenScroll, HwScroll, HwSide, GatherPanel, MapNowScroll, MapScroll })
            part.VerticalScrollBarVisibility = shape.Narrow ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        LogScroll.MaxHeight = shape.Narrow ? 320 : double.PositiveInfinity;
        if (!shape.Narrow) GatherMapBox.Height = double.NaN;
        // 칸마다 굴릴 때는 굴림 막대 자리를 남긴다
        ((FrameworkElement)GatherPanel.Content).Margin = new Thickness(0, 0, shape.Narrow ? 0 : 8, 0);
        foreach (var part in new[] { CalcExpLeft, CalcExpRight, CalcServerLeft, CalcServerRight, CalcStarLeft, CalcStarRight })
        {
            part.VerticalScrollBarVisibility = shape.Calc.Stacked ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            ((FrameworkElement)part.Content).Margin = new Thickness(0, 0, shape.Calc.Stacked ? 0 : 8, 0);
        }
        // 왕국 고르기: 좁으면 탭 아래 줄로
        Grid.SetRow(GatherKingdomBox, shape.Narrow ? 1 : 0);
        GatherKingdomBox.HorizontalAlignment = shape.Narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        GatherKingdomBox.Margin = new Thickness(0, shape.Narrow ? 10 : 0, 0, 0);

        FitMenu(shape.Rail);
        // 좁으면 굴림 막대가 칸 위에 겹치지 않게 오른쪽에 자리를 남긴다
        var lane = new Thickness(0, 0, shape.Narrow ? 10 : 0, 0);
        Pages.Margin = shape.Narrow ? new Thickness(16, 8, 4, 8) : new Thickness(24, 8, 16, 8);
        foreach (var body in new[] { TitleBar, DungeonBody, BlackBody, HomeworkBody, MapBody, ChatBody, SettingsBody }) body.Margin = lane;
        CalcBody.Margin = new Thickness(0, 0, shape.Calc.Stacked ? 10 : 0, 0);
        UpdatedBanner.Margin = new Thickness(0, 0, lane.Right, 16);
    }

    /// <summary>왼쪽 메뉴: 글자까지 · 아이콘만 (그때는 마우스를 올리면 이름이 뜬다).</summary>
    private void FitMenu(bool rail)
    {
        static Visibility Show(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;
        Body.ColumnDefinitions[0].Width = new GridLength(rail ? RailWidth : SideWidth);
        Brand.Visibility = EmuHead.Visibility = EmuName.Visibility = LdText.Visibility = LdDot.Visibility = RailText.Visibility = Show(!rail);
        EmuIcon.Visibility = Show(rail);
        NavPanel.Margin = new Thickness(0, rail ? 4 : 18, 0, 0);
        foreach (var item in NavPanel.Children.OfType<RadioButton>())
        {
            var row = item.Content as StackPanel ?? ((Grid)item.Content).Children.OfType<StackPanel>().First();
            row.HorizontalAlignment = rail ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            row.Children.OfType<TextBlock>().First().Visibility = Show(!rail);
            item.ToolTip = rail ? AutomationProperties.GetName(item) : null;
        }
        NavSettingsDot.VerticalAlignment = rail ? VerticalAlignment.Top : VerticalAlignment.Center;
        EmuPanel.HorizontalAlignment = rail ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        EmuPanel.Margin = rail ? new Thickness(0, 0, 0, 4) : new Thickness(10, 0, 8, 0);
        RailBox.Padding = new Thickness(rail ? 0 : 12, 0, rail ? 0 : 12, 0);
        ((Grid)RailBox.Child).HorizontalAlignment = rail ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        RailDot.Margin = new Thickness(0, 0, rail ? 0 : 8, 0);
        if (_acctRail != rail)
        {
            _acctRail = rail;
            RenderAccounts();
        }
    }

    /// <summary>두 칸(첫째 · 둘째)을 나란히 두거나 한 줄로 세운다.</summary>
    private static void Arrange(Grid grid, Split split)
    {
        static ColumnDefinition Column(Track t) => new() { Width = new GridLength(t.Size, t.Share ? GridUnitType.Star : GridUnitType.Pixel), MinWidth = t.Min, MaxWidth = t.Max };
        UIElement left = grid.Children[0], right = grid.Children[1];
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();
        if (split.Stacked)
            foreach (var height in new[] { GridLength.Auto, new GridLength(split.Gap), GridLength.Auto }) grid.RowDefinitions.Add(new RowDefinition { Height = height });
        else
            foreach (var column in new[] { Column(split.Left), new ColumnDefinition { Width = new GridLength(split.Gap) }, Column(split.Right) }) grid.ColumnDefinitions.Add(column);
        Grid.SetColumn(right, split.Stacked ? 0 : 2);
        Grid.SetRow(left, split is { Stacked: true, RightFirst: true } ? 2 : 0);
        Grid.SetRow(right, split is { Stacked: true, RightFirst: false } ? 2 : 0);
    }

    /// <summary>화면째 굴릴 때: 안쪽 칸이 휠을 먹고 안 굴러가는 일이 없게, 지도(크게 · 작게)와 기록(따로 굴림) 말고는 화면이 받는다.</summary>
    private void OnPageWheel(object sender, MouseWheelEventArgs e)
    {
        var page = (ScrollViewer)sender;
        if (page.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled || GatherMapBox.IsMouseOver) return;
        if (LogScroll.IsMouseOver && (e.Delta > 0 ? LogScroll.VerticalOffset > 0 : LogScroll.VerticalOffset < LogScroll.ScrollableHeight)) return;
        e.Handled = true;
        page.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = page });
    }

    // ---------- 제목 줄 · 최대화

    private void ToggleMaximized() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnTitleDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        if (e.ClickCount == 2)
        {
            _grabbed = null;
            ToggleMaximized();
        }
        else if (WindowState == WindowState.Maximized) _grabbed = e.GetPosition(this);
        else DragMove();
    }

    /// <summary>최대화된 창의 제목 줄을 끌면 원래 크기로 돌아오면서 마우스를 따라온다.</summary>
    private void OnTitleMove(object sender, MouseEventArgs e)
    {
        if (_grabbed is not { } from || e.LeftButton != MouseButtonState.Pressed || WindowState != WindowState.Maximized) return;
        var at = e.GetPosition(this);
        if (Math.Abs(at.X - from.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(at.Y - from.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _grabbed = null;
        double share = at.X / Math.Max(1, ActualWidth), width = RestoreBounds.Width;
        var (mouse, scale) = (WindowFrame.Mouse(), Scale);
        WindowState = WindowState.Normal;
        Left = mouse.X / scale - width * share;
        Top = mouse.Y / scale - at.Y - Shade;
        if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    /// <summary>최대화하면 그림자 자리 · 둥근 모서리를 없앤다 (화면 끝까지 쓴다).</summary>
    private void FitFrame()
    {
        if (WindowState == WindowState.Minimized) return;
        bool full = WindowState == WindowState.Maximized;
        Root.Margin = new Thickness(full ? 0 : Shade);
        Back.CornerRadius = Frame.CornerRadius = new CornerRadius(full ? 0 : 20);
        Frame.BorderThickness = new Thickness(full ? 0 : 1);
        if (WindowChrome.GetWindowChrome(this) is { } chrome) chrome.ResizeBorderThickness = new Thickness(full ? 0 : Shade + Grip);
        MaxIcon.Data = full ? RestoreIcon : MaximizeIcon;
        MaxBtn.ToolTip = full ? "이전 크기로" : "최대화";
        AutomationProperties.SetName(MaxBtn, full ? "이전 크기로" : "최대화");
    }

    // ---------- 크기 · 자리 (보이는 창 기준 — 그림자 자리 빼고)

    private double Scale => PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;

    private IReadOnlyList<Area> WorkAreas()
    {
        double scale = Scale;
        return [.. WindowFrame.WorkAreas().Select(a => new Area(a.X / scale, a.Y / scale, a.Width / scale, a.Height / scale))];
    }

    /// <summary>창이 뜰 때: 지난번 크기 · 자리로 (화면보다 크거나 그 모니터가 없으면 보이는 데로).</summary>
    private void PlaceWindow()
    {
        var screens = WorkAreas();
        if (screens.Count == 0) return;
        var at = WindowPlace.Open(_settings.Window.Main, Width - 2 * Shade, Height - 2 * Shade, WindowShape.MinWidth, WindowShape.MinHeight, screens);
        Width = at.Width + 2 * Shade;
        Height = at.Height + 2 * Shade;
        Left = at.X - Shade;
        Top = at.Y - Shade;
        if (_settings.Window.Maximized) WindowState = WindowState.Maximized;
    }

    /// <summary>최대화 · 최소화하기 전의 자리 (보이는 창 기준).</summary>
    private Area? NormalPlace() =>
        RestoreBounds is { IsEmpty: false } r ? new Area(Math.Round(r.X + Shade), Math.Round(r.Y + Shade), Math.Round(r.Width - 2 * Shade), Math.Round(r.Height - 2 * Shade)) : null;

    private void PlaceLater()
    {
        if (!IsVisible) return;
        if (_placeLater is null)
        {
            _placeLater = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            _placeLater.Tick += (_, _) => KeepPlace();
        }
        _placeLater.Stop();
        _placeLater.Start();
    }

    /// <summary>지금 크기 · 자리를 적어 둔다 (바뀌었을 때만).</summary>
    private void KeepPlace()
    {
        _placeLater?.Stop();
        if (NormalPlace() is not { } at) return;
        var next = _settings.Window with { Main = at, Maximized = WindowState == WindowState.Minimized ? _settings.Window.Maximized : WindowState == WindowState.Maximized };
        if (next != _settings.Window) Save(_settings with { Window = next });
    }
}
