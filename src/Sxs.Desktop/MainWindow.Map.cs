using System.Diagnostics;
using Avalonia.Controls;
using Sxs.Core;
using Sxs.Core.Maps;

namespace Sxs.Desktop;

/// <summary>채집 지도의 웹 화면과 그것을 담은 칸.</summary>
internal sealed record MapSiteView(IMapWeb Web, Control View);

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
        try { Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { to.AbsoluteUri } }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private void InitMapSite()
    {
        MapTabSite.OnChecked(() => ShowPage());
        MapTabScreens.OnChecked(() => ShowPage());
        MapReloadBtn.Click += (_, _) => _mapWeb?.Open(GatherMap.Page(_settings.GatherKingdom));
        MapBrowseBtn.Click += (_, _) => Browse(_mapWeb?.At is { Scheme: "https" } at ? at : GatherMap.Page(_settings.GatherKingdom));
    }

    private void RenderMapSite()
    {
        bool site = MapTabSite.IsChecked == true, shown = site && NavMap.IsChecked == true;
        MapSite.IsVisible = MapSiteTools.IsVisible = site;
        MapScreens.IsVisible = !site;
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
        MapCover.IsVisible = note.Cover;
        // 웹 화면은 맥이 따로 그리는 칸이라 늘 맨 위에 온다 → 글이나 알림 창을 보일 때는 웹 화면을 뺀다
        MapWebSlot.IsVisible = !note.Cover && !_sheetShown;
        MapReloadBtn.IsEnabled = _mapWeb is { State: not MapWebState.Missing };
    }

    /// <summary>채집 지도 칸을 한 줄로 (창 없이 시험할 때).</summary>
    internal string DescribeMapSite() =>
        $"site={MapSite.IsVisible} screens={MapScreens.IsVisible} tools={MapSiteTools.IsVisible} web={_mapWeb?.State.ToString() ?? "-"} " +
        $"cover=[{(MapCover.IsVisible ? Korean.Plain(MapCoverTitle.Text ?? "") : "")}] reload={MapReloadBtn.IsEnabled} kingdom={_settings.GatherKingdom} title={PageTitle.Text} head={Korean.Plain(SubTitle.Text ?? "")}";
}
