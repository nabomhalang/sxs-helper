using System.Text;
using System.Text.RegularExpressions;
using Sxs.Core.Vision;

namespace Sxs.Core.Emulators;

/// <summary>셸 명령으로 다루는 에뮬레이터의 같은 부분: 명령 넘기기 · 찍기 · 누르기 · 키 · wm 으로 화면 설정 읽기.</summary>
public abstract partial class ShellEmulator(IHost host, EmulatorOptions options) : IEmulator
{
    /// <summary>화면을 찍어 글자(base64)로 받는 명령. 받고 나면 에뮬레이터 안의 파일은 지운다.</summary>
    public const string CaptureCommand = "screencap -p /data/local/tmp/sxsm.png && base64 /data/local/tmp/sxsm.png; rm -f /data/local/tmp/sxsm.png";

    /// <summary>이보다 작으면 화면 그림이 아니다 (오류 글 따위).</summary>
    public const int MinPngBytes = 10000;

    // 한 번에 하나만 넘긴다 (LD 는 동시에 부르면 안쪽 통로가 막힌 적이 있다)
    private readonly SemaphoreSlim _one = new(1, 1);

    protected IHost Host { get; } = host;
    protected EmulatorOptions Options { get; } = options;

    /// <summary>셸 명령을 넘길 프로그램 (PrepareAsync 가 정한다).</summary>
    protected string? ShellExe { get; set; }

    /// <summary>명령 앞에 붙는 인자 (예: 「-s 0」 · 「-s 127.0.0.1:16384 shell」).</summary>
    protected string ShellPrefix { get; set; } = "";

    public abstract EmulatorKind Kind { get; }
    public abstract string Name { get; }
    public abstract Task<string?> PrepareAsync(CancellationToken ct = default);
    public abstract Task<bool?> IsRunningAsync(CancellationToken ct = default);

    public async Task<string?> ShellAsync(string command, int timeoutMs = 20000, CancellationToken ct = default)
    {
        if (ShellExe is null) throw new InvalidOperationException("먼저 PrepareAsync 를 불러야 해요.");
        await _one.WaitAsync(ct);
        try
        {
            return await Host.RunAsync(ShellExe, $"{ShellPrefix} \"{command}\"", timeoutMs, ct);
        }
        finally
        {
            _one.Release();
        }
    }

    public async Task<Shot> CaptureAsync(CancellationToken ct = default)
    {
        for (int attempt = 0; ; attempt++)
        {
            string? output = await ShellAsync(CaptureCommand, 30000, ct);
            if (string.IsNullOrEmpty(output)) return new Shot(null, null, "에뮬레이터가 화면을 주지 않았어요");
            byte[]? png = DecodeCapture(output);
            if (png is null) return new Shot(null, null, "받은 것이 화면 그림이 아니에요");
            try
            {
                return new Shot(Picture.Load(png), png, "");
            }
            catch (InvalidDataException)
            {
                // 받다가 끝이 잘린 화면: 아래가 빈 채로 판정하지 않고 바로 한 번 더
                if (attempt >= 1) return new Shot(null, null, "화면 그림이 끝까지 오지 않았어요 (두 번)");
            }
        }
    }

    /// <summary>
    /// 셸이 준 글자에서 PNG 를 꺼낸다: base64 글자만 남기고(줄바꿈 따위를 버림) 끝의 「=」 를 다시 맞춘다.
    /// 받다가 끊겨 네 글자 묶음에 한 글자만 남았으면 그 글자는 버린다 — 어디서 끊겼든 「끝까지 안 온 그림」 으로 가서 다시 찍게.
    /// base64 가 아니거나 <see cref="MinPngBytes"/> 보다 작으면 null.
    /// </summary>
    public static byte[]? DecodeCapture(string output)
    {
        var clean = new StringBuilder(output.Length);
        foreach (char c in output)
            if (c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/' or '=') clean.Append(c);
        string text = clean.ToString().TrimEnd('=');
        if (text.Length % 4 == 1) text = text[..^1];
        text += new string('=', (4 - text.Length % 4) % 4);
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(text);
        }
        catch (FormatException)
        {
            return null;
        }
        return bytes.Length < MinPngBytes ? null : bytes;
    }

    public async Task<bool> PressAsync(int x, int y, int x2, int y2, int durationMs, CancellationToken ct = default) =>
        await ShellAsync($"input swipe {x} {y} {x2} {y2} {durationMs}", ct: ct) is not null;

    public async Task<bool> KeyAsync(int key, CancellationToken ct = default) =>
        await ShellAsync($"input keyevent {key}", ct: ct) is not null;

    public virtual async Task<ScreenSetting?> ReadScreenAsync(CancellationToken ct = default) =>
        ParseWm(await ShellAsync("wm size; wm density", ct: ct) ?? "");

    /// <summary>
    /// 「wm size; wm density」 의 답을 읽는다. 「Override」 줄이 있으면 그쪽이 지금 쓰는 값이다.
    /// 예: Physical size: 1600x900 / Physical density: 240
    /// </summary>
    public static ScreenSetting? ParseWm(string output)
    {
        (int W, int H)? size = null;
        int? dpi = null;
        foreach (string kind in new[] { "Physical", "Override" })
        {
            if (WmSize().Matches(output).FirstOrDefault(m => m.Groups[1].Value == kind) is { } s)
                size = (int.Parse(s.Groups[2].Value), int.Parse(s.Groups[3].Value));
            if (WmDensity().Matches(output).FirstOrDefault(m => m.Groups[1].Value == kind) is { } d)
                dpi = int.Parse(d.Groups[2].Value);
        }
        return size is { } found && dpi is { } density ? new ScreenSetting(found.W, found.H, density) : null;
    }

    [GeneratedRegex(@"(Physical|Override) size:\s*(\d{1,5})x(\d{1,5})")]
    private static partial Regex WmSize();

    [GeneratedRegex(@"(Physical|Override) density:\s*(\d{1,5})")]
    private static partial Regex WmDensity();
}

/// <summary>adb 로 다루는 에뮬레이터 (MuMu · 블루스택) 의 같은 부분: 서버 띄우기 · 연결.</summary>
public abstract partial class AdbEmulator(IHost host, EmulatorOptions options) : ShellEmulator(host, options)
{
    /// <summary>adb 서버를 띄우고 serial 에 연결한다. 실패하면 false.</summary>
    protected async Task<bool> ConnectAsync(string adb, string serial, CancellationToken ct)
    {
        // adb 서버를 먼저 따로 띄운다. 첫 명령이 서버를 띄우면 그 출력 통로를 서버가 계속 잡고 있어 멈출 수 있다
        await Host.StartAsync(adb, "start-server", 15000, ct);
        string? answer = await Host.RunAsync(adb, "connect " + serial, 15000, ct);
        if (answer is not null && ConnectFailed().IsMatch(answer)) return false;
        ShellExe = adb;
        ShellPrefix = $"-s {serial} shell";
        return true;
    }

    [GeneratedRegex("cannot|failed|unable", RegexOptions.IgnoreCase)]
    private static partial Regex ConnectFailed();
}
