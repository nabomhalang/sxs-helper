using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Sxs.Core;
using Sxs.Core.Gather;
using Sxs.Core.Maps;
using Sxs.Core.Run;

namespace Sxs.Desktop;

/// <summary>지도 화면의 「채집 지도」: 받아 온 자료를 우리 창에 그린다 (왕국 · 재료 · 구역 고르기 · 끌기 · 휠).</summary>
public partial class MainWindow
{
    private readonly GatherSource? _gather;
    private readonly GatherBoard _board = new();
    private GatherCanvas? _gatherCanvas;
    private GatherAtlas? _gatherShown;
    private readonly Dictionary<string, Image> _gatherIcons = new(StringComparer.Ordinal);

    /// <summary>웹 주소를 쓰던 브라우저에서 연다. 창 없이 시험할 때는 바꿔 끼운다.</summary>
    internal static Action<Uri> Browse { get; set; } = OpenInBrowser;

    private static void OpenInBrowser(Uri to)
    {
        if (to.Scheme is not ("https" or "http")) return;
        try { Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { to.AbsoluteUri } }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private void InitMapSite()
    {
        MapTabSite.OnChecked(() => ShowPage());
        MapTabScreens.OnChecked(() => ShowPage());
        MapReloadBtn.Click += (_, _) => _ = _gather?.ReloadAsync();
        MapBrowseBtn.Click += (_, _) => Browse(GatherMap.Page(_board.Kingdom?.Id));
        GatherIn.Click += (_, _) => _board.ZoomStep(closer: true);
        GatherOut.Click += (_, _) => _board.ZoomStep(closer: false);
        GatherFit.Click += (_, _) => _board.Fit();
        GatherWhole.Click += (_, _) => FocusArea(-1);
        GatherAutoGo.Click += (_, _) => PressGatherAuto();
        GatherAutoCancel.Click += (_, _) =>
        {
            _gaConfirm = false;
            RenderGatherAuto(_host.Snapshot());
        };
        foreach (var kind in GatherViews.ReadOff(_settings.GatherOff)) _board.Turn(kind, false);
        if (_gather is null) return;
        _gatherCanvas = new GatherCanvas(_board, _gather.Icon);
        _gatherCanvas.Moved += RenderGatherTip;
        _gatherCanvas.AreaPicked += RenderGatherSide;
        GatherSlot.Child = _gatherCanvas;
        _gather.Changed += RenderGather;
        _gather.IconArrived += icon =>
        {
            _gatherCanvas.IconArrived(icon);
            if (_gatherIcons.TryGetValue(icon, out var image)) image.Source = _gatherCanvas.Picture(icon);
        };
    }

    private void RenderMapSite()
    {
        bool site = MapTabSite.IsChecked == true;
        MapSite.IsVisible = site;
        MapScreens.IsVisible = !site;
        if (site && NavMap.IsChecked == true) _ = _gather?.OpenAsync();
        RenderGather();
    }

    /// <summary>받은 지도 · 받는 중 · 못 받음에 맞게.</summary>
    private void RenderGather()
    {
        var state = _gather?.State ?? GatherState.Idle;
        var atlas = _gather?.Atlas;
        if (atlas is not null && !ReferenceEquals(atlas, _gatherShown))
        {
            _gatherShown = atlas;
            GatherKingdoms.Children.Clear();
            foreach (var kingdom in atlas.Kingdoms)
            {
                var (name, full) = GatherNames.Kingdom(kingdom);
                var pick = new RadioButton { GroupName = "kingdom", Content = name, Tag = kingdom.Id, Theme = Th("Seg"), Padding = new Thickness(10, 0) };
                Tip(pick, full);
                AutomationProperties.SetName(pick, full);
                pick.OnChecked(() => ShowKingdom(kingdom));
                GatherKingdoms.Children.Add(pick);
            }
            int at = Math.Max(0, atlas.Kingdoms.ToList().FindIndex(k => k.Id == (_board.Kingdom?.Id ?? _settings.GatherKingdom)));
            ((RadioButton)GatherKingdoms.Children[at]).IsChecked = true;
        }
        var cover = GatherViews.Cover(state, atlas is not null);
        MapCover.IsVisible = cover is not null;
        MapCoverTitle.Text = cover?.Title ?? "";
        MapCoverSub.Text = cover?.Sub ?? "";
        GatherKingdomBox.IsVisible = MapTabSite.IsChecked == true && atlas is not null;
        GatherSlot.IsVisible = GatherHead.IsVisible = GatherZoom.IsVisible = GatherLists.IsVisible = atlas is not null;
        MapReloadBtn.IsEnabled = state != GatherState.Loading;
        GatherFoot.Text = GatherViews.Source(state, atlas is not null, _gather?.CheckedAt) + (atlas is null ? "" : "\n" + GatherViews.Foot);
    }

    private void ShowKingdom(GatherKingdom kingdom)
    {
        _board.Show(kingdom);
        if (_settings.GatherKingdom != kingdom.Id) Save(_settings with { GatherKingdom = kingdom.Id });
        GatherLayers.Children.Clear();
        _gatherIcons.Clear();
        foreach (var layer in kingdom.Layers) GatherLayers.Children.Add(LayerRow(layer));
        RenderGatherSide();
    }

    /// <summary>재료 한 줄: 켜고 끄기 · 그림 · 이름 · 「4~7분마다 · 하루 20번」 · 자리 수.</summary>
    private CheckBox LayerRow(GatherLayer layer)
    {
        string name = GatherNames.Item(layer.Name), sub = GatherViews.LayerSub(layer);
        var color = new SolidColorBrush(Color.FromUInt32(GatherBoard.ColorOf(layer.Kind)));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Height = 46 };
        // 그림이 아직 없거나 안 오는 재료는 지도에 찍힌 모양을 보인다
        var picture = new Panel { Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        picture.Children.Add(MarkShape(layer.Kind, color));
        if (layer.Icon is { } icon)
        {
            var image = new Image { Source = _gatherCanvas?.Picture(icon), Stretch = Stretch.Uniform };
            image.PropertyChanged += (_, e) => { if (e.Property == Image.SourceProperty) picture.Children[0].IsVisible = image.Source is null; };
            picture.Children[0].IsVisible = image.Source is null;
            picture.Children.Add(image);
            _gatherIcons[icon] = image;
        }
        grid.Children.Add(picture);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = name, Foreground = Br("Ink"), FontSize = 13, FontWeight = FontWeight.Medium, TextTrimming = TextTrimming.CharacterEllipsis });
        words.Children.Add(new TextBlock { Text = sub, Foreground = Br("Muted"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);
        var count = new TextBlock { Text = layer.Spots.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), Foreground = color, FontSize = 13, FontWeight = FontWeight.SemiBold, FontFeatures = Tnum, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0) };
        Grid.SetColumn(count, 2);
        grid.Children.Add(count);
        var box = new CheckBox { Theme = Th("Pick"), Content = grid, IsChecked = _board.IsOn(layer.Kind), Tag = layer.Kind };
        Tip(box, $"{name}\n{sub}\n{GatherViews.Drops(layer)}");
        AutomationProperties.SetName(box, $"{name} 보이기");
        box.Click += (_, _) =>
        {
            _board.Turn(layer.Kind, box.IsChecked == true);
            Save(_settings with { GatherOff = GatherViews.SaveOff(_board.Off) });
            RenderGatherSide();
        };
        return box;
    }

    private static Control MarkShape(GatherKind kind, IBrush color) => kind switch
    {
        GatherKind.Gem => new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M9,0 L17,10 L9,20 L1,10 Z"), Fill = color, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        GatherKind.Refined => new Rectangle { Width = 14, Height = 14, RadiusX = 2, RadiusY = 2, Fill = color },
        _ => new Ellipse { Width = 15, Height = 15, Fill = color },
    };

    private void FocusArea(int area)
    {
        _board.Focus(area);
        RenderGatherSide();
    }

    /// <summary>지도 왼쪽 위 글 · 많이 나는 구역.</summary>
    private void RenderGatherSide()
    {
        (GatherTitle.Text, GatherCount.Text) = GatherViews.Head(_board);
        GatherWhole.IsVisible = _board.Area >= 0;
        GatherAreas.Children.Clear();
        var areas = _board.Areas();
        GatherAreasHead.IsVisible = GatherAreasBox.IsVisible = areas.Count > 0;
        foreach (var (area, count) in areas)
        {
            string name = GatherNames.Area(_board.Kingdom!, area);
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("92,*,28") };
            grid.Children.Add(new TextBlock { Text = name, Foreground = Br("Ink"), FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            // 많은 만큼 긴 막대
            var bar = new Border { Background = Br("Fill2"), CornerRadius = new CornerRadius(2), Height = 4, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Width = Math.Max(4, 74.0 * count / areas[0].Count) };
            Grid.SetColumn(bar, 1);
            grid.Children.Add(bar);
            var number = new TextBlock { Text = count.ToString(System.Globalization.CultureInfo.InvariantCulture), Foreground = Br("Muted"), FontSize = 12.5, FontFeatures = Tnum, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(number, 2);
            grid.Children.Add(number);
            var row = new Button { Theme = Th("ListBtn"), Content = grid, Tag = area };
            if (area == _board.Area) row.Background = Br("AccentSoft");
            AutomationProperties.SetName(row, $"{name} 채집 자리 {count}곳");
            row.Click += (_, _) => FocusArea(area == _board.Area ? -1 : area);
            GatherAreas.Children.Add(row);
        }
        RenderGatherTip();
        // 고른 것(나라 · 재료 · 구역)이 바뀌면 묻던 것 · 지난 결과는 접는다
        _gaConfirm = false;
        _gaLastFresh = false;
        RenderGatherAuto(_host.Snapshot());
    }

    // ───── 자동 채집 카드 ─────

    private bool _gaConfirm;                 // 「시작하기」 를 한 번 눌러 묻는 중
    private GatherLast? _gaLast;             // 지난번 자동 채집이 끝난 모습
    private bool _gaLastFresh;               // 그 결과를 아직 보여 줄 때인가 (고른 것을 바꾸면 접는다)
    private GatherCard? _gaCard;
    private long _gaPressedAt;               // 큰 단추를 마지막으로 받은 때 — 두 번 누르기(더블 클릭)가 확인을 건너뛰지 않게
    private bool _gaScripted;                // 창 없이 점검하는 중 (연달아 눌러도 받는다)

    /// <summary>지도에 지금 보이는 자리 중 대신 캘 자리 (켜 둔 식재료 · 고른 구역).</summary>
    private IReadOnlyList<GatherTarget> GatherSpots() =>
        _board.Kingdom is { } kingdom ? GatherAutoViews.Spots(kingdom, _board.IsOn, _board.Area) : [];

    /// <summary>큰 단추: 「시작하기」 → 확인 · 「채집 시작」 → 켬 · 「멈추기」 → 멈춰 달라고.</summary>
    private void PressGatherAuto()
    {
        if (_gaCard is not { PrimaryEnabled: true } card) return;
        long now = Environment.TickCount64;
        if (!_gaScripted && now - _gaPressedAt < 600) return;
        _gaPressedAt = now;
        if (card.PrimaryStop)
        {
            _host.Stop();
            return;
        }
        if (card.State == "confirm")
        {
            StartGather();
            return;
        }
        _gaConfirm = true;
        RenderGatherAuto(_host.Snapshot());
    }

    private void StartGather()
    {
        if (KeyBlocks()) return;      // 키 화면으로 잠겨 있으면 (또는 키가 끊겨 지금 잠그면) 아무것도 켜지 않는다
        _gaConfirm = false;
        _gaLastFresh = false;
        if (_board.Kingdom is not { } kingdom) return;
        var spots = GatherSpots();
        var room = GatherAutoViews.Room(kingdom, spots);
        _notice = null;
        var (files, settings) = (_files, _settings);
        bool press = !LookOnly;
        _host.StartGather(hooks => Macros.Gather(files, settings, hooks, kingdom, spots, room, press));
        RenderMacro();
    }

    /// <summary>손잡이가 방금 자동 채집을 끝냈을 때 (RenderMacro 가 부른다): 결과를 들고 있는다 (던전을 켜면 손잡이 쪽은 지워지므로).</summary>
    private void KeepGatherResult(MacroSnapshot s)
    {
        _gaLast = new GatherLast(s.Gather, s.Problem, Clock());
        _gaLastFresh = true;
    }

    /// <summary>카드를 지금 모습으로 (고른 것 · 손잡이가 바뀔 때마다).</summary>
    private void RenderGatherAuto(MacroSnapshot s)
    {
        var kingdom = _board.Kingdom;
        string area = kingdom is not null && _board.Area >= 0 ? GatherNames.Area(kingdom, _board.Area) : "";
        var card = GatherAutoViews.Build(kingdom, GatherSpots(), area, s, _host.CanRunGather, _gaConfirm, _gaLast, _gaLastFresh);
        _gaCard = card;
        GatherAutoDot.Fill = Br(card.Tone switch
        {
            ViewTone.Run => "Green",
            ViewTone.Break => "AccentText",
            ViewTone.Warn => "Orange",
            _ => "Gray",
        });
        GatherAutoPill.Text = card.Pill;
        GatherAutoTitle.Text = card.Title;
        Tip(GatherAutoTitle, card.Title);
        GatherAutoSub.Text = card.Sub;
        Tip(GatherAutoSub, card.Sub.Length > 0 ? card.Sub : null);
        GatherAutoSub.IsVisible = card.Sub.Length > 0;
        GatherAutoGo.Content = card.Primary;
        GatherAutoGo.Theme = Th(card.PrimaryStop ? "BtnStop" : "BtnPri");
        GatherAutoGo.IsEnabled = card.PrimaryEnabled;
        GatherAutoCancel.IsVisible = card.ShowCancel;
    }

    /// <summary>가리킨 채집 자리의 설명을 그 옆에 (지도 밖으로 안 나가게).</summary>
    private void RenderGatherTip()
    {
        if (_board is not { Hover: { } hit, Kingdom: { } kingdom }) { GatherTip.IsVisible = false; return; }
        (GatherTipTitle.Text, GatherTipText.Text) = GatherViews.Spot(kingdom, hit);
        GatherTip.IsVisible = true;
        GatherTip.Measure(Size.Infinity);
        var (x, y) = _board.At(hit.Spot);
        var at = GatherViews.TipAt(x, y, GatherTip.DesiredSize.Width, GatherTip.DesiredSize.Height, GatherSlot.Bounds.Width, GatherSlot.Bounds.Height);
        Canvas.SetLeft(GatherTip, at.X);
        Canvas.SetTop(GatherTip, at.Y);
    }

    /// <summary>채집 지도 칸을 한 줄로 (창 없이 시험할 때).</summary>
    internal string DescribeMapSite() =>
        $"site={MapSite.IsVisible} screens={MapScreens.IsVisible} state={_gather?.State.ToString() ?? "-"} cover=[{(MapCover.IsVisible ? Plain(MapCoverTitle) : "")}] " +
        $"kingdoms={(GatherKingdomBox.IsVisible ? GatherKingdoms.Children.Count : 0)} head=[{Plain(GatherTitle)} · {Plain(GatherCount)}] whole={GatherWhole.IsVisible} " +
        $"layers=[{string.Join(",", GatherLayers.Children.OfType<CheckBox>().Select(b => b.Tag + (b.IsChecked == true ? "+" : "-")))}] areas={GatherAreas.Children.Count} " +
        $"tip=[{(GatherTip.IsVisible ? Plain(GatherTipTitle) : "")}] reload={MapReloadBtn.IsEnabled} foot=[{Plain(GatherFoot).Split('\n')[0]}] " +
        $"saved={_settings.GatherKingdom}/{_settings.GatherOff} title={PageTitle.Text} sub={Plain(SubTitle)} " +
        $"auto=[{_gaCard?.State}|{GatherAutoPill.Text}|{Plain(GatherAutoTitle)}|{GatherAutoGo.Content}:{GatherAutoGo.IsEnabled}|cancel={GatherAutoCancel.IsVisible}] " +
        $"autoSub=[{(GatherAutoSub.IsVisible ? Plain(GatherAutoSub) : "")}]";

    /// <summary>지도를 보는 자리 (끌기 · 휠이 먹었나 볼 때).</summary>
    internal string DescribeBoard() => _board.Describe();

    /// <summary>지도 칸 한가운데 (창 자리).</summary>
    internal Point GatherMiddle() => GatherSlot.TranslatePoint(new Point(GatherSlot.Bounds.Width / 2, GatherSlot.Bounds.Height / 2), this) ?? default;

    /// <summary>창 없이 시험할 때: kingdom:14 · layer:rare · area:많은 차례 · tap:그 구역 · hover(첫 자리) · in · out · fit · whole · auto(자동 채집의 큰 단추) · auto-cancel.</summary>
    internal void PressGather(string what)
    {
        var click = new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent);
        switch (what.Split(':'))
        {
            case ["kingdom", var id]: GatherKingdoms.Children.OfType<RadioButton>().First(r => r.Tag!.ToString() == id).IsChecked = true; break;
            case ["layer", var kind]:
                var box = GatherLayers.Children.OfType<CheckBox>().First(b => string.Equals(b.Tag!.ToString(), kind, StringComparison.OrdinalIgnoreCase));
                box.IsChecked = box.IsChecked != true;
                box.RaiseEvent(click);
                break;
            case ["area", var nth]: GatherAreas.Children.OfType<Button>().ElementAt(int.Parse(nth, System.Globalization.CultureInfo.InvariantCulture)).RaiseEvent(click); break;
            case ["hover"]:
                var layer = _board.Kingdom!.Layers.First(l => _board.IsOn(l.Kind) && l.Spots.Any(s => _board.Area < 0 || s.Area == _board.Area));
                var (x, y) = _board.At(layer.Spots.First(s => _board.Area < 0 || s.Area == _board.Area));
                _board.Point(x, y);
                RenderGatherTip();
                break;
            case ["in"]: GatherIn.RaiseEvent(click); break;
            case ["out"]: GatherOut.RaiseEvent(click); break;
            case ["fit"]: GatherFit.RaiseEvent(click); break;
            case ["whole"]: GatherWhole.RaiseEvent(click); break;
            case ["auto"]:
                _gaScripted = true;
                try
                {
                    if (GatherAutoGo.IsEnabled) GatherAutoGo.RaiseEvent(click);
                }
                finally
                {
                    _gaScripted = false;
                }
                break;
            case ["auto-cancel"]:
                if (GatherAutoCancel.IsVisible) GatherAutoCancel.RaiseEvent(click);
                break;
            default: throw new ArgumentException("모르는 단추: " + what);
        }
    }
}
