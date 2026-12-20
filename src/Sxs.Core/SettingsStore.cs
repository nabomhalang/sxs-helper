using System.Text.Json;

namespace Sxs.Core;

/// <summary>설정 파일 읽기 · 쓰기. 파일이 없거나 깨져 있어도 앱은 기본값으로 켜진다.</summary>
public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public string FilePath { get; } = path;

    /// <summary>읽다가 깨진 파일을 만나면 옮겨 둔 곳 (없으면 null).</summary>
    public string? QuarantinedFile { get; private set; }

    public AppSettings Load()
    {
        QuarantinedFile = null;
        if (!File.Exists(FilePath)) return new AppSettings();
        try
        {
            var text = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(text, Json) ?? new AppSettings();
            // 파일에 "dungeon": null 이라고 적혀 있어도 기본값으로 읽는다
            if (settings.Dungeon is null) settings = settings with { Dungeon = new DungeonSettings() };
            if (settings.Homework is null) settings = settings with { Homework = new Homework.HomeworkSettings() };
            if (settings.Window is null) settings = settings with { Window = new Layout.WindowSettings() };
            if (settings.Calc is null) settings = settings with { Calc = new Calc.CalcSettings() };
            if (settings.Emulator is null) settings = settings with { Emulator = new Emulators.EmulatorSettings() };
            if (settings.Chat is null) settings = settings with { Chat = new Chat.ChatSettings() };
            if (settings.Chat.Spots is null) settings = settings with { Chat = settings.Chat with { Spots = new Dictionary<string, Chat.SendSpot>(StringComparer.Ordinal) } };
            // 계정 목록: 옛 파일(목록 없음)은 지금 설정이 「기본 계정」 · 쉬는 계정에 담긴 설정이 null 이어도 꺼낼 때 기본값
            return Accounts.AccountBook.Normalize(settings);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // 깨진 파일은 지우지 않고 옆에 옮겨 둔다 (무엇이 들어 있었는지 볼 수 있게)
            if (e is JsonException)
            {
                var bad = FilePath + ".bad";
                try { File.Move(FilePath, bad, overwrite: true); QuarantinedFile = bad; } catch (IOException) { }
            }
            return new AppSettings();
        }
    }

    /// <summary>임시 파일에 다 쓴 뒤 바꿔 끼운다. 쓰다가 꺼져도 반쯤 쓴 파일이 남지 않는다.</summary>
    public void Save(AppSettings settings)
    {
        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, Json));
        File.Move(temp, FilePath, overwrite: true);
    }
}
