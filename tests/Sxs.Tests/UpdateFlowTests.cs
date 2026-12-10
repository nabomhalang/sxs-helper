using Sxs.Core.Updates;

namespace Sxs.Tests;

public sealed class UpdateFlowTests
{
    private sealed class FakeUpdater : IUpdater
    {
        public bool CanUpdate { get; set; } = true;
        public string CurrentVersion => "0.0.1";
        public UpdateOffer? Next { get; set; } = new("0.0.2", "- 바뀐 점", 1024);
        public Exception? CheckError { get; set; }
        public Exception? DownloadError { get; set; }
        public Exception? ApplyError { get; set; }
        /// <summary>null 이 아니면 내려받기가 이 일이 끝날 때까지 안 끝난다.</summary>
        public TaskCompletionSource? Gate { get; set; }
        public int[] Reports { get; set; } = [10, 55, 100];
        public int Checks, Downloads, Applies;

        public Task<UpdateOffer?> CheckAsync(CancellationToken ct)
        {
            Checks++;
            return CheckError is null ? Task.FromResult(Next) : Task.FromException<UpdateOffer?>(CheckError);
        }

        public async Task DownloadAsync(Action<int> progress, CancellationToken ct)
        {
            Downloads++;
            foreach (var p in Reports) progress(p);
            if (Gate is not null)
            {
                await using var _ = ct.Register(() => Gate.TrySetCanceled(ct));
                await Gate.Task;
            }
            if (DownloadError is not null) throw DownloadError;
        }

        public void ApplyAndRestart()
        {
            Applies++;
            if (ApplyError is not null) throw ApplyError;
        }
    }

    [Fact]
    public async Task 개발_빌드는_확인하지_않는다()
    {
        var u = new FakeUpdater { CanUpdate = false };
        var flow = new UpdateFlow(u);
        await flow.CheckAsync(manual: true);
        Assert.Equal(UpdatePhase.Unavailable, flow.Phase);
        Assert.Equal(0, u.Checks);
        Assert.False(flow.SheetOpen);
    }

    [Fact]
    public async Task 새_버전이_없으면_알림_창이_안_뜬다()
    {
        var flow = new UpdateFlow(new FakeUpdater { Next = null });
        await flow.CheckAsync(manual: false);
        Assert.Equal(UpdatePhase.UpToDate, flow.Phase);
        Assert.False(flow.SheetOpen);
    }

    [Fact]
    public async Task 새_버전이_있으면_알림_창이_뜨고_누르기_전에는_안_받는다()
    {
        var u = new FakeUpdater();
        var flow = new UpdateFlow(u);
        await flow.CheckAsync(manual: false);

        Assert.Equal(UpdatePhase.Offer, flow.Phase);
        Assert.True(flow.SheetOpen);
        Assert.Equal("0.0.2", flow.Offer!.Version);
        Assert.Equal(0, u.Downloads);
        Assert.Equal(0, u.Applies);
    }

    [Fact]
    public async Task 지금_업데이트를_누르면_받고_바꿔_끼운다()
    {
        var u = new FakeUpdater();
        var flow = new UpdateFlow(u);
        var seen = new List<(UpdatePhase, int)>();
        flow.Changed += () => seen.Add((flow.Phase, flow.Percent));

        await flow.CheckAsync(manual: false);
        await flow.AcceptAsync();

        Assert.Equal(UpdatePhase.Applying, flow.Phase);
        Assert.Equal(1, u.Downloads);
        Assert.Equal(1, u.Applies);
        Assert.Contains((UpdatePhase.Downloading, 0), seen);
        Assert.Contains((UpdatePhase.Downloading, 55), seen);
        Assert.Equal((UpdatePhase.Applying, 100), seen[^1]);
    }

    [Fact]
    public async Task 나중에를_누르면_창만_닫히고_다시_열_수_있다()
    {
        var u = new FakeUpdater();
        var flow = new UpdateFlow(u);
        await flow.CheckAsync(manual: false);

        flow.Later();
        Assert.False(flow.SheetOpen);
        Assert.Equal(UpdatePhase.Offer, flow.Phase);

        // 사람이 「업데이트 확인」 을 다시 누르면 서버에 또 묻지 않고 창만 연다
        await flow.CheckAsync(manual: true);
        Assert.True(flow.SheetOpen);
        Assert.Equal(1, u.Checks);

        // 혼자 도는 확인은 닫아 둔 창을 다시 띄우지 않는다
        flow.Later();
        await flow.CheckAsync(manual: false);
        Assert.False(flow.SheetOpen);
    }

