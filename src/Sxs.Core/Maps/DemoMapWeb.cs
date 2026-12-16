namespace Sxs.Core.Maps;

/// <summary>창 없이 그림을 뽑거나 단추를 시험할 때 쓰는 가짜 웹 화면 (인터넷에 안 나간다).</summary>
public sealed class DemoMapWeb : IMapWeb
{
    public MapWebState State { get; private set; }
    public Uri? At { get; private set; }
    public event Action? Changed;

    public List<string> Opened { get; } = [];
    public bool Shown { get; private set; }

    public void Open(Uri page)
    {
        Opened.Add(page.AbsoluteUri);
        Become(MapWebState.Loading, page);
    }

    public void Show(bool on) => Shown = on;

    public void Become(MapWebState state, Uri? at = null)
    {
        State = state;
        At = at ?? At;
        Changed?.Invoke();
    }
}
