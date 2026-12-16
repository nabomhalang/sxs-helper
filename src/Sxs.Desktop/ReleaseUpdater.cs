using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using Sxs.Core.Updates;

namespace Sxs.Desktop;

/// <summary>
/// 맥 판 업데이트: 맥 묶음이 붙은 릴리스 가운데 지금보다 새것을 알리고(시험판은 시험판을 쓰는 사람에게만),
/// 누르면 받아서 → GitHub 에 적힌 SHA-256 · 서명 · 앱 id · 버전을 맞춰 보고 → 앱을 바꿔 끼우고 다시 켠다.
/// 앱이 있는 폴더에 쓸 수 없거나 맞춰 볼 값이 없으면 <see cref="CanReplace"/> 가 false — 창이 받는 곳만 연다.
/// </summary>
/// <param name="current">지금 버전 (점검용으로 바꿔 볼 때)</param>
/// <param name="api">릴리스 목록 주소 (점검용)</param>
/// <param name="exit">앱 끄기 — 꺼진 뒤에 새 앱이 켜진다</param>
internal sealed class ReleaseUpdater(string? current = null, string? api = null, Action? exit = null) : IUpdater
{
    private const string Api = "https://api.github.com/repos/nabomhalang/sxs-helper/releases?per_page=30";

    /// <summary>
    /// 앱이 꺼지기를 기다렸다가 새 앱을 켠다 ($1 앱 pid · $2 앱 자리 · $3 숨은 폴더 · $4 앱 id). 못 켜면 옛 앱을 되돌려 켠다.
    /// ad-hoc 서명은 판마다 달라서 맥이 준 권한이 새 앱에는 안 먹고 목록에만 남는다 → 지워서 「허용하기」 로 깨끗이 다시 받게 한다.
    /// </summary>
    private const string Relaunch = """
        i=0
        while kill -0 "$1" 2>/dev/null && [ "$i" -lt 150 ]; do sleep 0.1; i=$((i + 1)); done
        for kind in Accessibility ScreenCapture; do /usr/bin/tccutil reset "$kind" "$4"; done >/dev/null 2>&1
        /usr/bin/open "$2" || { mv "$2" "$3/broken.app" && mv "$3/old.app" "$2" && /usr/bin/open "$2"; }
        case "$3" in */.SxsHelper-update-*) rm -rf "$3" ;; esac
        """;

    private readonly Lazy<string?> _whyNot = new(() => MacAppSwap.WhyNot(AppInfo.BundlePath));
    private MacPackage? _found;
    private string? _stage, _fresh;

    public bool CanUpdate => AppInfo.BundlePath is not null && !AppInfo.Version.StartsWith("0.0.0", StringComparison.Ordinal);
    public bool CanReplace => _whyNot.Value is null && _found is { Sha256.Length: 64, Url.Length: > 0 };
    public string CurrentVersion { get; } = current ?? AppInfo.Version;

    public async Task<UpdateOffer?> CheckAsync(CancellationToken ct)
    {
        using var http = Http();
        http.Timeout = TimeSpan.FromSeconds(15);
        _found = MacRelease.Find(await http.GetStringAsync(api ?? Api, ct).ConfigureAwait(false), CurrentVersion);
        return _found?.Offer;
    }

