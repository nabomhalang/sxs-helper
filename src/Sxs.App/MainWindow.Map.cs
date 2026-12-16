using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Sxs.Core;
using Sxs.Core.Maps;

namespace Sxs.App;

/// <summary>채집 지도의 웹 화면과 그것을 담은 칸.</summary>
internal sealed record MapSiteView(IMapWeb Web, FrameworkElement View);

/// <summary>지도 화면의 「채집 지도」: 사이트를 앱 안에 그대로 (처음 열 때 만들고 · 다른 화면으로 가면 쉬게 한다).</summary>
public partial class MainWindow
{
    private readonly Func<MapSiteView>? _newMapSite;
    private IMapWeb? _mapWeb;
    private bool _mapSeen;      // 한 번이라도 떴나 (사이트 안에서 다른 글로 넘어갈 때마다 가리지 않게)

    /// <summary>웹 주소를 쓰던 브라우저에서 연다. 창 없이 시험할 때는 바꿔 끼운다.</summary>
    internal static Action<Uri> Browse { get; set; } = OpenInBrowser;

    private static void OpenInBrowser(Uri to)
    {
        if (to.Scheme is not ("https" or "http")) return;
        try { Process.Start(new ProcessStartInfo(to.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private void InitMapSite()
    {
        MapTabSite.Checked += (_, _) => ShowPage();
        MapTabScreens.Checked += (_, _) => ShowPage();
        MapReloadBtn.Click += (_, _) => _mapWeb?.Open(GatherMap.Page(_settings.GatherKingdom));
        MapBrowseBtn.Click += (_, _) => Browse(_mapWeb?.At is { Scheme: "https" } at ? at : GatherMap.Page(_settings.GatherKingdom));
        // 둥근 칸 모서리 밖으로 안 삐져나오게
        MapWebSlot.SizeChanged += (_, e) => MapWebSlot.Clip = new RectangleGeometry(new Rect(e.NewSize), 12, 12);
        StateChanged += (_, _) => RenderMapSite();
        Closed += (_, _) => (_mapWeb as IDisposable)?.Dispose();
    }

    private void RenderMapSite()
    {
        bool site = MapTabSite.IsChecked == true, shown = site && NavMap.IsChecked == true && WindowState != WindowState.Minimized;
        MapSite.Visibility = MapSiteTools.Visibility = site ? Visibility.Visible : Visibility.Collapsed;
        MapScreens.Visibility = site ? Visibility.Collapsed : Visibility.Visible;
        if (shown && _mapWeb is null && _newMapSite is not null)
        {
            var made = _newMapSite();
            _mapWeb = made.Web;
            MapWebSlot.Child = made.View;
            _mapWeb.Changed += OnMapWeb;
        }
        _mapWeb?.Show(shown);
        if (shown && _mapWeb is { State: MapWebState.Idle } web) web.Open(GatherMap.Page(_settings.GatherKingdom));
        RenderMapCover();
    }

    private void OnMapWeb()
    {
        _mapSeen = _mapWeb!.State == MapWebState.Ready || (_mapSeen && _mapWeb.State == MapWebState.Loading);
        // 다음에 켤 때 보던 왕국부터
        if (GatherMap.Kingdom(_mapWeb.At) is { } kingdom && kingdom != _settings.GatherKingdom) Save(_settings with { GatherKingdom = kingdom });
        RenderMapCover();
    }

    private void RenderMapCover()
    {
        var note = MapWebViews.Note(_mapSeen ? MapWebState.Ready : _mapWeb?.State ?? MapWebState.Idle);
        MapCoverTitle.Text = note.Title;
        MapCoverSub.Text = note.Sub;
        MapCover.Visibility = note.Cover ? Visibility.Visible : Visibility.Collapsed;
        MapWebSlot.Opacity = note.Cover ? 0 : 1;
        MapWebSlot.IsHitTestVisible = !note.Cover;
        MapReloadBtn.IsEnabled = _mapWeb is { State: not MapWebState.Missing };
    }

    /// <summary>웹 화면 자리 (화면 좌표 · 창을 진짜로 띄웠을 때).</summary>
    internal Rect MapSlotOnScreen() => new(new Point(Left, Top) + (Vector)MapWebSlot.TranslatePoint(new Point(), this), new Size(MapWebSlot.ActualWidth, MapWebSlot.ActualHeight));

    /// <summary>채집 지도 칸을 한 줄로 (창 없이 시험할 때).</summary>
    internal string DescribeMapSite() =>
        $"site={MapSite.Visibility == Visibility.Visible} screens={MapScreens.Visibility == Visibility.Visible} tools={MapSiteTools.Visibility == Visibility.Visible} web={_mapWeb?.State.ToString() ?? "-"} " +
        $"cover=[{(MapCover.Visibility == Visibility.Visible ? Korean.Plain(MapCoverTitle.Text) : "")}] reload={MapReloadBtn.IsEnabled} kingdom={_settings.GatherKingdom} title={PageTitle.Text} head={Korean.Plain(SubTitle.Text)}";
}
