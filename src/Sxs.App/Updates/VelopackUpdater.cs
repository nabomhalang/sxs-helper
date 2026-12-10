using System.IO;
using System.Net.Http;
using Sxs.Core.Updates;
using Velopack;
using Velopack.Sources;

namespace Sxs.App.Updates;

/// <summary>Velopack 으로 GitHub Releases 에서 새 버전을 찾아 받고 바꿔 끼운다.</summary>
internal sealed class VelopackUpdater : IUpdater
{
    private readonly UpdateManager _manager;
    private UpdateInfo? _found;

    public VelopackUpdater()
    {
        var feed = Environment.GetEnvironmentVariable(AppInfo.FeedVariable);
        _manager = string.IsNullOrWhiteSpace(feed)
            ? new UpdateManager(new SimpleWebSource(AppInfo.FeedUrl))
            : new UpdateManager(feed);
    }

    /// <summary>Setup.exe 로 깔았거나 Portable 묶음을 푼 것이면 true. 소스에서 바로 켠 것은 false.</summary>
    public bool CanUpdate => _manager.IsInstalled;

    public bool IsPortable => _manager.IsInstalled && _manager.IsPortable;

    public string CurrentVersion => _manager.CurrentVersion?.ToString() ?? AppInfo.Version;

    public async Task<UpdateOffer?> CheckAsync(CancellationToken ct)
    {
        _found = await _manager.CheckForUpdatesAsync().WaitAsync(ct);
        if (_found is null) return null;
        var target = _found.TargetFullRelease;
        // 바뀐 부분만 담은 묶음(delta)으로 받을 수 있으면 그 크기를, 아니면 전체 크기를 알려 준다
        var deltas = _found.DeltasToTarget ?? [];
        var bytes = deltas.Length > 0 ? deltas.Sum(d => d.Size) : target.Size;
        return new UpdateOffer(target.Version.ToString(), target.NotesMarkdown ?? "", bytes);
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
internal sealed class DemoUpdater(string state) : IUpdater
{
    public bool CanUpdate => state != "dev";
    public string CurrentVersion => "0.0.1";

    public Task<UpdateOffer?> CheckAsync(CancellationToken ct) => state switch
    {
        "uptodate" => Task.FromResult<UpdateOffer?>(null),
        "checkfailed" => Task.FromException<UpdateOffer?>(new HttpRequestException("No such host is known. (api.github.com:443)")),
        _ => Task.FromResult<UpdateOffer?>(new UpdateOffer("0.0.2",
            "- 새 버전이 나오면 알림 창이 떠요\n- 「지금 업데이트」 를 누르면 받아서 바꿔 끼우고 다시 켜져요\n- 설정은 업데이트해도 그대로 남아요",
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
