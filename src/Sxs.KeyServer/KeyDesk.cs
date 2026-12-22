using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Sxs.Licensing;

namespace Sxs.KeyServer;

/// <summary>앱이 물은 결과.</summary>
public abstract record ActivateResult
{
    private ActivateResult() { }

    public sealed record Granted(string Lease) : ActivateResult;

    public sealed record Refused(Denial Denial) : ActivateResult;

    /// <summary>앱이 보낼 리 없는 모양 (PC 값이 틀림 등) — 400.</summary>
    public sealed record Bad(string Why) : ActivateResult;
}

/// <summary>관리 화면 목록의 한 줄.</summary>
public sealed record KeyView(KeyRecord Key, int ActiveDevices, DateTimeOffset? LastSeen, string? LastVersion, int RecentAttempts, KeyStatus Status);

public enum KeyStatus { Unused, Active, Expired, Revoked }

/// <summary>관리 화면 키 하나.</summary>
public sealed record KeyDetail(KeyView View, IReadOnlyList<DeviceRecord> Devices, IReadOnlyList<AttemptRecord> Attempts);

/// <summary>서명 키 (서버만 가진다).</summary>
public sealed class LeaseSigner(ECDsa key, string kid)
{
    public string Kid { get; } = kid;

    public string Sign(Lease lease) => LeaseToken.Sign(lease with { Kid = Kid }, key);

    /// <summary>PKCS#8 PEM 파일에서.</summary>
    public static LeaseSigner FromPemFile(string path, string kid)
    {
        var key = ECDsa.Create();
        key.ImportFromPem(File.ReadAllText(path));
        if (key.KeySize != 256) throw new InvalidOperationException("서명 키는 P-256 이어야 해요");
        return new LeaseSigner(key, kid);
    }

    /// <summary>앱에 넣을 공개키 (SubjectPublicKeyInfo · base64).</summary>
    public string PublicKey => Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
}

/// <summary>
/// 키 서버가 하는 일. 앱의 물음(<see cref="ActivateAsync"/>)과 관리(만들기 · 끊기 · 기한 · PC 수).
/// PC 세기: 자리를 풀어 주지 않았고 <see cref="StaleAfter"/> 안에 본 PC 만 센다.
/// </summary>
public sealed partial class KeyDesk(IKeyStore store, LeaseSigner signer, TimeProvider time, ILogger<KeyDesk> log)
{
    /// <summary>사용권 기한 (서버에 다시 닿지 못해도 이만큼은 연다).</summary>
    public static readonly TimeSpan LeaseFor = TimeSpan.FromDays(3);

    /// <summary>이만큼 안 본 PC 는 세지 않는다 (윈도우를 다시 깔아 바뀐 PC 가 자리를 계속 차지하지 않게).</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromDays(14);

    /// <summary>관리 화면에 보이는 거절된 시도 기간.</summary>
    public static readonly TimeSpan AttemptsShown = TimeSpan.FromDays(14);

    public const int MaxWho = 40;
    public const int MaxNote = 200;
    public const int MostDevices = 10;