    public async Task DownloadAsync(Action<int> progress, CancellationToken ct)
    {
        if (_found is not { } package || AppInfo.BundlePath is not { } bundle || !CanReplace)
            throw new InvalidOperationException(_whyNot.Value ?? "받을 것을 모르겠어요");
        MacAppSwap.Remove(_stage);
        _fresh = null;
        string stage = _stage = MacAppSwap.NewStage(bundle);
        try
        {
            string zip = Path.Combine(stage, "new.zip");
            string sha = await FetchAsync(package, zip, p => progress(p * 95 / 100), ct).ConfigureAwait(false);
            if (sha != package.Sha256) throw new InvalidDataException("받은 파일이 올라온 것과 달라요");
            string unpacked = Path.Combine(stage, "new");
            await RunAsync("/usr/bin/ditto", ["-x", "-k", zip, unpacked], ct).ConfigureAwait(false);
            File.Delete(zip);
            if (Directory.GetDirectories(unpacked, "*.app") is not [var fresh]) throw new InvalidDataException("받은 묶음에 앱이 없어요");
            await RunAsync("/usr/bin/codesign", ["--verify", "--deep", "--strict", fresh], ct).ConfigureAwait(false);
            string id = await IdAsync(fresh, ct).ConfigureAwait(false);
            if (id != await IdAsync(bundle, ct).ConfigureAwait(false)) throw new InvalidDataException($"다른 앱이에요 ({id})");
            string version = await RunAsync(Path.Combine(fresh, "Contents", "MacOS", "SxsHelper"), ["--version"], ct).ConfigureAwait(false);
            if (version != package.Offer.Version) throw new InvalidDataException($"버전이 달라요 ({version})");
            _fresh = fresh;
            progress(100);
        }
        catch
        {
            MacAppSwap.Remove(stage);
            _stage = null;
            throw;
        }
    }

    public void ApplyAndRestart()
    {
        if (_fresh is not { } fresh || _stage is not { } stage || AppInfo.BundlePath is not { } bundle) throw new InvalidOperationException("받아 둔 것이 없어요");
        string id = IdAsync(bundle, CancellationToken.None).GetAwaiter().GetResult();
        MacAppSwap.Swap(bundle, fresh, stage);
        _fresh = null;
        var after = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        foreach (string arg in (string[])["-c", Relaunch, "sxs-update", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), bundle, stage, id])
            after.ArgumentList.Add(arg);
        Process.Start(after)?.Dispose();
        exit?.Invoke();
    }

    private static HttpClient Http()
    {
        var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SxsHelper");
        return http;
    }

    /// <summary>파일로 받으면서 SHA-256 을 잰다. 1분 동안 한 조각도 안 오면 그만둔다.</summary>
    private static async Task<string> FetchAsync(MacPackage package, string file, Action<int> progress, CancellationToken ct)
    {
        using var http = Http();
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stall.CancelAfter(TimeSpan.FromMinutes(1));
        try
        {
            using var response = await http.GetAsync(package.Url, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? package.Offer.DownloadBytes, done = 0;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var from = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
            await using var to = File.Create(file);
            var buffer = new byte[128 * 1024];
            int read;
            while ((read = await from.ReadAsync(buffer, stall.Token).ConfigureAwait(false)) > 0)
            {
                stall.CancelAfter(TimeSpan.FromMinutes(1));
                hash.AppendData(buffer, 0, read);
                await to.WriteAsync(buffer.AsMemory(0, read), stall.Token).ConfigureAwait(false);
                done += read;
                if (total > 0) progress((int)Math.Min(100, done * 100 / total));
            }
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("받다가 끊겼어요");
        }
    }

    private static Task<string> IdAsync(string bundle, CancellationToken ct) =>
        RunAsync("/usr/bin/plutil", ["-extract", "CFBundleIdentifier", "raw", "-o", "-", Path.Combine(bundle, "Contents", "Info.plist")], ct);

    /// <summary>끝날 때까지 기다리고 표준 출력을 돌려준다. 0 이 아니게 끝나면 예외.</summary>
    private static async Task<string> RunAsync(string program, string[] args, CancellationToken ct)
    {
        var start = new ProcessStartInfo(program, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(2));
        using var process = Process.Start(start) ?? throw new Win32Exception("켜지 못했어요: " + program);
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            var error = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            if (process.ExitCode != 0) throw new InvalidDataException($"{Path.GetFileName(program)} {process.ExitCode}: {(await error.ConfigureAwait(false)).Trim()}");
            return (await output.ConfigureAwait(false)).Trim();
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw;
        }
    }
}
