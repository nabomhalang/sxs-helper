using System.Net;
using System.Net.Http.Headers;

namespace Sxs.Core.Maps;

/// <summary>받아 온 것. <see cref="Body"/> 가 null 이면 「전에 받은 것과 같다」.</summary>
public sealed record GatherReply(byte[]? Body, string? Tag);

/// <summary>사이트에서 파일 하나를 받는 길 (시험할 때는 가짜로).</summary>
public interface IGatherWeb
{
    /// <param name="tag">전에 받을 때 사이트가 준 표시 (같으면 다시 안 받는다)</param>
    /// <exception cref="Exception">못 받았을 때 (<see cref="GatherStore.IsFetchFailure"/>)</exception>
    Task<GatherReply> GetAsync(Uri from, string? tag, int maxBytes, CancellationToken ct);
}

public sealed class GatherWeb : IGatherWeb
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
        Timeout = TimeSpan.FromSeconds(20),
    };

    public async Task<GatherReply> GetAsync(Uri from, string? tag, int maxBytes, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, from);
        if (tag is not null && EntityTagHeaderValue.TryParse(tag, out var known)) request.Headers.IfNoneMatch.Add(known);
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotModified) return new GatherReply(null, tag);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var got = new MemoryStream();
        var buffer = new byte[32 * 1024];
        for (int read; (read = await body.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0;)
        {
            got.Write(buffer, 0, read);
            if (got.Length > maxBytes) throw new InvalidDataException("받은 것이 너무 커요");
        }
        return new GatherReply(got.ToArray(), response.Headers.ETag?.ToString());
    }
}

/// <summary>
/// 받은 지도 자료 · 재료 그림을 이 컴퓨터에 두는 곳. 인터넷이 안 돼도 전에 받은 지도가 열리고, 사이트에는 하루 한 번만 묻는다.
/// </summary>
public sealed class GatherStore(string folder, IGatherWeb web)
{
    private const int MaxData = 8 * 1024 * 1024, MaxIcon = 1024 * 1024;

    /// <summary>이만큼 지나면 바뀐 것이 있는지 다시 묻는다.</summary>
    public static readonly TimeSpan Fresh = TimeSpan.FromDays(1);

    private readonly string _data = Path.Combine(folder, "gathermap.json"), _tag = Path.Combine(folder, "gathermap.tag"), _icons = Path.Combine(folder, "icons");

    /// <summary>전에 받아 둔 지도 (없거나 깨졌으면 null).</summary>
    public GatherAtlas? Saved()
    {
        try { return File.Exists(_data) ? GatherAtlas.Parse(File.ReadAllBytes(_data)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { return null; }
    }

    /// <summary>마지막으로 사이트에 물은 때 (받아 둔 것이 없으면 null).</summary>
    public DateTime? CheckedAt()
    {
        try { return File.Exists(_data) && File.Exists(_tag) ? File.GetLastWriteTimeUtc(_tag) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>사이트에서 받는다. 바뀐 것이 없으면 null. 읽을 수 있는 지도일 때만 저장한다.</summary>
    /// <param name="have">지금 쓸 수 있는 지도가 있나 (없으면 표시를 안 보내고 통째로 받는다)</param>
    public async Task<GatherAtlas?> FetchAsync(bool have, CancellationToken ct)
    {
        string? tag = null;
        if (have && File.Exists(_tag)) tag = (await File.ReadAllTextAsync(_tag, ct).ConfigureAwait(false)).Trim();
        var reply = await web.GetAsync(GatherMap.Data, tag, MaxData, ct).ConfigureAwait(false);
        var atlas = reply.Body is null ? null : GatherAtlas.Parse(reply.Body);
        if (atlas is null && !have) throw new InvalidDataException("받은 지도가 없어요");
        try
        {
            Directory.CreateDirectory(folder);
            if (reply.Body is not null) Write(_data, reply.Body);
            Write(_tag, System.Text.Encoding.UTF8.GetBytes(reply.Tag ?? ""));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }       // 저장을 못 해도 지도는 보인다 (다음에 또 받는다)
        return atlas;
    }

    /// <summary>재료 그림 (PNG). 한 번 받으면 계속 쓴다. 못 받으면 null — 모양으로 보인다.</summary>
    public async Task<byte[]?> IconAsync(string icon, CancellationToken ct)
    {
        string file = Path.Combine(_icons, icon);
        try
        {
            if (File.Exists(file) && await File.ReadAllBytesAsync(file, ct).ConfigureAwait(false) is var saved && IsPng(saved)) return saved;
            var body = (await web.GetAsync(GatherMap.Icon(icon), null, MaxIcon, ct).ConfigureAwait(false)).Body;
            if (body is null || !IsPng(body)) return null;
            try
            {
                Directory.CreateDirectory(_icons);
                Write(file, body);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return body;
        }
        catch (Exception e) when (IsFetchFailure(e)) { return null; }
    }

    public static bool IsFetchFailure(Exception e) =>
        e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or InvalidDataException or FormatException;

    private static bool IsPng(byte[] body) => body.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);

    private static void Write(string file, byte[] body)
    {
        string temp = file + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        File.WriteAllBytes(temp, body);
        File.Move(temp, file, overwrite: true);
    }
}
