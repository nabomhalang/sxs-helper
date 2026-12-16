namespace Sxs.Core.Maps;

/// <summary>채집 지도를 보여 주는 칸의 상태.</summary>
public enum MapWebState
{
    /// <summary>아직 안 열었다.</summary>
    Idle,
    Loading,
    Ready,

    /// <summary>불러오지 못했다 (인터넷 · 사이트).</summary>
    Failed,

    /// <summary>웹 화면을 보여 줄 부품이 이 컴퓨터에 없다 (윈도우 WebView2).</summary>
    Missing,
}

/// <summary>채집 지도의 웹 화면 (윈도우 = WebView2 · 맥 = WKWebView). 창 스레드에서만 부른다.</summary>
public interface IMapWeb
{
    MapWebState State { get; }

    /// <summary>지금 보고 있는 주소.</summary>
    Uri? At { get; }

    /// <summary>상태나 주소가 바뀌었다.</summary>
    event Action? Changed;

    void Open(Uri page);

    /// <summary>보이는가. 안 보일 때는 쉬게 한다 (게임 옆에서 메모리 · CPU 를 덜 쓰게).</summary>
    void Show(bool on);
}

/// <summary>웹 화면 자리에 대신 보일 글 (<see cref="Cover"/> = 웹 화면을 가리고 이 글을 보인다).</summary>
public sealed record MapWebNote(bool Cover, string Title, string Sub);

public static class MapWebViews
{
    public static MapWebNote Note(MapWebState state) => state switch
    {
        MapWebState.Ready => new(false, "", ""),
        MapWebState.Failed => new(true, "지도를 불러오지 못했어요", "인터넷이 되는지 보고 「새로 고침」 을 눌러 주세요"),
        MapWebState.Missing => new(true, "이 컴퓨터에서는 앱 안에 지도를 띄울 수 없어요", "Microsoft Edge WebView2 가 없어요 · 「브라우저로 열기」 를 눌러 주세요"),
        _ => new(true, "지도를 불러오는 중이에요", $"{GatherMap.SiteName} 에서 바로 가져와요"),
    };
}
