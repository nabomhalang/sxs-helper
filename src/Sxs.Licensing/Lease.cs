using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sxs.Licensing;

/// <summary>
/// 사용권: 키 서버가 「이 키는 이 PC 에서 언제까지 써도 된다」 고 서명한 쪽지.
/// 앱은 공개키만 가지고 있어서 사용권을 고치거나 다른 PC 로 옮기면 서명 · PC 값이 안 맞는다.
/// 서버에 닿지 못할 때는 저장해 둔 사용권이 맞으면 <see cref="Until"/> 까지 그대로 연다.
/// </summary>
public sealed record Lease
{
    public const int Version = 1;

    [JsonPropertyName("v")] public int V { get; init; } = Version;

    /// <summary>서명한 비밀키 이름 (키를 바꿀 때 옛것 · 새것을 같이 믿으려고).</summary>
    [JsonPropertyName("kid")] public required string Kid { get; init; }

    /// <summary>자기야가 키를 만들 때 적은 이름 (설정 › 키 에 보인다).</summary>
    [JsonPropertyName("who")] public required string Who { get; init; }

    /// <summary>키 끝 5자.</summary>
    [JsonPropertyName("tail")] public required string Tail { get; init; }

    /// <summary>이 사용권을 받은 PC (<see cref="DeviceCode"/>).</summary>
    [JsonPropertyName("dev")] public required string Device { get; init; }

    /// <summary>키 자체의 기한 (유닉스 초 · 없으면 기한 없음).</summary>
    [JsonPropertyName("key_until")] public long? KeyUntilSeconds { get; init; }

    /// <summary>이 사용권의 기한 (유닉스 초 · 서버에 다시 닿지 못해도 여기까지는 연다).</summary>
    [JsonPropertyName("until")] public required long UntilSeconds { get; init; }

    /// <summary>서버가 서명한 때 (유닉스 초).</summary>
    [JsonPropertyName("iat")] public required long IssuedSeconds { get; init; }

    [JsonIgnore] public DateTimeOffset Until => DateTimeOffset.FromUnixTimeSeconds(UntilSeconds);
    [JsonIgnore] public DateTimeOffset Issued => DateTimeOffset.FromUnixTimeSeconds(IssuedSeconds);
    [JsonIgnore] public DateTimeOffset? KeyUntil => KeyUntilSeconds is { } s ? DateTimeOffset.FromUnixTimeSeconds(s) : null;
}

/// <summary>사용권을 열어 본 결과.</summary>
public enum LeaseVerdict
{
    Ok,
    /// <summary>모양이 틀림 (점 · base64 · JSON · 판 번호).</summary>
    Malformed,
    /// <summary>모르는 비밀키 이름.</summary>
    UnknownSigner,
    /// <summary>서명이 안 맞음 (고쳤거나 다른 서버).</summary>
    BadSignature,
    /// <summary>다른 PC 의 사용권.</summary>
    OtherDevice,
    /// <summary>기한이 지남.</summary>
    Expired,
    /// <summary>지금이 서명한 때보다 한참 이름 (시계를 되돌림).</summary>
    ClockBack,
}

/// <summary>사용권 문자열 = <c>base64url(본문 JSON) "." base64url(ECDSA P-256 · SHA-256 서명 64바이트)</c>.</summary>
public static class LeaseToken
{
    /// <summary>시계가 조금 틀린 PC 를 봐주는 폭 (서명한 때 · 마지막으로 본 때보다 이만큼 일러도 받는다).</summary>
    public static readonly TimeSpan ClockSlack = TimeSpan.FromHours(1);

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>서버만 부른다: 비밀키로 서명한 사용권 문자열.</summary>
    public static string Sign(Lease lease, ECDsa key)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(lease, Json);
        byte[] signature = key.SignData(body, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return Base64Url(body) + "." + Base64Url(signature);
    }

    /// <summary>서명 · 모양만 본다 (PC · 기한은 <see cref="Check"/>).</summary>
    public static LeaseVerdict Read(string? token, LeaseTrust trust, out Lease? lease)
    {
        lease = null;
        if (string.IsNullOrEmpty(token) || token.Length > 4096) return LeaseVerdict.Malformed;
        int dot = token.IndexOf('.');
        if (dot <= 0 || dot != token.LastIndexOf('.') || dot == token.Length - 1) return LeaseVerdict.Malformed;
        byte[] body, signature;
        try
        {
            body = FromBase64Url(token[..dot]);
            signature = FromBase64Url(token[(dot + 1)..]);
        }
        catch (FormatException) { return LeaseVerdict.Malformed; }

        Lease? read;
        try { read = JsonSerializer.Deserialize<Lease>(body, Json); }
        catch (JsonException) { return LeaseVerdict.Malformed; }
        if (read is null || read.V != Lease.Version || string.IsNullOrEmpty(read.Device)) return LeaseVerdict.Malformed;
        if (trust.Find(read.Kid) is not { } key) return LeaseVerdict.UnknownSigner;
        if (signature.Length != 64 || !key.VerifyData(body, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            return LeaseVerdict.BadSignature;
        lease = read;
        return LeaseVerdict.Ok;
    }

    /// <summary>
    /// 이 PC 에서 지금 써도 되는 사용권인가.
    /// <paramref name="seen"/> = 이 PC 에서 마지막으로 본 시각 (시계를 되돌려 옛 사용권을 다시 쓰는 것을 막는다).
    /// </summary>
    public static LeaseVerdict Check(string? token, LeaseTrust trust, string device, DateTimeOffset now, DateTimeOffset? seen, out Lease? lease)
    {
        var verdict = Read(token, trust, out lease);
        if (verdict != LeaseVerdict.Ok) return verdict;
        var read = lease!;
        if (!string.Equals(read.Device, device, StringComparison.Ordinal)) return LeaseVerdict.OtherDevice;
        if (now < read.Issued - ClockSlack || (seen is { } s && now < s - ClockSlack)) return LeaseVerdict.ClockBack;
        if (now > read.Until) return LeaseVerdict.Expired;
        return LeaseVerdict.Ok;
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string text)
    {
        if (text.Length == 0) throw new FormatException("빈 조각");
        foreach (char c in text)
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) throw new FormatException("base64url 글자가 아님");
        string padded = text.Replace('-', '+').Replace('_', '/');
        padded += (padded.Length % 4) switch { 2 => "==", 3 => "=", 0 => "", _ => throw new FormatException("길이") };
        return Convert.FromBase64String(padded);
    }
}

/// <summary>믿는 공개키들 (이름 → 공개키). 앱에는 <see cref="Release"/> 가 박힌다.</summary>
public sealed class LeaseTrust
{
    private readonly Dictionary<string, ECDsa> _keys = new(StringComparer.Ordinal);

    public LeaseTrust(IReadOnlyDictionary<string, string> publicKeys)
    {
        foreach (var (kid, spki) in publicKeys)
        {
            var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(spki), out _);
            if (key.KeySize != 256) throw new ArgumentException($"{kid}: P-256 공개키가 아니에요");
            _keys[kid] = key;
        }
    }

    public ECDsa? Find(string? kid) => kid is not null && _keys.TryGetValue(kid, out var key) ? key : null;

    public IReadOnlyCollection<string> Names => _keys.Keys;

    /// <summary>릴리스에 들어가는 공개키 (키 서버의 비밀키와 짝). 비밀키를 바꾸면 새 이름으로 하나 더 넣고, 옛것은 한 판 뒤에 뺀다.</summary>
    public static LeaseTrust Release { get; } = new(ReleaseKeys.All);
}
