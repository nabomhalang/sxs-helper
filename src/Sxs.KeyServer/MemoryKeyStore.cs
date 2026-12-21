namespace Sxs.KeyServer;

/// <summary>메모리에만 두는 저장소 (시험 · 화면 손보기용 <c>Keys:Store=memory</c>). 껐다 켜면 다 사라진다.</summary>
public sealed class MemoryKeyStore : IKeyStore
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<KeyRecord> _keys = [];
    private readonly List<DeviceRecord> _devices = [];
    private readonly List<AttemptRecord> _attempts = [];
    private long _next = 1;

    public Task EnsureSchemaAsync(CancellationToken ct) => Task.CompletedTask;

    public async Task<KeyRecord> AddKeyAsync(KeyRecord key, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_keys.Any(k => k.Hash == key.Hash)) throw new InvalidOperationException("같은 키가 이미 있어요");
            var added = key with { Id = _next++, Created = S(key.Created), Until = S(key.Until), Revoked = S(key.Revoked) };
            _keys.Add(added);
            return added;
        }
        finally { _gate.Release(); }
    }

    public Task<IReadOnlyList<KeyRecord>> KeysAsync(CancellationToken ct) => Locked<IReadOnlyList<KeyRecord>>(() => [.. _keys.OrderByDescending(k => k.Id)], ct);

    public Task<KeyRecord?> FindAsync(long id, CancellationToken ct) => Locked(() => _keys.FirstOrDefault(k => k.Id == id), ct);

    public Task<IReadOnlyList<DeviceRecord>> AllDevicesAsync(CancellationToken ct) => Locked<IReadOnlyList<DeviceRecord>>(() => [.. _devices], ct);

    public Task<IReadOnlyList<DeviceRecord>> DevicesAsync(long keyId, CancellationToken ct) =>
        Locked<IReadOnlyList<DeviceRecord>>(() => [.. _devices.Where(d => d.KeyId == keyId).OrderByDescending(d => d.LastSeen)], ct);

    public Task<IReadOnlyList<AttemptRecord>> AttemptsAsync(long? keyId, DateTimeOffset since, int limit, CancellationToken ct) =>
        Locked<IReadOnlyList<AttemptRecord>>(() => [.. _attempts.Where(a => (keyId is null || a.KeyId == keyId) && a.At >= since).OrderByDescending(a => a.At).Take(limit)], ct);

    public Task<bool> UpdateKeyAsync(KeyRecord key, CancellationToken ct) => Locked(() =>
    {
        int at = _keys.FindIndex(k => k.Id == key.Id);
        if (at < 0) return false;
        var old = _keys[at];
        _keys[at] = old with { Who = key.Who, Note = key.Note, Until = S(key.Until), MaxDevices = key.MaxDevices, Revoked = S(key.Revoked) };
        return true;
    }, ct);

    public Task<bool> ReleaseDeviceAsync(long keyId, string device, DateTimeOffset at, CancellationToken ct) => Locked(() =>
    {
        int found = _devices.FindIndex(d => d.KeyId == keyId && d.Device == device);
        if (found < 0) return false;
        _devices[found] = _devices[found] with { Released = S(at) };
        return true;
    }, ct);

    public async Task<T> WithKeyAsync<T>(string hash, Func<IKeyLock?, Task<T>> work, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var key = _keys.FirstOrDefault(k => k.Hash == hash);
            if (key is null) return await work(null);
            var held = new Held(key, [.. _devices.Where(d => d.KeyId == key.Id)]);
            T result = await work(held);
            // 다 끝난 뒤에만 반영 (던지면 아무것도 안 남는다)
            foreach (var device in held.Saved)
            {
                int at = _devices.FindIndex(d => d.KeyId == device.KeyId && d.Device == device.Device);
                if (at >= 0) _devices[at] = device; else _devices.Add(device);
            }
            _attempts.AddRange(held.Tried);
            return result;
        }
        finally { _gate.Release(); }
    }

    public Task<int> TrimAttemptsAsync(DateTimeOffset before, CancellationToken ct) => Locked(() => _attempts.RemoveAll(a => a.At < before), ct);

    /// <summary>초 아래는 버린다 (MariaDB DATETIME 과 같게).</summary>
    private static DateTimeOffset S(DateTimeOffset at) => DateTimeOffset.FromUnixTimeSeconds(at.ToUnixTimeSeconds());

    private static DateTimeOffset? S(DateTimeOffset? at) => at is { } a ? S(a) : null;

    private async Task<T> Locked<T>(Func<T> read, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { return read(); }
        finally { _gate.Release(); }
    }

    private sealed class Held(KeyRecord key, List<DeviceRecord> devices) : IKeyLock
    {
        public KeyRecord Key { get; } = key;
        public IReadOnlyList<DeviceRecord> Devices => devices;
        public List<DeviceRecord> Saved { get; } = [];
        public List<AttemptRecord> Tried { get; } = [];

        public Task SaveDeviceAsync(DeviceRecord device, CancellationToken ct)
        {
            Saved.Add(device with { FirstSeen = S(device.FirstSeen), LastSeen = S(device.LastSeen), Released = S(device.Released) });
            return Task.CompletedTask;
        }

        public Task AddAttemptAsync(AttemptRecord attempt, CancellationToken ct)
        {
            Tried.Add(attempt with { At = S(attempt.At) });
            return Task.CompletedTask;
        }
    }
}
