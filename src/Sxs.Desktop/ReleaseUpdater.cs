using System.Net.Http;
using Sxs.Core.Updates;

namespace Sxs.Desktop;

/// <summary>
/// 맥 판 새 버전 확인: 맥 묶음이 붙은 릴리스 가운데 지금보다 새것이 있으면 알린다 (시험판은 시험판을 쓰는 사람에게만).
/// 스스로 바꿔 끼우지는 않는다 (개발자 서명이 없어 새 앱을 맥이 다시 확인한다) — 창이 받는 곳만 연다.
/// </summary>
internal sealed class ReleaseUpdater(string? current = null) : IUpdater
{
    private const string Api = "https://api.github.com/repos/nabomhalang/sxs-helper/releases?per_page=30";

    public bool CanUpdate => AppInfo.BundlePath is not null && !AppInfo.Version.StartsWith("0.0.0", StringComparison.Ordinal);
    public string CurrentVersion { get; } = current ?? AppInfo.Version;

    public async Task<UpdateOffer?> CheckAsync(CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SxsHelper");
        string json = await http.GetStringAsync(Api, ct).ConfigureAwait(false);
        return MacRelease.Offer(json, CurrentVersion);
    }

    public Task DownloadAsync(Action<int> progress, CancellationToken ct) => Task.CompletedTask;

    public void ApplyAndRestart() { }
}
