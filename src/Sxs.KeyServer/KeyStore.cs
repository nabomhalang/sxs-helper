namespace Sxs.KeyServer;

/// <summary>키 한 줄. 키 원문은 없다 (<see cref="Hash"/> · <see cref="Tail"/> 만).</summary>
public sealed record KeyRecord
{
    public long Id { get; init; }
    public required string Hash { get; init; }
    public required string Tail { get; init; }
    /// <summary>누구에게 준 키인지 (앱 설정 › 키 에도 보인다).</summary>
    public required string Who { get; init; }
    public string Note { get; init; } = "";
    public DateTimeOffset Created { get; init; }
    /// <summary>키 기한 (없으면 기한 없음).</summary>
    public DateTimeOffset? Until { get; init; }
    public int MaxDevices { get; init; }
    /// <summary>끊은 때 (없으면 쓰는 중).</summary>
    public DateTimeOffset? Revoked { get; init; }
}

/// <summary>키를 쓴 PC 하나.</summary>
public sealed record DeviceRecord
{
    public long KeyId { get; init; }
    public required string Device { get; init; }
    public DateTimeOffset FirstSeen { get; init; }
    public DateTimeOffset LastSeen { get; init; }
    public string Version { get; init; } = "";
    public string Platform { get; init; } = "";
    /// <summary>자기야가 자리를 풀어 준 때 (그 PC 가 다시 오면 빈자리가 있을 때만 다시 받는다).</summary>
    public DateTimeOffset? Released { get; init; }
}

/// <summary>PC 수가 넘쳐 거절된 시도 (돌려 쓰는 신호).</summary>
public sealed record AttemptRecord
{
    public long KeyId { get; init; }
    public required string Device { get; init; }
    public DateTimeOffset At { get; init; }
    public required string Code { get; init; }
    public string Version { get; init; } = "";
    public string Platform { get; init; } = "";
}

/// <summary>키 하나를 잠근 채로 하는 일 (같은 키로 두 PC 가 동시에 와도 PC 수를 넘지 않게).</summary>
public interface IKeyLock
{
    KeyRecord Key { get; }
    IReadOnlyList<DeviceRecord> Devices { get; }
    Task SaveDeviceAsync(DeviceRecord device, CancellationToken ct);
    Task AddAttemptAsync(AttemptRecord attempt, CancellationToken ct);
}

public interface IKeyStore
{
    Task EnsureSchemaAsync(CancellationToken ct);

    /// <summary>새 키 (Id 는 저장소가 정한다).</summary>
    Task<KeyRecord> AddKeyAsync(KeyRecord key, CancellationToken ct);

    Task<IReadOnlyList<KeyRecord>> KeysAsync(CancellationToken ct);

    Task<KeyRecord?> FindAsync(long id, CancellationToken ct);

    /// <summary>모든 키의 PC (관리 화면 목록용 — 키가 몇십 개라 한 번에).</summary>
    Task<IReadOnlyList<DeviceRecord>> AllDevicesAsync(CancellationToken ct);

    Task<IReadOnlyList<DeviceRecord>> DevicesAsync(long keyId, CancellationToken ct);

    /// <summary>그때 이후의 거절된 시도 (새것부터 · 최대 <paramref name="limit"/>).</summary>
    Task<IReadOnlyList<AttemptRecord>> AttemptsAsync(long? keyId, DateTimeOffset since, int limit, CancellationToken ct);

    /// <summary>이름 · 메모 · 기한 · PC 수 · 끊은 때를 바꾼다. 없는 키면 false.</summary>
    Task<bool> UpdateKeyAsync(KeyRecord key, CancellationToken ct);

    /// <summary>그 키의 PC 자리를 풀어 준다. 없는 PC 면 false.</summary>
    Task<bool> ReleaseDeviceAsync(long keyId, string device, DateTimeOffset at, CancellationToken ct);

    /// <summary>
    /// 해시가 맞는 키를 잠그고 <paramref name="work"/> 를 한다 (없는 키면 null 을 넘긴다).
    /// <paramref name="work"/> 가 던지면 아무것도 남기지 않는다.
    /// </summary>
    Task<T> WithKeyAsync<T>(string hash, Func<IKeyLock?, Task<T>> work, CancellationToken ct);

    /// <summary>오래된 시도 기록 지우기.</summary>
    Task<int> TrimAttemptsAsync(DateTimeOffset before, CancellationToken ct);
}
