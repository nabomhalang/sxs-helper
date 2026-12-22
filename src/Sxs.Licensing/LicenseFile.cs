using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sxs.Licensing;

/// <summary>이 PC 에 적어 두는 것: 넣은 키 · 마지막으로 받은 사용권 · 마지막으로 본 시각.</summary>
public sealed record LicenseData
{
    /// <summary>넣은 키 (몸통 20자).</summary>
    [JsonPropertyName("key")] public string? Key { get; init; }

    /// <summary>마지막으로 받은 사용권 문자열 (서버에 닿지 못할 때 이것으로 연다).</summary>
    [JsonPropertyName("lease")] public string? Lease { get; init; }

    /// <summary>이 PC 에서 마지막으로 본 시각 (유닉스 초) — 시계를 되돌리면 저장된 사용권을 안 믿는다.</summary>
    [JsonPropertyName("seen")] public long? SeenSeconds { get; init; }

    [JsonIgnore] public DateTimeOffset? Seen => SeenSeconds is { } s ? DateTimeOffset.FromUnixTimeSeconds(s) : null;

    public static LicenseData Empty { get; } = new();
}

/// <summary>license.json 읽고 쓰기. 깨진 파일은 빈 것으로 읽는다 (키를 다시 넣으면 된다).</summary>
public sealed class LicenseFile(string path)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public string FilePath { get; } = path;

    public LicenseData Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return LicenseData.Empty;
            return JsonSerializer.Deserialize<LicenseData>(File.ReadAllText(FilePath), Json) ?? LicenseData.Empty;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return LicenseData.Empty;
        }
    }

    /// <summary>적기 (임시 파일에 적고 바꿔 끼운다 — 쓰다 꺼져도 반쯤 적힌 파일이 남지 않게). 못 적으면 false.</summary>
    public bool Save(LicenseData data)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(data, Json));
            File.Move(temp, FilePath, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