    public async Task<ActivateResult> ActivateAsync(ActivateRequest request, CancellationToken ct)
    {
        if (request.Device is not { } device || !DeviceShape().IsMatch(device)) return new ActivateResult.Bad("device");
        string version = Clip(request.Version, 40);
        string platform = Clip(request.Platform, 16);
        if (KeyCode.Normalize(request.Key) is not { } body)
        {
            log.LogInformation("activate refused unknown (shape) dev {Device}", device[..8]);
            return new ActivateResult.Refused(Denial.Unknown);
        }

        var now = Now();
        var result = await store.WithKeyAsync<ActivateResult>(KeyCode.Hash(body), async held =>
        {
            if (held is null) return new ActivateResult.Refused(Denial.Unknown);
            var key = held.Key;
            if (key.Revoked is not null) return new ActivateResult.Refused(Denial.Revoked);
            if (key.Until is { } until && until <= now) return new ActivateResult.Refused(Denial.Expired);

            var mine = held.Devices.FirstOrDefault(d => d.Device == device);
            bool counted = mine is not null && Counts(mine, now);
            int others = held.Devices.Count(d => d.Device != device && Counts(d, now));
            // 자리는 먼저 온 PC 부터 MaxDevices 대까지 — 관리 화면에서 PC 수를 줄이면 나중에 온 PC 부터 못 받는다
            bool seated = counted && held.Devices.Where(d => Counts(d, now))
                .OrderBy(d => d.FirstSeen).ThenBy(d => d.Device, StringComparer.Ordinal)
                .Take(key.MaxDevices).Any(d => d.Device == device);
            if (counted ? !seated : others >= key.MaxDevices)
            {
                await held.AddAttemptAsync(new AttemptRecord { KeyId = key.Id, Device = device, At = now, Code = DenialCodes.TooManyDevices, Version = version, Platform = platform }, ct);
                return new ActivateResult.Refused(Denial.TooManyDevices);
            }
            await held.SaveDeviceAsync(new DeviceRecord
            {
                KeyId = key.Id,
                Device = device,
                FirstSeen = mine?.FirstSeen ?? now,
                LastSeen = now,
                Version = version,
                Platform = platform,
                Released = null,
            }, ct);
            var leaseUntil = now + LeaseFor;
            if (key.Until is { } keyUntil && keyUntil < leaseUntil) leaseUntil = keyUntil;
            return new ActivateResult.Granted(signer.Sign(new Lease
            {
                Kid = signer.Kid,
                Who = key.Who,
                Tail = key.Tail,
                Device = device,
                KeyUntilSeconds = key.Until?.ToUnixTimeSeconds(),
                UntilSeconds = leaseUntil.ToUnixTimeSeconds(),
                IssuedSeconds = now.ToUnixTimeSeconds(),
            }));
        }, ct);

        string tail = KeyCode.Tail(body);
        if (result is ActivateResult.Refused refused) log.LogInformation("activate refused {Code} key …{Tail} dev {Device}", DenialCodes.Of(refused.Denial), tail, device[..8]);
        else log.LogInformation("activate granted key …{Tail} dev {Device} {Platform} {Version}", tail, device[..8], platform, version);
        return result;
    }

    /// <summary>새 키. 돌려주는 몸통은 이때 한 번만 보인다 (DB 에는 해시만).</summary>
    public async Task<(KeyRecord Key, string Body)> CreateAsync(string who, string? note, int? days, int maxDevices, CancellationToken ct)
    {
        who = CleanWho(who);
        var now = Now();
        string body = KeyCode.New();
        var key = await store.AddKeyAsync(new KeyRecord
        {
            Hash = KeyCode.Hash(body),
            Tail = KeyCode.Tail(body),
            Who = who,
            Note = Clip(note, MaxNote),
            Created = now,
            Until = days is { } d ? EndOfDay(now.AddDays(d)) : null,
            MaxDevices = Math.Clamp(maxDevices, 1, MostDevices),
        }, ct);
        log.LogInformation("key created …{Tail} id {Id}", key.Tail, key.Id);
        return (key, body);
    }

    public async Task<IReadOnlyList<KeyView>> ListAsync(CancellationToken ct)
    {
        var now = Now();
        var keys = await store.KeysAsync(ct);
        var devices = (await store.AllDevicesAsync(ct)).ToLookup(d => d.KeyId);
        var attempts = (await store.AttemptsAsync(null, now - AttemptsShown, 1000, ct)).ToLookup(a => a.KeyId);
        return [.. keys.Select(k => View(k, devices[k.Id], attempts[k.Id].Count(), now))];
    }

    public async Task<KeyDetail?> DetailAsync(long id, CancellationToken ct)
    {
        var now = Now();
        if (await store.FindAsync(id, ct) is not { } key) return null;
        var devices = await store.DevicesAsync(id, ct);
        var attempts = await store.AttemptsAsync(id, now - AttemptsShown, 30, ct);
        return new KeyDetail(View(key, devices, attempts.Count, now), devices, attempts);
    }

    public Task<bool> RevokeAsync(long id, CancellationToken ct) => ChangeAsync(id, k => k with { Revoked = k.Revoked ?? Now() }, "revoked", ct);

    public Task<bool> RestoreAsync(long id, CancellationToken ct) => ChangeAsync(id, k => k with { Revoked = null }, "restored", ct);

