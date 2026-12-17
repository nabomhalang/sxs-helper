using System.Diagnostics;
using Avalonia.Controls;
using Sxs.Core.Maps;

namespace Sxs.Desktop;

/// <summary>채집 지도의 웹 화면 (맥 WKWebView · Avalonia.Controls.WebView).</summary>
internal sealed class WebMap : IMapWeb
{
    private readonly NativeWebView _view = new();
    private readonly Action<Uri> _browse;
    private Uri? _at;
    private int _turn;       // 몇 번째로 부른 쪽인가 (옛 기다림은 스스로 그만둔다)

    /// <param name="browse">다른 사이트로 가는 링크를 쓰던 브라우저에서 연다</param>
    public WebMap(Action<Uri> browse)
    {
        _browse = browse;
        _view.NavigationStarted += (_, e) =>
        {
            switch (GatherMap.Decide(e.Request))
            {
                case MapLink.Stay: break;       // 사이트 안에서 다른 글로: 가리지 않고 그대로 둔다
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
        _view.AdapterCreated += (_, _) => Trace("adapter");
        _view.NavigationCompleted += async (_, e) =>
        {
            Trace($"completed {e.IsSuccess} {e.Request}");
            // 처음의 빈 쪽은 지도가 뜬 것이 아니다
            if (e.Request is { } at && at.Scheme != Uri.UriSchemeHttps) return;
            _turn++;
            if (e.IsSuccess) await ArriveAsync(e.Request ?? _at);
            else Set(MapWebState.Failed);
        };
    }

    public Control View => _view;
    public MapWebState State { get; private set; }
    public Uri? At => _at ?? _view.Source;
    public event Action? Changed;

    public void Open(Uri page)
    {
        Set(MapWebState.Loading);
        Load(page);
        Watch(page);
    }

    /// <summary>이미 그 쪽이면 주소를 다시 넣어도 안 불러온다 (# 뒤만 다른 주소) → 새로 고침.</summary>
    private void Load(Uri page)
    {
        if (_at is { } at && at.GetLeftPart(UriPartial.Query) == page.GetLeftPart(UriPartial.Query)) _view.Refresh();
        else _view.Navigate(page);
    }

    /// <summary>글이 왔는지 쪽에 물어보며 기다린다 (<see cref="MapWait"/>).</summary>
    private async void Watch(Uri page)
    {
        int turn = ++_turn;
        var wait = new MapWait();
        var clock = Stopwatch.StartNew();
        while (true)
        {
            await Task.Delay(MapWait.Every);
            if (turn != _turn) return;
            string? answer = await RunAsync(MapWait.Ask);
            if (turn != _turn) return;
            switch (wait.Next(clock.Elapsed, answer))
            {
                case MapWaitStep.Arrived:
                    Trace($"arrived {answer}");
                    _turn++;
                    await ArriveAsync(MapWait.Landed(answer));
                    return;
                case MapWaitStep.Again:
                    Trace($"again {answer ?? "-"}");
                    Load(page);
                    break;
                case MapWaitStep.GiveUp:
                    Trace($"gave up {answer ?? "-"}");
                    _turn++;
                    _view.Stop();
                    Set(MapWebState.Failed);
                    return;
            }
        }
    }

    private async Task ArriveAsync(Uri? at)
    {
        _at = at;
        await RunAsync(MapWait.Mark);
        if (GatherMap.IsMap(at)) await RunAsync(GatherMap.ScrollToMap);
        Set(MapWebState.Ready);
    }

    /// <summary>무슨 일이 언제 있었나 (점검에서만 본다).</summary>
    public string History { get; private set; } = "";
    private readonly Stopwatch _born = Stopwatch.StartNew();
    private void Trace(string what) { if (History.Length < 2000) History += $"{_born.Elapsed.TotalSeconds:0.0}s {what} · "; }

    /// <summary>안 보이는 웹 화면은 WebKit 이 스스로 쉬게 한다. 그 사이 사이트에서 바꾼 왕국은 나갈 때 적어 둔다.</summary>
    public async void Show(bool on)
    {
        if (on || State != MapWebState.Ready) return;
        if (Uri.TryCreate((await RunAsync("location.href"))?.Trim('"'), UriKind.Absolute, out var now)) _at = now;
        Changed?.Invoke();
    }

    public async Task<string?> RunAsync(string script)
    {
        try { return await _view.InvokeScript(script).WaitAsync(TimeSpan.FromSeconds(3)); }
        catch (Exception e) when (e is TimeoutException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException) { return null; }
    }

    private void Set(MapWebState state)
    {
        State = state;
        Changed?.Invoke();
    }
}
