using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using Sxs.Core.Layout;

namespace Sxs.Desktop;

/// <summary>창 폭에 따라 칸을 다시 놓는다 (표는 <see cref="WindowShape"/>) · 창 크기와 자리를 기억한다.</summary>
public partial class MainWindow
{
    private const double SideWidth = 204, RailWidth = 76;       // 맥은 빨 · 노 · 초 단추가 메뉴 판 위에 뜬다

    private WindowShape? _shape;
    private Area? _normal;                  // 최대화하기 전의 자리 · 크기
    private DispatcherTimer? _placeLater;   // 끌고 있는 동안에는 적지 않는다

    private void InitLayout()
    {
        SizeChanged += (_, e) =>
        {
            FitLayout(e.NewSize.Width, e.NewSize.Height);
            PlaceLater();
        };
        PositionChanged += (_, _) => PlaceLater();
        FitLayout(Width, Height);
    }

    internal string DescribeLayout() =>
        $"rail={_shape!.Rail} narrow={_shape.Narrow} wide={_shape.Wide} side={Body.ColumnDefinitions[0].Width.Value} columns={DungeonSplit.ColumnDefinitions.Count}/{SettingsPanel.ColumnDefinitions.Count} page={PageDungeon.VerticalScrollBarVisibility} inner={SettingsScroll.VerticalScrollBarVisibility}";

    private void FitLayout(double width, double height)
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
            if (!whole) page.Offset = default;
        }
        foreach (var part in new[] { SettingsScroll, BlockedScroll, SeenScroll, HwScroll, HwSide, GatherPanel, MapNowScroll, MapScroll })
            part.VerticalScrollBarVisibility = shape.Narrow ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        LogScroll.MaxHeight = shape.Narrow ? 320 : double.PositiveInfinity;
        if (!shape.Narrow) GatherMapBox.Height = double.NaN;
        // 칸마다 굴릴 때는 굴림 막대 자리를 남긴다
        ((Control)GatherPanel.Content!).Margin = new Thickness(0, 0, shape.Narrow ? 0 : 8, 0);
        foreach (var part in new[] { CalcExpLeft, CalcExpRight, CalcServerLeft, CalcServerRight, CalcStarLeft, CalcStarRight })
        {
            part.VerticalScrollBarVisibility = shape.Calc.Stacked ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            ((Control)part.Content!).Margin = new Thickness(0, 0, shape.Calc.Stacked ? 0 : 8, 0);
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
        Body.ColumnDefinitions[0].Width = new GridLength(rail ? RailWidth : SideWidth);
        Brand.IsVisible = EmuHead.IsVisible = EmuName.IsVisible = LdText.IsVisible = RailText.IsVisible = !rail;
        NavPanel.Margin = new Thickness(0, rail ? 4 : 18, 0, 0);
        foreach (var item in NavPanel.Children.OfType<RadioButton>())
        {
            var row = item.Content as StackPanel ?? ((Grid)item.Content!).Children.OfType<StackPanel>().First();
            row.HorizontalAlignment = rail ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            row.Children.OfType<TextBlock>().First().IsVisible = !rail;
            Tip(item, rail ? AutomationProperties.GetName(item) : null);
        }
        NavSettingsDot.VerticalAlignment = rail ? VerticalAlignment.Top : VerticalAlignment.Center;
        EmuPanel.HorizontalAlignment = rail ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        EmuPanel.Margin = rail ? new Thickness(0, 0, 0, 4) : new Thickness(10, 0, 8, 0);
        EmuIcon.IsVisible = rail;
        LdDot.IsVisible = !rail;
        RailBox.Padding = new Thickness(rail ? 0 : 12, 0);
        ((Grid)RailBox.Child!).HorizontalAlignment = rail ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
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
        static ColumnDefinition Column(Sxs.Core.Layout.Track t) => new(t.Size, t.Share ? GridUnitType.Star : GridUnitType.Pixel) { MinWidth = t.Min, MaxWidth = t.Max };
        Control left = grid.Children[0], right = grid.Children[1];
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();
        if (split.Stacked)
            grid.RowDefinitions.AddRange([new RowDefinition(GridLength.Auto), new RowDefinition(split.Gap, GridUnitType.Pixel), new RowDefinition(GridLength.Auto)]);
        else
            grid.ColumnDefinitions.AddRange([Column(split.Left), new ColumnDefinition(split.Gap, GridUnitType.Pixel), Column(split.Right)]);
        Grid.SetColumn(right, split.Stacked ? 0 : 2);
        Grid.SetRow(left, split is { Stacked: true, RightFirst: true } ? 2 : 0);
        Grid.SetRow(right, split is { Stacked: true, RightFirst: false } ? 2 : 0);
    }

    // ---------- 크기 · 자리

    /// <summary>모니터마다 쓸 수 있는 자리 (첫째 = 주 모니터 · 단위는 <see cref="WindowBase"/> 의 자리와 같은 것).</summary>
    private IReadOnlyList<Area> WorkAreas() =>
        [.. Screens.All.OrderByDescending(s => s.IsPrimary).Select(s => new Area(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height))];

    /// <summary>창이 뜰 때: 지난번 크기 · 자리로 (화면보다 크거나 그 모니터가 없으면 보이는 데로).</summary>
    private void PlaceWindow()
    {
        var screens = WorkAreas();
        if (screens.Count == 0) return;
        double scale = DesktopScaling;
        Area? saved = _settings.Window.Main is { } m ? m with { Width = m.Width * scale, Height = m.Height * scale } : null;
        var at = WindowPlace.Open(saved, Width * scale, Height * scale, MinWidth * scale, MinHeight * scale, screens);
        Width = at.Width / scale;
        Height = at.Height / scale;
        Position = new PixelPoint((int)at.X, (int)at.Y);
        _normal = at with { Width = Width, Height = Height };
        if (_settings.Window.Maximized) WindowState = WindowState.Maximized;
    }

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
    internal void KeepPlace()
    {
        _placeLater?.Stop();
        if (WindowState == WindowState.Normal) _normal = new Area(Position.X, Position.Y, Math.Round(Width), Math.Round(Height));
        var next = _settings.Window with { Main = _normal, Maximized = WindowState == WindowState.Minimized ? _settings.Window.Maximized : WindowState is WindowState.Maximized or WindowState.FullScreen };
        if (next != _settings.Window) Save(_settings with { Window = next });
    }
}
