using System.IO;
using System.Net.Http;
using Sxs.Core.Updates;
using Velopack;
using Velopack.Sources;

namespace Sxs.App.Updates;

/// <summary>
/// Velopack 으로 GitHub Releases 에서 새 버전을 찾아 받고 바꿔 끼운다.
/// 찾는 길은 둘: 먼저 GitHub API (지난 릴리스 열 개를 다 보여 줘서 여러 버전을 건너뛰어도 delta 로 받을 수 있다),
/// 안 되면 가장 새 릴리스의 파일 주소 (API 는 같은 인터넷 주소에서 한 시간에 60번까지만 답한다).
/// </summary>
internal sealed class VelopackUpdater : IUpdater
{
    /// <summary>Velopack 이 delta 를 이 개수까지만 이어 붙인다 (UpdateOptions.MaximumDeltasBeforeFallback 의 기본값).</summary>
    private const int MaxDeltas = 10;

    private readonly UpdateManager _primary;
    private readonly Func<UpdateManager>? _makeFallback;
    private UpdateManager? _fallback;

    /// <summary>마지막 확인에 쓴 쪽. 받기 · 바꿔 끼우기도 이쪽으로 한다.</summary>
    private UpdateManager _manager;
    private UpdateInfo? _found;

    public VelopackUpdater()
    {
        var feed = Environment.GetEnvironmentVariable(AppInfo.FeedVariable);
        if (string.IsNullOrWhiteSpace(feed))
        {
            // 시험판(1.2.3-beta.1)을 쓰는 사람에게만 다음 시험판도 알려 준다. 정식판은 누구에게나
            _primary = Manager(new GithubSource(AppInfo.RepoUrl, accessToken: null, prerelease: AppInfo.Version.Contains('-')));
            _makeFallback = () => Manager(new SimpleWebSource(AppInfo.FeedUrl));
        }
        else
        {
            // 시험용: 주소(http) 나 폴더를 직접 준다
            var isWeb = Uri.TryCreate(feed, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
            _primary = Manager(isWeb ? new SimpleWebSource(feed) : new SimpleFileSource(new DirectoryInfo(feed)));
        }
        _manager = _primary;
    }

    private static UpdateManager Manager(IUpdateSource source) => new(new ProvenDeltaSource(source));

    /// <summary>마지막 확인을 어느 길로 했는가 (점검용).</summary>
    public string Source => ReferenceEquals(_manager, _fallback) ? "latest-download" : _makeFallback is null ? "custom" : "github-api";

    /// <summary>Setup.exe 로 깔았거나 Portable 묶음을 푼 것이면 true. 소스에서 바로 켠 것은 false.</summary>
    public bool CanUpdate => _primary.IsInstalled;

    public bool IsPortable => _primary.IsInstalled && _primary.IsPortable;

    public string CurrentVersion => _primary.CurrentVersion?.ToString() ?? AppInfo.Version;

    public async Task<UpdateOffer?> CheckAsync(CancellationToken ct)
    {
        try
        {
            _found = await _primary.CheckForUpdatesAsync().WaitAsync(ct);
            _manager = _primary;
        }
        catch (Exception e) when (_makeFallback is not null && e is not OperationCanceledException)
        {
            _fallback ??= _makeFallback();
            _found = await _fallback.CheckForUpdatesAsync().WaitAsync(ct);
            _manager = _fallback;
        }
        if (_found is null) return null;

        var target = _found.TargetFullRelease;
        // Velopack 이 받는 방식 그대로 크기를 센다: 얹을 바탕이 있고 delta 가 이어지면 delta 들만, 아니면 전체
        var deltas = _found.DeltasToTarget ?? [];
        var deltaBytes = deltas.Sum(d => d.Size);
        var viaDelta = _found.BaseRelease is not null && deltas.Length is > 0 and <= MaxDeltas && deltaBytes <= target.Size;
        return new UpdateOffer(target.Version.ToString(), target.NotesMarkdown ?? "", viaDelta ? deltaBytes : target.Size);
    }

    public Task DownloadAsync(Action<int> progress, CancellationToken ct)
    {
        if (_found is null) throw new InvalidOperationException("먼저 새 버전을 확인해야 해요.");
        return _manager.DownloadUpdatesAsync(_found, progress, ct);
    }

    public void ApplyAndRestart()
    {
        if (_found is null) throw new InvalidOperationException("받아 둔 업데이트가 없어요.");
        _manager.ApplyUpdatesAndRestart(_found.TargetFullRelease);
    }

    /// <summary>창 없이 바꿔 끼우기만 하고 다시 켜지 않는다 (명령줄 시험용). 부른 쪽이 곧 꺼져야 한다.</summary>
    public void ApplyAfterExit()
    {
        if (_found is null) throw new InvalidOperationException("받아 둔 업데이트가 없어요.");
        _manager.WaitExitThenApplyUpdates(_found.TargetFullRelease, silent: true, restart: false);
    }
}

/// <summary>업데이트 기능을 못 쓸 때 (Velopack 을 못 띄운 경우).</summary>
internal sealed class NoUpdater : IUpdater
{
    public bool CanUpdate => false;
    public string CurrentVersion => AppInfo.Version;
    public Task<UpdateOffer?> CheckAsync(CancellationToken ct) => Task.FromResult<UpdateOffer?>(null);
    public Task DownloadAsync(Action<int> progress, CancellationToken ct) => Task.CompletedTask;
    public void ApplyAndRestart() { }
}

/// <summary>화면을 그림으로 뽑을 때 쓰는 가짜 (--render). 인터넷에 안 나간다.</summary>
internal sealed class DemoUpdater(string state, string? notes = null) : IUpdater
{
    public bool CanUpdate => state != "dev";
    public string CurrentVersion => "0.0.1";

    public Task<UpdateOffer?> CheckAsync(CancellationToken ct) => state switch
    {
        "uptodate" => Task.FromResult<UpdateOffer?>(null),
        "checkfailed" => Task.FromException<UpdateOffer?>(new HttpRequestException("No such host is known. (api.github.com:443)")),
        _ => Task.FromResult<UpdateOffer?>(new UpdateOffer("0.0.2",
            notes ?? "- 새 버전이 나오면 알림 창이 떠요\n- 「지금 업데이트」 를 누르면 받아서 바꿔 끼우고 다시 켜져요\n- 설정은 업데이트해도 그대로 남아요",
            3_355_443)),
    };

    public Task DownloadAsync(Action<int> progress, CancellationToken ct)
    {
        switch (state)
        {
            case "downloading":
                progress(42);
                return new TaskCompletionSource().Task;      // 그림을 뽑을 때까지 안 끝남
            case "failed":
                progress(17);
                return Task.FromException(new IOException("The response ended prematurely. (ResponseEnded)"));
            default:
                progress(100);
                return Task.CompletedTask;
        }
    }

    public void ApplyAndRestart() { }
}
