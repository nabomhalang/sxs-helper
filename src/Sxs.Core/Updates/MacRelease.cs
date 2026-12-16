using System.Text.Json;

namespace Sxs.Core.Updates;

/// <summary>GitHub 「가장 새 릴리스」 답에서 맥 판이 새로 나왔는지 본다.</summary>
public static class MacRelease
{
    /// <summary>맥 묶음 파일 이름의 끝 (릴리스에 이것이 없으면 윈도우만 나온 버전이라 알리지 않는다).</summary>
    public const string AssetSuffix = "-mac.zip";

    /// <summary>지금(current)보다 새 버전이고 맥 묶음이 붙어 있으면 안내, 아니면 null. 꼴이 다르면 JsonException.</summary>
    public static UpdateOffer? Offer(string json, string current)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String)
            throw new JsonException("릴리스 답에 tag_name 이 없어요");
        string version = tag.GetString()!.TrimStart('v');
        if (!VersionOrder.IsNewer(version, than: current)) return null;
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var asset in assets.EnumerateArray())
        {
            if (!asset.TryGetProperty("name", out var name) || name.GetString()?.EndsWith(AssetSuffix, StringComparison.OrdinalIgnoreCase) != true) continue;
            long size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out long n) ? n : 0;
            string notes = root.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String ? body.GetString()! : "";
            return new UpdateOffer(version, notes, size);
        }
        return null;
    }
}
