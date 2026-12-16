using Avalonia.Controls;
using Sxs.Core.Maps;

namespace Sxs.Desktop;

/// <summary>채집 지도의 웹 화면 (맥 WKWebView · Avalonia.Controls.WebView).</summary>
internal sealed class WebMap : IMapWeb
{
    private readonly NativeWebView _view = new();
    private readonly Action<Uri> _browse;
    private Uri? _at;

    /// <param name="browse">다른 사이트로 가는 링크를 쓰던 브라우저에서 연다</param>
    public WebMap(Action<Uri> browse)
    {
        _browse = browse;
        _view.NavigationStarted += (_, e) =>
        {
            switch (GatherMap.Decide(e.Request))
            {
                case MapLink.Stay: Set(MapWebState.Loading); break;
                case MapLink.Browser: e.Cancel = true; _browse(e.Request!); break;
                default: e.Cancel = true; break;
            }
        };
        _view.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            switch (GatherMap.Decide(e.Request))
            {
                case MapLink.Stay when e.Request!.Scheme == Uri.UriSchemeHttps: _view.Navigate(e.Request); break;
                case MapLink.Browser: _browse(e.Request!); break;
            }
        };
        _view.NavigationCompleted += async (_, e) =>
        {
            if (!e.IsSuccess)
            {
                Set(MapWebState.Failed);
                return;
            }
            _at = e.Request ?? _at;
            if (GatherMap.IsMap(_at)) await RunAsync(GatherMap.ScrollToMap);
            Set(MapWebState.Ready);
        };
    }

    public Control View => _view;
    public MapWebState State { get; private set; }
    public Uri? At => _at ?? _view.Source;
    public event Action? Changed;

    public void Open(Uri page)
    {
        bool same = State == MapWebState.Ready && At is { } at && at.GetLeftPart(UriPartial.Query) == page.GetLeftPart(UriPartial.Query);
        Set(MapWebState.Loading);
        if (same) _view.Refresh();
        else _view.Navigate(page);
    }

    /// <summary>안 보이는 웹 화면은 WebKit 이 스스로 쉬게 한다. 그 사이 사이트에서 바꾼 왕국은 나갈 때 적어 둔다.</summary>
    public async void Show(bool on)
    {
        if (on || State != MapWebState.Ready) return;
        if (Uri.TryCreate((await RunAsync("location.href"))?.Trim('"'), UriKind.Absolute, out var now)) _at = now;
        Changed?.Invoke();
    }

    public async Task<string?> RunAsync(string script)
    {
        try { return await _view.InvokeScript(script); }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException) { return null; }
    }

    private void Set(MapWebState state)
    {
        State = state;
        Changed?.Invoke();
    }
}
