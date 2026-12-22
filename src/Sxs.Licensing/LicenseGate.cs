namespace Sxs.Licensing;

/// <summary>앱을 열어도 되는가.</summary>
public enum Access
{
    /// <summary>키를 넣은 적이 없음.</summary>
    NoKey,
    /// <summary>써도 됨.</summary>
    Open,
    /// <summary>모양이 틀린 키를 적음 (서버에 묻지 않았다).</summary>
    Mistyped,
    /// <summary>서버가 안 받음 (<see cref="LicenseState.Denial"/>).</summary>
    Refused,
    /// <summary>서버에 닿지 못했고 저장된 사용권도 못 씀.</summary>
    Unreachable,
}

/// <summary>지금 상태. <see cref="Offline"/> = 서버에 못 닿아 저장된 사용권으로 열었음.</summary>
public sealed record LicenseState(Access Access, Lease? Lease = null, Denial? Denial = null, bool Offline = false)
{
    /// <summary>쓰는 중에 서버가 키를 안 받았음 — 지금 도는 것은 끊지 않고, 멈추면 (또는 다음에 켤 때) 막힌다.</summary>
    public Denial? RefusedLater { get; init; }

    public bool IsOpen => Access == Access.Open;
}

/// <summary>
/// 키 확인의 흐름 (창과 따로 — 시험하려고).
/// 켤 때 <see cref="StartAsync"/> → 열렸으면 몇 시간마다 <see cref="RefreshAsync"/>. 키 화면에서는 <see cref="EnterAsync"/>.
/// 도는 매크로를 키 때문에 끊지 않는다: 쓰는 중에 거절되면 <see cref="LicenseState.RefusedLater"/> 만 적어 둔다.
/// </summary>
public sealed class LicenseGate
{
    /// <summary>켜 둔 채로 다시 묻는 간격.</summary>
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromHours(6);

    private readonly LicenseFile _file;
    private readonly IKeyServer _server;
    private readonly LeaseTrust _trust;
    private readonly string _device;

    /// <summary>이 PC 의 값 (키 화면에 앞 8자를 보인다 — 자리를 풀어 달라고 할 때).</summary>
    public string Device => _device;
    private readonly string _version;
    private readonly string _platform;
    private readonly Func<DateTimeOffset> _now;

