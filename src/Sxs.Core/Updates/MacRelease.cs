using System.Globalization;
using System.Text.Json;

namespace Sxs.Core.Updates;

/// <summary>GitHub 릴리스 목록 답에서 맥 판이 새로 나왔는지 본다.</summary>
public static class MacRelease
{
    /// <summary>맥 묶음 파일 이름의 끝 (릴리스에 이것이 없으면 윈도우만 나온 버전이라 건너뛴다).</summary>
    public const string AssetSuffix = "-mac.zip";

    /// <summary>
    /// 지금(current)보다 새 버전 가운데 맥 묶음이 붙은 가장 새것, 없으면 null. 꼴이 다르면 JsonException.
    /// 시험판(0.10.0-beta.1)은 시험판을 쓰는 사람에게만 알린다. 정식 0.10.0 은 0.10.0-beta.n 보다 새것이다.
    /// </summary>
    public static UpdateOffer? Offer(string json, string current)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException("릴리스 목록이 아니에요");
        bool beta = current.Contains('-', StringComparison.Ordinal);
        UpdateOffer? best = null;
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            if (release.ValueKind != JsonValueKind.Object || !release.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String)
                throw new JsonException("릴리스 답에 tag_name 이 없어요");
            if (Is(release, "draft") || (Is(release, "prerelease") && !beta)) continue;
            string version = tag.GetString()!.TrimStart('v');
            if (!IsNewer(version, best?.Version ?? current) || MacBundle(release) is not { } size) continue;
            string notes = release.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String ? body.GetString()! : "";
            best = new UpdateOffer(version, notes, size);
        }
        return best;
    }

    private static bool Is(JsonElement release, string name) => release.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>붙어 있는 맥 묶음의 크기 (없으면 null).</summary>
    private static long? MacBundle(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.ValueKind != JsonValueKind.Object || !asset.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String) continue;
            if (!name.GetString()!.EndsWith(AssetSuffix, StringComparison.OrdinalIgnoreCase)) continue;
            return asset.TryGetProperty("size", out var s) && s.TryGetInt64(out long n) ? n : 0;
        }
        return null;
    }

    /// <summary>숫자 부분(1.2.3)이 같으면 시험판 번호까지 본다: beta.2 &lt; beta.10 &lt; 꼬리 없음(정식).</summary>
    private static bool IsNewer(string version, string than)
    {
        if (VersionOrder.IsNewer(version, than)) return true;
        if (VersionOrder.IsNewer(than, version) || Core(version) != Core(than)) return false;
        return BetaNumber(version) > BetaNumber(than);
    }

    private static string Core(string version) => version.Split('-')[0];

    /// <summary>beta.3 → 3 · 꼬리가 없으면(정식) 가장 큼 · 못 읽는 꼬리는 가장 작음.</summary>
    private static int BetaNumber(string version)
    {
        int cut = version.IndexOf('-', StringComparison.Ordinal);
        if (cut < 0) return int.MaxValue;
        return int.TryParse(version.AsSpan(version.LastIndexOf('.') + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && version.LastIndexOf('.') > cut ? n : -1;
    }
}
