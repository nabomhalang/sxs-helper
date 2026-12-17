namespace Sxs.Core.Maps;

public enum GatherState
{
    /// <summary>아직 안 열었다.</summary>
    Idle,

    /// <summary>받는 중 (전에 받은 것이 있으면 그 지도를 보이면서).</summary>
    Loading,
    Ready,

    /// <summary>이번에 못 받았다 (전에 받은 지도가 있으면 그대로 보인다).</summary>
    Failed,
}

/// <summary>
/// 지도 화면이 보는 자료: 처음 열 때 전에 받은 것부터 보이고, 하루가 지났으면 뒤에서 새로 묻는다. 창 스레드에서만 부른다
/// (기다린 뒤의 일도 창 스레드로 돌아와서 한다).
/// </summary>
public sealed class GatherSource(GatherStore store, Func<DateTime>? now = null)
{
    private readonly Func<DateTime> _now = now ?? (() => DateTime.UtcNow);
    private readonly Dictionary<string, byte[]?> _icons = new(StringComparer.Ordinal);

    public GatherState State { get; private set; }

    public GatherAtlas? Atlas { get; private set; }

    /// <summary>사이트에 마지막으로 물은 때 (UTC).</summary>
    public DateTime? CheckedAt => store.CheckedAt();

    /// <summary>상태나 지도가 바뀌었다.</summary>
    public event Action? Changed;

    /// <summary>재료 그림이 왔다.</summary>
    public event Action<string>? IconArrived;

    /// <summary>지도 화면을 열 때마다. 이미 열었고 하루가 안 지났으면 아무 일도 없다.</summary>
    public Task OpenAsync()
    {
        if (State == GatherState.Loading) return Task.CompletedTask;
        if (State == GatherState.Idle) Atlas = store.Saved();
        if (Atlas is not null && store.CheckedAt() is { } at && (_now() - at).Duration() < GatherStore.Fresh)
        {
            if (State == GatherState.Idle) Become(GatherState.Ready);
            return Task.CompletedTask;
        }
        // 방금 못 받았으면 화면을 오갈 때마다 다시 부르지 않는다 (「다시 받기」 로만)
        return State == GatherState.Failed ? Task.CompletedTask : FetchAsync();
    }

    /// <summary>「다시 받기」.</summary>
    public Task ReloadAsync() => State == GatherState.Loading ? Task.CompletedTask : FetchAsync();

    private async Task FetchAsync()
    {
        Become(GatherState.Loading);
        try
        {
            Atlas = await store.FetchAsync(Atlas is not null, CancellationToken.None) ?? Atlas;
            Become(GatherState.Ready);
        }
        catch (Exception e) when (GatherStore.IsFetchFailure(e)) { Become(GatherState.Failed); }
    }

    private void Become(GatherState state)
    {
        State = state;
        Changed?.Invoke();
    }

    /// <summary>재료 그림 (아직이면 null 을 주고 뒤에서 받아 <see cref="IconArrived"/> 로 알린다).</summary>
    public byte[]? Icon(string icon)
    {
        if (_icons.TryGetValue(icon, out var got)) return got;
        _icons[icon] = null;
        _ = LoadAsync(icon);
        return _icons[icon];
    }

    private async Task LoadAsync(string icon)
    {
        if (await store.IconAsync(icon, CancellationToken.None) is not { } body) return;
        _icons[icon] = body;
        IconArrived?.Invoke(icon);
    }
}