    public LicenseGate(LicenseFile file, IKeyServer server, LeaseTrust trust, string device, string version, string platform, Func<DateTimeOffset>? now = null)
    {
        _file = file;
        _server = server;
        _trust = trust;
        _device = device;
        _version = version;
        _platform = platform;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    public LicenseState State { get; private set; } = new(Access.NoKey);

    /// <summary>저장된 키의 끝 5자 (키 화면에 「…끝이 XXXXX 인 키」 로 보여 줄 때).</summary>
    public string? SavedTail => KeyCode.Normalize(_file.Load().Key) is { } body ? KeyCode.Tail(body) : null;

    /// <summary>
    /// 서버에 묻기 전에 저장된 것만 본다 (켜자마자 창을 바로 열어 두려고 — 키 화면이 잠깐 번쩍이지 않게).
    /// 열 수 있으면 Open · 아니면 null. <see cref="State"/> 는 안 바꾼다 (곧 <see cref="StartAsync"/> 가 정한다).
    /// </summary>
    public LicenseState? Peek()
    {
        var data = _file.Load();
        if (KeyCode.Normalize(data.Key) is null) return null;
        return LeaseToken.Check(data.Lease, _trust, _device, _now(), data.Seen, out var lease) == LeaseVerdict.Ok
            ? new LicenseState(Access.Open, lease)       // 아직 안 물었을 뿐 (못 닿은 것이 아니다 — 설정 › 키 에 「N시간 전에 확인」)
            : null;
    }

    /// <summary>켤 때: 저장된 키를 서버에 묻는다. 서버에 못 닿으면 저장된 사용권으로.</summary>
    public async Task<LicenseState> StartAsync(CancellationToken ct = default)
    {
        var data = _file.Load();
        if (KeyCode.Normalize(data.Key) is not { } body) return State = new LicenseState(Access.NoKey);

        var answer = await AskAsync(body, ct).ConfigureAwait(false);
        var now = _now();
        if (answer is Activation.Granted granted && Fresh(granted.Lease) is { } lease)
        {
            Remember(data with { Key = body, Lease = granted.Lease }, now, lease);
            return State = new LicenseState(Access.Open, lease);
        }
        if (answer is Activation.Refused refused)
        {
            // 키는 남긴다 (자기야가 기한을 늘리거나 되살리면 다음에 켤 때 바로 열리게) · 사용권만 버린다
            Remember(data with { Lease = null }, now);
            return State = new LicenseState(Access.Refused, Denial: refused.Denial);
        }
        // 닿지 못함 (또는 서버가 이상한 사용권을 줌): 저장된 사용권이 이 PC · 지금 맞으면 연다
        if (LeaseToken.Check(data.Lease, _trust, _device, now, data.Seen, out var saved) == LeaseVerdict.Ok)
        {
            Remember(data, now);
            return State = new LicenseState(Access.Open, saved, Offline: true);
        }
        return State = new LicenseState(Access.Unreachable);
    }

    /// <summary>
    /// 키 화면에서 넣은 키. 된 때만 저장한다.
    /// 이미 열려 있으면 (설정에서 키 바꾸기) 안 된 때는 지금 것을 그대로 두고 결과만 돌려준다.
    /// </summary>
    public async Task<LicenseState> EnterAsync(string typed, CancellationToken ct = default)
    {
        LicenseState attempt;
        if (KeyCode.Normalize(typed) is not { } body) attempt = new LicenseState(Access.Mistyped);
        else
        {
            var answer = await AskAsync(body, ct).ConfigureAwait(false);
            if (answer is Activation.Granted granted && Fresh(granted.Lease) is { } lease)
            {
                Remember(_file.Load() with { Key = body, Lease = granted.Lease }, _now(), lease);
                attempt = new LicenseState(Access.Open, lease);
            }
            else if (answer is Activation.Refused refused) attempt = new LicenseState(Access.Refused, Denial: refused.Denial);
            else attempt = new LicenseState(Access.Unreachable);
        }
        if (attempt.IsOpen || !State.IsOpen) State = attempt;
        return attempt;
    }

    /// <summary>켜 둔 채로 다시 묻기. 열려 있을 때만 · 못 닿으면 아무것도 안 바꾼다 · 거절되면 적어 두기만 (닫는 것은 창이 매크로가 멈춘 뒤에).</summary>
    public async Task<LicenseState> RefreshAsync(CancellationToken ct = default)
    {
        if (!State.IsOpen) return State;
        var data = _file.Load();
        if (KeyCode.Normalize(data.Key) is not { } body) return State;
        var answer = await AskAsync(body, ct).ConfigureAwait(false);
        var now = _now();
        if (answer is Activation.Granted granted && Fresh(granted.Lease) is { } lease)
        {
            Remember(data with { Lease = granted.Lease }, now, lease);
            return State = new LicenseState(Access.Open, lease);
        }
        if (answer is Activation.Refused refused)
        {
            Remember(data with { Lease = null }, now);
            return State = State with { RefusedLater = refused.Denial };
        }
        return State;
    }

    /// <summary>방금 서버가 준 사용권: 서명 · 이 PC 만 본다 (서버가 지금 된다고 했으니 이 PC 시계가 조금 틀려도 연다).</summary>
    private Lease? Fresh(string token) =>
        LeaseToken.Read(token, _trust, out var lease) == LeaseVerdict.Ok && string.Equals(lease!.Device, _device, StringComparison.Ordinal) ? lease : null;

    private async Task<Activation> AskAsync(string body, CancellationToken ct)
    {
        var request = new ActivateRequest { Key = body, Device = _device, Version = _version, Platform = _platform };
        try { return await _server.ActivateAsync(request, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e) { return new Activation.Unreachable(e.GetType().Name); }
    }

    /// <summary>
    /// 저장하면서 「마지막으로 본 시각」 을 올린다 (시계를 되돌려 오래된 확인으로 여는 것을 막으려고).
    /// 서버가 방금 사용권을 줬으면 서버 시각(<paramref name="granted"/> 의 발급 시각)으로 다시 맞춘다 —
    /// 이 PC 시계가 한때 앞서 있었어도, 시계를 고치고 한 번 서버에 닿은 뒤에는 서버에 못 닿을 때도 열리게.
    /// </summary>
    private void Remember(LicenseData data, DateTimeOffset now, Lease? granted = null)
    {
        long seen = granted is not null ? granted.IssuedSeconds : Math.Max(data.SeenSeconds ?? 0, now.ToUnixTimeSeconds());
        _file.Save(data with { SeenSeconds = seen });
    }
}
