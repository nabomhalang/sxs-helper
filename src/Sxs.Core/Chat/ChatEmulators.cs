namespace Sxs.Core.Chat;

/// <summary>엔터로 보내기가 반응하는 에뮬레이터 창 (프로세스 이름으로 안다).</summary>
public static class ChatEmulators
{
    public const string BlueStacks = "bluestacks";
    public const string Ld = "ld";
    public const string MuMu = "mumu";
    public const string Nox = "nox";

    private static readonly (string Process, string Id)[] Known =
    [
        ("HD-Player", BlueStacks),
        ("dnplayer", Ld),
        ("MuMuPlayer", MuMu),
        ("MuMuNxDevice", MuMu),
        ("NemuPlayer", MuMu),
        ("Nox", Nox),
    ];

    /// <summary>프로세스 이름(확장자 없이)이 에뮬레이터면 그 id, 아니면 null.</summary>
    public static string? FromProcess(string? processName)
    {
        if (string.IsNullOrEmpty(processName)) return null;
        if (processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) processName = processName[..^4];
        foreach (var (process, id) in Known)
            if (string.Equals(process, processName, StringComparison.OrdinalIgnoreCase)) return id;
        return null;
    }

    public static string Label(string id) => id switch
    {
        BlueStacks => "블루스택",
        Ld => "LD플레이어",
        MuMu => "MuMu",
        Nox => "녹스",
        _ => id,
    };

    /// <summary>창에 보일 순서.</summary>
    public static readonly IReadOnlyList<string> Order = [BlueStacks, Ld, MuMu, Nox];
}
