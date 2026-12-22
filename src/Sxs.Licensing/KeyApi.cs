using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sxs.Licensing;

/// <summary>앱 → 키 서버: 「이 키를 이 PC 에서 쓰고 싶어요」.</summary>
public sealed record ActivateRequest
{
    [JsonPropertyName("key")] public required string Key { get; init; }
    [JsonPropertyName("device")] public required string Device { get; init; }
    [JsonPropertyName("version")] public string Version { get; init; } = "";
    [JsonPropertyName("platform")] public string Platform { get; init; } = "";
}

/// <summary>키 서버 → 앱. 된 때는 <see cref="Lease"/>, 안 된 때는 <see cref="Code"/>.</summary>
public sealed record ActivateReply
{
    [JsonPropertyName("lease")] public string? Lease { get; init; }
    [JsonPropertyName("code")] public string? Code { get; init; }
}

/// <summary>서버가 키를 안 받은 까닭.</summary>
public enum Denial
{
    /// <summary>없는 키 (잘못 옮겨 적었거나 지운 키). 「틀린 모양」 도 서버는 이것으로 답한다.</summary>
    Unknown,
    /// <summary>자기야가 끊은 키.</summary>
    Revoked,
    /// <summary>기한이 지난 키.</summary>
    Expired,
    /// <summary>이 키로 쓸 수 있는 PC 수를 다 씀.</summary>
    TooManyDevices,
}

public static class DenialCodes
{
    public const string Unknown = "unknown";
    public const string Revoked = "revoked";
    public const string Expired = "expired";
    public const string TooManyDevices = "too_many_devices";

    public static string Of(Denial denial) => denial switch
    {
        Denial.Revoked => Revoked,
        Denial.Expired => Expired,
        Denial.TooManyDevices => TooManyDevices,
        _ => Unknown,
    };

    public static Denial? Parse(string? code) => code switch
    {
        Unknown => Denial.Unknown,
        Revoked => Denial.Revoked,
        Expired => Denial.Expired,
        TooManyDevices => Denial.TooManyDevices,
        _ => null,
    };
}

/// <summary>키 서버에 물어본 결과.</summary>
public abstract record Activation
{
    private Activation() { }

    public sealed record Granted(string Lease) : Activation;

    public sealed record Refused(Denial Denial) : Activation;

    /// <summary>닿지 못함 · 서버가 이상한 답을 함 (그때는 저장된 사용권으로 연다).</summary>
    public sealed record Unreachable(string Why) : Activation;
}

public interface IKeyServer
{
    /// <summary>던지지 않는다 (취소만 빼고): 안 되면 <see cref="Activation.Unreachable"/>.</summary>
    Task<Activation> ActivateAsync(ActivateRequest request, CancellationToken ct);
}

/// <summary>진짜 키 서버에 묻기 (<c>POST /v1/activate</c>).</summary>
public sealed class KeyClient : IKeyServer
{
    /// <summary>릴리스가 묻는 곳.</summary>
    public static readonly Uri DefaultServer = new("https://key.nabomhalang.co.kr/");

    /// <summary>다른 서버로 돌릴 때 (시험용). 서버가 달라도 사용권 서명은 앱에 박힌 공개키로만 믿는다.</summary>
    public const string ServerVariable = "SXS_KEY_SERVER";

    /// <summary>한 번 묻는 데 기다리는 시간. 넘으면 저장된 사용권으로 연다.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    private readonly HttpClient _http;
    private readonly Uri _activate;

    public KeyClient(HttpClient http, Uri server)
    {
        _http = http;
        _activate = new Uri(server, "v1/activate");
    }

    /// <summary>릴리스에서 쓰는 것 (환경 변수가 있으면 그 서버).</summary>
    public static KeyClient CreateDefault()
    {
        var server = Environment.GetEnvironmentVariable(ServerVariable) is { Length: > 0 } custom
            && Uri.TryCreate(custom.EndsWith('/') ? custom : custom + "/", UriKind.Absolute, out var uri) ? uri : DefaultServer;
        var http = new HttpClient { Timeout = Timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SxsHelper/1");
        return new KeyClient(http, server);
    }

    public async Task<Activation> ActivateAsync(ActivateRequest request, CancellationToken ct)
    {
        try
        {
            using var response = await _http.PostAsJsonAsync(_activate, request, ct).ConfigureAwait(false);
            ActivateReply? reply = null;
            try { reply = await response.Content.ReadFromJsonAsync<ActivateReply>(ct).ConfigureAwait(false); }
            catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException) { }

            if (response.StatusCode == HttpStatusCode.OK && reply?.Lease is { Length: > 0 } lease) return new Activation.Granted(lease);
            // 거절은 서버가 아는 까닭을 JSON 으로 줄 때만 믿는다 — Cloudflare 가 막은 403 (HTML) 같은 것은 「닿지 못함」
            if (response.StatusCode == HttpStatusCode.Forbidden && DenialCodes.Parse(reply?.Code) is { } denial) return new Activation.Refused(denial);
            return new Activation.Unreachable($"HTTP {(int)response.StatusCode}");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new Activation.Unreachable("timeout"); }
        catch (HttpRequestException e) { return new Activation.Unreachable(e.HttpRequestError.ToString()); }
    }
}
