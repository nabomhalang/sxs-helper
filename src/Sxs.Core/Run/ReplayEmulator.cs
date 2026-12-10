using Sxs.Core.Emulators;
using Sxs.Core.Vision;

namespace Sxs.Core.Run;

/// <summary>
/// 시험용: 에뮬레이터 대신 저장해 둔 화면을 차례로 보여 준다. PowerShell 판의 lib/replay.ps1.
/// 화면 한 장을 **두 번 찍을 때까지** 보여 주고 다음 장으로 간다 (매크로가 누르기 직전 한 번 더 보는 것까지 같은 화면).
/// 누르기 · 셸 명령은 보내지 않고 기록에 「(시험)」 으로만 남긴다. 다 보여 주면 <see cref="Ended"/> 가 켜지고 마지막 장을 계속 보여 준다.
/// </summary>
public sealed class ReplayEmulator : IEmulator
{
    private readonly IReadOnlyList<string> _files;
    private readonly Action<string> _say;
    private readonly Action? _onCapture;
    private readonly string _name;
    private int _calls;
    private int _loadedIndex = -1;
    private Shot _loaded = new(null, null, "");

    /// <param name="files">저장 화면 파일들 (보여 줄 순서대로).</param>
    /// <param name="say">기록 한 줄.</param>
    /// <param name="onCapture">찍을 때마다 (가짜 시계에 「찍는 데 드는 시간」 을 더할 때).</param>
    /// <param name="name">기록에 적히는 에뮬레이터 이름 (PowerShell 판의 재생은 고른 에뮬레이터 이름을 그대로 적는다).</param>
    public ReplayEmulator(IReadOnlyList<string> files, Action<string> say, Action? onCapture = null, string name = "재생")
    {
        if (files.Count == 0) throw new ArgumentException("재생할 화면이 없어요.");
        _files = files;
        _say = say;
        _onCapture = onCapture;
        _name = name;
    }

    /// <summary>폴더의 PNG 를 이름 순으로 (<see cref="NameOrder"/>).</summary>
    public static IReadOnlyList<string> FilesIn(string dir) =>
        Directory.GetFiles(dir, "*.png").OrderBy(f => Path.GetFileName(f)!, NameOrder).ToList();

    /// <summary>
    /// 화면 파일을 보여 주는 순서. PowerShell 판의 <c>Sort-Object Name</c> (윈도우의 낱말 정렬)과 같게 맞춘 것:
    /// 대소문자는 안 가리고, 붙임표(-)와 작은따옴표는 건너뛰고 견주며, 기호 → 숫자 → 글자 순이다
    /// (list-top.png → list-top2.png → list-top-back.png · a_b.png → a2.png).
    /// 컴퓨터의 언어 설정에 따라 달라지지 않게 직접 정해 둔다.
    /// </summary>
    public static IComparer<string> NameOrder { get; } = Comparer<string>.Create(CompareNames);

    private static int CompareNames(string a, string b)
    {
        static string Key(string s) => s.ToLowerInvariant().Replace("-", "", StringComparison.Ordinal).Replace("'", "", StringComparison.Ordinal);
        static int Class(char c) => char.IsLetter(c) ? 2 : char.IsDigit(c) ? 1 : 0;
        string ka = Key(a), kb = Key(b);
        for (int i = 0; i < Math.Min(ka.Length, kb.Length); i++)
        {
            char x = ka[i], y = kb[i];
            if (x == y) continue;
            return Class(x) != Class(y) ? Class(x) - Class(y) : x.CompareTo(y);
        }
        if (ka.Length != kb.Length) return ka.Length - kb.Length;
        // 붙임표만 다른 이름: 짧은 것 먼저, 그래도 같으면 글자 그대로
        return a.Length != b.Length ? a.Length - b.Length : string.CompareOrdinal(a, b);
    }

    public EmulatorKind Kind => EmulatorKind.Ld;
    public string Name => _name;

    /// <summary>화면을 다 보여 줬다 → 매크로가 다음 바퀴 맨 위에서 멈춘다.</summary>
    public bool Ended { get; private set; }

    /// <summary>방금 보여 준 화면의 파일. 아직 한 번도 안 찍었으면 null.</summary>
    public string? CurrentFile => _loadedIndex >= 0 ? _files[_loadedIndex] : null;

    /// <summary>읽지 못한 화면 파일 (끝이 잘린 그림). 그 자리에는 아무 화면도 아닌 그림을 보여 줬다.</summary>
    public List<string> Unreadable { get; } = [];

    public Task<string?> PrepareAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);

    public Task<bool?> IsRunningAsync(CancellationToken ct = default) => Task.FromResult<bool?>(true);

    public Task<ScreenSetting?> ReadScreenAsync(CancellationToken ct = default) => Task.FromResult<ScreenSetting?>(null);

    public Task<Shot> CaptureAsync(CancellationToken ct = default)
    {
        int index = _calls / 2;
        _calls++;
        if (index >= _files.Count)
        {
            Ended = true;
            index = _files.Count - 1;
        }
        if (index != _loadedIndex)
        {
            _loaded = Load(_files[index]);
            _loadedIndex = index;
        }
        _onCapture?.Invoke();
        return Task.FromResult(_loaded);
    }

    private Shot Load(string file)
    {
        byte[] png = File.ReadAllBytes(file);
        try
        {
            return new Shot(Picture.Load(png), png, "");
        }
        catch (InvalidDataException)
        {
            // 끝이 잘린 그림: PowerShell 판은 아래가 빈 채로 읽어 「모르는 화면」 으로 봤다 → 여기서도 아무 화면과도 안 맞는 그림을 준다
            if (!Unreadable.Contains(file)) Unreadable.Add(file);
            return new Shot(Nothing, png, "");
        }
    }

    /// <summary>어느 기준 그림과도 안 맞는 900 x 1600 (한 가지 밝은 자주색).</summary>
    private static readonly Picture Nothing = Fill(900, 1600, 255, 0, 255);

    private static Picture Fill(int width, int height, byte r, byte g, byte b)
    {
        var rgb = new byte[width * height * 3];
        for (int i = 0; i < rgb.Length; i += 3)
        {
            rgb[i] = r;
            rgb[i + 1] = g;
            rgb[i + 2] = b;
        }
        return new Picture(width, height, rgb);
    }

    public Task<string?> ShellAsync(string command, int timeoutMs = 20000, CancellationToken ct = default)
    {
        int index = Math.Min(Math.Max(0, _calls - 1) / 2, _files.Count - 1);
        _say($"  (시험) {Path.GetFileName(_files[index])} · {command}");
        return Task.FromResult<string?>("");
    }

    public async Task<bool> PressAsync(int x, int y, int x2, int y2, int durationMs, CancellationToken ct = default) =>
        await ShellAsync($"input swipe {x} {y} {x2} {y2} {durationMs}", ct: ct) is not null;

    public async Task<bool> KeyAsync(int key, CancellationToken ct = default) =>
        await ShellAsync($"input keyevent {key}", ct: ct) is not null;
}
