namespace Sxs.Core.Emulators;

/// <summary>이 컴퓨터에서 하는 일 (파일 보기 · 레지스트리 · 프로그램 돌리기). 시험에서는 가짜로 바꾼다.</summary>
public interface IHost
{
    bool FileExists(string path);

    bool DirectoryExists(string path);

    /// <summary>글 파일을 줄마다. 못 읽으면 null.</summary>
    IReadOnlyList<string>? ReadLines(string path);

    /// <summary>폴더 아래(depth 단계까지)에서 그 이름의 첫 파일. 없으면 null.</summary>
    string? FindFile(string dir, string fileName, int depth);

    string? Env(string name);

    /// <summary>레지스트리 값. key 는 「HKLM\SOFTWARE\…」 꼴. 없으면 null.</summary>
    string? RegistryValue(string key, string name);

    /// <summary>레지스트리 키 바로 아래 키들: 키마다 (값 이름 → 값).</summary>
    IReadOnlyList<IReadOnlyDictionary<string, string>> RegistryChildren(string key);

    /// <summary>켜져 있는 그 이름(예: HD-Player.exe)의 프로세스마다 명령줄 (못 읽은 것은 빈 글자).</summary>
    IReadOnlyList<string> CommandLines(string processName);

    /// <summary>프로그램 하나를 돌려 표준 출력을 받는다. 시간이 넘으면 끄고 null · 못 띄워도 null.</summary>
    Task<string?> RunAsync(string exe, string arguments, int timeoutMs, CancellationToken ct = default);

    /// <summary>
    /// 출력을 받지 않고 띄워서 끝나기를 waitMs 까지만 기다린다
    /// (adb start-server 용: 첫 명령이 서버를 띄우면 그 출력 통로를 서버가 계속 잡고 있어 멈출 수 있다).
    /// </summary>
    Task StartAsync(string exe, string arguments, int waitMs, CancellationToken ct = default);
}

/// <summary>윈도우 경로 다루기. 리눅스에서 시험해도 같은 글자가 나오게 직접 잇는다.</summary>
internal static class WinPath
{
    public static string Join(string dir, string rest) => dir.TrimEnd('\\') + "\\" + rest;

    /// <summary>파일이 든 폴더 (없으면 빈 글자).</summary>
    public static string Parent(string path)
    {
        int cut = path.LastIndexOf('\\');
        return cut <= 0 ? "" : path[..cut];
    }
}
