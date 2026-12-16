using System.Text.Json;

namespace Sxs.Core.Updates;

/// <summary>맥 묶음 하나: 안내 · 받는 주소 · GitHub 가 적어 둔 SHA-256 (없으면 빈 글 — 그때는 스스로 바꿔 끼우지 않는다).</summary>
public sealed record MacPackage(UpdateOffer Offer, string Url, string Sha256);

/// <summary>GitHub 릴리스 목록 답에서 맥 판이 새로 나왔는지 본다.</summary>
public static class MacRelease
{
    /// <summary>맥 묶음 파일 이름의 끝 (릴리스에 이것이 없으면 윈도우만 나온 버전이라 건너뛴다).</summary>
    public const string AssetSuffix = "-mac.zip";

    public static UpdateOffer? Offer(string json, string current) => Find(json, current)?.Offer;

    /// <summary>
    /// 지금(current)보다 새 버전 가운데 맥 묶음이 붙은 가장 새것, 없으면 null. 꼴이 다르면 JsonException.
    /// 시험판(0.10.0-beta.1)은 시험판을 쓰는 사람에게만 알린다. 정식 0.10.0 은 0.10.0-beta.n 보다 새것이다.
    /// </summary>
    public static MacPackage? Find(string json, string current)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException("릴리스 목록이 아니에요");
        bool beta = current.Contains('-', StringComparison.Ordinal);
        MacPackage? best = null;
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            if (release.ValueKind != JsonValueKind.Object || Text(release, "tag_name") is not { } tag)
                throw new JsonException("릴리스 답에 tag_name 이 없어요");
            if (Is(release, "draft") || (Is(release, "prerelease") && !beta)) continue;
            string version = tag.TrimStart('v');
            if (!VersionOrder.IsNewer(version, best?.Offer.Version ?? current) || MacBundle(release) is not { } bundle) continue;
            best = new MacPackage(new UpdateOffer(version, Text(release, "body") ?? "", bundle.Size), bundle.Url, bundle.Sha256);
        }
        return best;
    }

    private static bool Is(JsonElement release, string name) => release.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement item, string name) => item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>붙어 있는 맥 묶음 (없으면 null).</summary>
    private static (long Size, string Url, string Sha256)? MacBundle(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.ValueKind != JsonValueKind.Object || Text(asset, "name") is not { } name) continue;
            if (!name.EndsWith(AssetSuffix, StringComparison.OrdinalIgnoreCase)) continue;
            string digest = Text(asset, "digest") ?? "";
            string sha = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) && digest.Length == 7 + 64 ? digest[7..].ToLowerInvariant() : "";
            return (asset.TryGetProperty("size", out var s) && s.TryGetInt64(out long n) ? n : 0, Text(asset, "browser_download_url") ?? "", sha);
        }
        return null;
    }
}
