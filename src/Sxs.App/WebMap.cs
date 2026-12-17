using System.IO;
using System.Net;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Sxs.Core;
using Sxs.Core.Maps;

namespace Sxs.App;

/// <summary>
/// 채집 지도의 웹 화면 (Edge WebView2). 이 창은 투명 창(AllowsTransparency)이라 보통의 WebView2(따로 붙는 창)는 안 그려진다
/// → 그림으로 받아 그리는 <see cref="WebView2CompositionControl"/> 를 쓴다.
/// </summary>
internal sealed class WebMap : IMapWeb, IDisposable
{
    private readonly WebView2CompositionControl _view = new() { DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 243, 241, 236), AllowExternalDrop = false };
    private readonly string _dataDir;
    private readonly Action<Uri> _browse;
    private Task? _starting;
    private Uri? _next;
    private bool _shown;

    /// <param name="dataDir">웹 화면이 쓰는 자료 폴더 (쿠키 · 캐시)</param>
    /// <param name="browse">다른 사이트로 가는 링크를 쓰던 브라우저에서 연다</param>
    public WebMap(string dataDir, Action<Uri> browse)
    {
        _dataDir = dataDir;
        _browse = browse;
    }

    public FrameworkElement View => _view;
    public MapWebState State { get; private set; }
    public Uri? At => _view.CoreWebView2 is { } core && Uri.TryCreate(core.Source, UriKind.Absolute, out var at) ? at : null;
    public event Action? Changed;

    /// <summary>못 띄운 까닭 (기록 · 점검용).</summary>
    public string Problem { get; private set; } = "";

    public async void Open(Uri page)
    {
        _next = page;
        Set(MapWebState.Loading);
        try
        {
            await (_starting ??= StartAsync());
            // 켜지는 동안 다른 주소를 눌렀으면 마지막 것만
            if (_next is { } next && _view.CoreWebView2 is { } core)
            {
                _next = null;
                // 이미 그 쪽이면 주소를 다시 넣어도 안 불러온다 (# 뒤만 다른 주소) → 새로 고침
                if (At is { } at && at.GetLeftPart(UriPartial.Query) == next.GetLeftPart(UriPartial.Query)) core.Reload();
                else core.Navigate(next.AbsoluteUri);
            }
        }
        catch (WebView2RuntimeNotFoundException e) { Fail(MapWebState.Missing, e); }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or IOException or UnauthorizedAccessException or DllNotFoundException or BadImageFormatException or NotSupportedException)
        {
            Fail(MapWebState.Failed, e);
        }
    }

    public async void Show(bool on)
    {
        _shown = on;
        try
        {
            if (_view.CoreWebView2 is not { } core) return;
            if (on) core.Resume();
            else
            {
                // 화면에서 빠진 뒤라야 쉬게 할 수 있다
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (!_shown) await core.TrySuspendAsync();
            }
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException) { }
    }

    public Task<string> RunAsync(string script) => _view.ExecuteScriptAsync(script);

    public void Dispose() => _view.Dispose();

    private async Task StartAsync()
    {
        CoreWebView2Environment.GetAvailableBrowserVersionString();     // 없으면 여기서 WebView2RuntimeNotFoundException
        var env = await CoreWebView2Environment.CreateAsync(null, _dataDir);
        await _view.EnsureCoreWebView2Async(env);
        var core = _view.CoreWebView2;
        var s = core.Settings;
        s.AreDevToolsEnabled = false;
        s.AreHostObjectsAllowed = false;
        s.IsWebMessageEnabled = false;
        s.IsStatusBarEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        core.NavigationStarting += (_, e) =>
        {
            var to = Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) ? uri : null;
            switch (GatherMap.Decide(to))
            {
                case MapLink.Stay: Set(MapWebState.Loading); break;
                case MapLink.Browser: e.Cancel = true; _browse(to!); break;
                default: e.Cancel = true; break;
            }
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var to)) return;
            switch (GatherMap.Decide(to))
            {
                case MapLink.Stay when to.Scheme == Uri.UriSchemeHttps: core.Navigate(to.AbsoluteUri); break;
                case MapLink.Browser: _browse(to); break;
            }
        };
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;       // 위치 · 알림 · 마이크 …
        core.DownloadStarting += (_, e) => e.Cancel = true;
        core.SourceChanged += (_, _) => Changed?.Invoke();
        // 글이 오면 바로 보여 준다 (그림 · 광고 하나가 안 와도 지도는 쓸 수 있다)
        core.DOMContentLoaded += async (_, _) =>
        {
            if (At is not { Scheme: "https" }) return;
            await ScrollAsync();
            Set(MapWebState.Ready);
        };
        core.NavigationCompleted += async (_, e) =>
        {
            // 막은 링크 · 다른 주소로 갈아탄 것은 실패가 아니다
            if (!e.IsSuccess && e.WebErrorStatus is CoreWebView2WebErrorStatus.OperationCanceled or CoreWebView2WebErrorStatus.ConnectionAborted) { if (At is not null) Set(MapWebState.Ready); return; }
            if (!e.IsSuccess || e.HttpStatusCode >= (int)HttpStatusCode.BadRequest)
            {
                Problem = $"{e.WebErrorStatus} {e.HttpStatusCode}";
                Set(MapWebState.Failed);
                return;
            }
            await ScrollAsync();
            Set(MapWebState.Ready);
        };
        core.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)) return;
            Problem = e.ProcessFailedKind.ToString();
            Set(MapWebState.Failed);
        };
    }

    private async Task ScrollAsync()
    {
        if (!GatherMap.IsMap(At)) return;
        try { await _view.ExecuteScriptAsync(GatherMap.ScrollToMap); }
        catch (Exception x) when (x is System.Runtime.InteropServices.COMException or InvalidOperationException) { }
    }

    private void Fail(MapWebState state, Exception e)
    {
        _starting = null;       // 「새로 고침」 이 처음부터 다시 해 본다
        Problem = $"{e.GetType().Name}: {e.Message}";
        Set(state);
    }

    private void Set(MapWebState state)
    {
        State = state;
        Changed?.Invoke();
    }
}
