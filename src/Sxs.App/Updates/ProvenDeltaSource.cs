using Sxs.Core.Updates;
using Velopack;
using Velopack.Logging;
using Velopack.Sources;

namespace Sxs.App.Updates;

/// <summary>
/// 새 버전 목록을 받아서, delta 가 깔린 버전부터 빠짐없이 이어지는지 확인하고 넘겨준다.
/// 이어지지 않으면 목록에서 delta 를 빼서 전체 묶음을 받게 한다.
/// (Velopack 은 이어지는지 안 보고 일단 얹어 보다가 실패한 뒤에야 전체를 받는다.
///  그러면 알림 창에 적은 크기와 실제로 받는 크기가 달라진다.)
/// </summary>
internal sealed class ProvenDeltaSource(IUpdateSource inner) : IUpdateSource
{
    public async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel,
        Guid? stagingId = null, VelopackAsset? latestLocalRelease = null)
    {
        var feed = await inner.GetReleaseFeed(logger, appId, channel, stagingId, latestLocalRelease).ConfigureAwait(false);
        var assets = feed.Assets ?? [];
        var fulls = assets.Where(a => a.Type == VelopackAssetType.Full).Select(a => a.Version).ToList();
        var deltas = assets.Where(a => a.Type == VelopackAssetType.Delta).Select(a => a.Version).ToList();

        // 얹을 바탕(깔 때 받은 전체 묶음)이 없으면 Velopack 이 알아서 전체를 받는다
        if (latestLocalRelease is null || fulls.Count == 0 || deltas.Count == 0) return feed;

        var installed = latestLocalRelease.Version;
        var target = fulls.Max()!;
        if (target.CompareTo(installed) <= 0) return feed;
        if (DeltaChain.IsComplete(fulls, deltas, installed, target)) return feed;

        logger.Info($"Deltas from {installed} to {target} are not a complete chain in this feed. Using the full package.");
        return new VelopackAssetFeed { Assets = assets.Where(a => a.Type != VelopackAssetType.Delta).ToArray() };
    }

    public Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset releaseEntry, string localFile,
        Action<int> progress, CancellationToken cancelToken = default)
        => inner.DownloadReleaseEntry(logger, releaseEntry, localFile, progress, cancelToken);
}
