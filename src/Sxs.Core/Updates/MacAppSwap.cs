namespace Sxs.Core.Updates;

/// <summary>
/// 맥 앱 묶음(.app 폴더)을 새것으로 바꿔 끼우는 일의 파일 부분. 새 묶음은 앱과 **같은 폴더** 안의 숨은 폴더에 풀어 두고 이름만 바꾼다
/// → 바꾸는 순간이 짧고, 못 바꾸면 옛것이 그대로 돌아온다.
/// </summary>
public static class MacAppSwap
{
    /// <summary>새 묶음 · 옛 묶음을 잠깐 두는 숨은 폴더 이름의 앞.</summary>
    public const string StagePrefix = ".SxsHelper-update-";

    public const string OldName = "old.app";

    /// <summary>스스로 바꿔 끼울 수 없는 까닭, 할 수 있으면 null.</summary>
    public static string? WhyNot(string? bundle)
    {
        if (bundle is null) return "앱 묶음에서 켠 것이 아니에요";
        // 내려받은 자리에서 바로 열면 맥이 읽기만 되는 가짜 자리에서 돌린다 → 진짜 앱이 어디 있는지 모른다
        if (bundle.Contains("/AppTranslocation/", StringComparison.Ordinal)) return "앱을 응용 프로그램 폴더로 옮긴 뒤에 할 수 있어요";
        try
        {
            string probe = NewStage(bundle);
            Directory.Delete(probe);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "앱이 있는 폴더에 쓸 수 없어요";
        }
    }

    /// <summary>앱 옆에 빈 숨은 폴더를 만든다.</summary>
    public static string NewStage(string bundle)
    {
        string stage = Path.Combine(Home(bundle), StagePrefix + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(stage);
        return stage;
    }

    /// <summary>지금 앱을 숨은 폴더로 치우고 새것을 그 자리에. 새것을 못 놓으면 옛것을 되돌리고 예외를 던진다.</summary>
    public static void Swap(string bundle, string fresh, string stage)
    {
        string old = Path.Combine(stage, OldName);
        Directory.Move(bundle, old);
        try
        {
            Directory.Move(fresh, bundle);
        }
        catch
        {
            Directory.Move(old, bundle);
            throw;
        }
    }

    public static void Remove(string? stage)
    {
        if (stage is null || !Path.GetFileName(stage).StartsWith(StagePrefix, StringComparison.Ordinal)) return;
        try { if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>받다가 꺼진 적이 있으면 남은 숨은 폴더를 치운다 (방금 것은 아직 쓰는 중일 수 있어 놔둔다).</summary>
    public static void Sweep(string? bundle, DateTime utcNow)
    {
        if (bundle is null) return;
        try
        {
            foreach (string stage in Directory.EnumerateDirectories(Home(bundle), StagePrefix + "*"))
                if (utcNow - Directory.GetLastWriteTimeUtc(stage) > TimeSpan.FromHours(1)) Remove(stage);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static string Home(string bundle) => Path.GetDirectoryName(bundle.TrimEnd('/')) ?? throw new IOException("앱이 있는 폴더를 모르겠어요");
}