    /// <summary>기한 늘리기: 지금 기한(지났으면 오늘)부터 <paramref name="days"/> 일. null = 기한 없음.</summary>
    public Task<bool> ExtendAsync(long id, int? days, CancellationToken ct) => ChangeAsync(id, k =>
    {
        if (days is not { } d) return k with { Until = null };
        var now = Now();
        var from = k.Until is { } u && u > now ? u : now;
        return k with { Until = EndOfDay(from.AddDays(d)) };
    }, "extended", ct);

    public Task<bool> SetMaxDevicesAsync(long id, int max, CancellationToken ct) =>
        ChangeAsync(id, k => k with { MaxDevices = Math.Clamp(max, 1, MostDevices) }, "max", ct);

    public Task<bool> EditAsync(long id, string who, string? note, CancellationToken ct)
    {
        string clean = CleanWho(who);
        return ChangeAsync(id, k => k with { Who = clean, Note = Clip(note, MaxNote) }, "edited", ct);
    }

    public async Task<bool> ReleaseAsync(long id, string device, CancellationToken ct)
    {
        bool ok = await store.ReleaseDeviceAsync(id, device, Now(), ct);
        if (ok) log.LogInformation("device released key {Id} dev {Device}", id, device.Length >= 8 ? device[..8] : device);
        return ok;
    }

    /// <summary>찾기 (명령줄 — id 또는 끝 5자).</summary>
    public async Task<KeyRecord?> FindAsync(string idOrTail, CancellationToken ct)
    {
        if (long.TryParse(idOrTail, out long id)) return await store.FindAsync(id, ct);
        string tail = idOrTail.Trim().ToUpperInvariant();
        var hits = (await store.KeysAsync(ct)).Where(k => k.Tail == tail).ToList();
        return hits.Count == 1 ? hits[0] : null;
    }

    private async Task<bool> ChangeAsync(long id, Func<KeyRecord, KeyRecord> change, string what, CancellationToken ct)
    {
        if (await store.FindAsync(id, ct) is not { } key) return false;
        bool ok = await store.UpdateKeyAsync(change(key), ct);
        if (ok) log.LogInformation("key {What} …{Tail} id {Id}", what, key.Tail, id);
        return ok;
    }

    private static KeyView View(KeyRecord key, IEnumerable<DeviceRecord> devices, int attempts, DateTimeOffset now)
    {
        var list = devices.ToList();
        var last = list.MaxBy(d => d.LastSeen);
        var status = key.Revoked is not null ? KeyStatus.Revoked
            : key.Until is { } u && u <= now ? KeyStatus.Expired
            : list.Count == 0 ? KeyStatus.Unused
            : KeyStatus.Active;
        return new KeyView(key, list.Count(d => Counts(d, now)), last?.LastSeen, last?.Version, attempts, status);
    }

    /// <summary>자리를 차지하는 PC 인가.</summary>
    public static bool Counts(DeviceRecord device, DateTimeOffset now) => device.Released is null && device.LastSeen > now - StaleAfter;

    private DateTimeOffset Now() => DateTimeOffset.FromUnixTimeSeconds(time.GetUtcNow().ToUnixTimeSeconds());

    /// <summary>한국 시각으로 그날 끝 (23:59:59) — 「12월 31일까지」 가 그날 밤까지 되게.</summary>
    public static DateTimeOffset EndOfDay(DateTimeOffset at)
    {
        var kst = at.ToOffset(Kst.BaseUtcOffset);
        return new DateTimeOffset(kst.Year, kst.Month, kst.Day, 23, 59, 59, Kst.BaseUtcOffset).ToUniversalTime();
    }

    public static readonly TimeZoneInfo Kst = FindKst();

    private static TimeZoneInfo FindKst()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Seoul"); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("KST", TimeSpan.FromHours(9), "KST", "KST");
        }
    }

    private static string CleanWho(string? who)
    {
        string clean = Clip(who, MaxWho);
        if (clean.Length == 0) throw new ArgumentException("누구에게 줄 키인지 적어 주세요");
        return clean;
    }

    private static string Clip(string? text, int max)
    {
        string clean = new string((text ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length > max ? clean[..max] : clean;
    }

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex DeviceShape();
}