    [Fact]
    public async Task 확인에_실패해도_알림_창은_안_뜬다()
    {
        var u = new FakeUpdater { CheckError = new HttpRequestException("인터넷이 안 돼요") };
        var flow = new UpdateFlow(u);
        await flow.CheckAsync(manual: false);

        Assert.Equal(UpdatePhase.CheckFailed, flow.Phase);
        Assert.Equal("인터넷이 안 돼요", flow.Error);
        Assert.False(flow.SheetOpen);

        // 다시 누르면 다시 확인한다
        u.CheckError = null;
        await flow.CheckAsync(manual: true);
        Assert.Equal(UpdatePhase.Offer, flow.Phase);
        Assert.Null(flow.Error);
    }

    [Fact]
    public async Task 받다가_실패하면_다시_시도할_수_있다()
    {
        var u = new FakeUpdater { DownloadError = new IOException("끊겼어요") };
        var flow = new UpdateFlow(u);
        await flow.CheckAsync(manual: false);
        await flow.AcceptAsync();

        Assert.Equal(UpdatePhase.DownloadFailed, flow.Phase);
        Assert.Equal("끊겼어요", flow.Error);
        Assert.True(flow.SheetOpen);
        Assert.Equal(0, u.Applies);

        u.DownloadError = null;
        await flow.AcceptAsync();
        Assert.Equal(UpdatePhase.Applying, flow.Phase);
        Assert.Equal(2, u.Downloads);
        Assert.Equal(1, u.Applies);
    }

    [Fact]
    public async Task 받는_중에_취소하면_안내로_돌아간다()
    {
        var u = new FakeUpdater { Gate = new TaskCompletionSource(), Reports = [42] };
        var flow = new UpdateFlow(u);
        await flow.CheckAsync(manual: false);

        var running = flow.AcceptAsync();
        Assert.Equal(UpdatePhase.Downloading, flow.Phase);
        Assert.Equal(42, flow.Percent);

        flow.Later();                      // 받는 중에는 창이 안 닫힌다
        Assert.True(flow.SheetOpen);

        flow.Cancel();
        await running;
        Assert.Equal(UpdatePhase.Offer, flow.Phase);
        Assert.Equal(0, u.Applies);
    }

    [Fact]
    public async Task 앱이_바쁘면_다_받아도_바꿔_끼우지_않고_기다린다()
    {
        var u = new FakeUpdater();
        var busy = true;
        var flow = new UpdateFlow(u) { IsBusy = () => busy };
        await flow.CheckAsync(manual: false);
        await flow.AcceptAsync();

        Assert.Equal(UpdatePhase.Waiting, flow.Phase);
        Assert.Equal(0, u.Applies);

        flow.NotifyIdle();                 // 아직 바쁘다
        Assert.Equal(UpdatePhase.Waiting, flow.Phase);

        flow.Later();                      // 기다리는 동안 창은 닫을 수 있다
        Assert.False(flow.SheetOpen);

        busy = false;
        flow.NotifyIdle();
        Assert.Equal(UpdatePhase.Applying, flow.Phase);
        Assert.Equal(1, u.Applies);
    }

    [Fact]
    public async Task 받는_중이거나_기다리는_중에는_다시_확인하지_않는다()
    {
        var u = new FakeUpdater { Gate = new TaskCompletionSource() };
        var flow = new UpdateFlow(u);
        await flow.CheckAsync(manual: false);
        var running = flow.AcceptAsync();

        await flow.CheckAsync(manual: true);
        Assert.Equal(1, u.Checks);
        Assert.Equal(UpdatePhase.Downloading, flow.Phase);

        u.Gate.SetResult();
        await running;
    }

    [Fact]
    public async Task 바꿔_끼우다_실패하면_실패로_보인다()
    {
        var u = new FakeUpdater { ApplyError = new InvalidOperationException("바꿔 끼우지 못했어요") };
        var flow = new UpdateFlow(u);
        await flow.CheckAsync(manual: false);
        await flow.AcceptAsync();
        Assert.Equal(UpdatePhase.DownloadFailed, flow.Phase);
        Assert.Equal("바꿔 끼우지 못했어요", flow.Error);
    }
}
