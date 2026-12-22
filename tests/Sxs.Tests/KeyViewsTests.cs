using Sxs.Core.Licensing;
using Sxs.Licensing;
using Xunit;

namespace Sxs.Tests;

/// <summary>키 화면 · 설정 › 키 에 보이는 말 (윈도우 · 맥이 같이 쓴다).</summary>
public class KeyViewsTests
{
    [Fact]
    public void An_open_window_closes_once_the_key_is_refused_or_the_saved_check_runs_out()
    {
        var now = new DateTimeOffset(2026, 10, 5, 12, 0, 0, TimeSpan.Zero);
        var open = KeyDemo.State("ok", now);
        Assert.False(KeyViews.ShouldClose(open, now));
        // 서버가 거절함 (쓰는 중)
        var refused = open with { RefusedLater = Denial.Revoked };
        Assert.True(KeyViews.ShouldClose(refused, now));
        Assert.Equal((Access.Refused, (Denial?)Denial.Revoked), (KeyViews.Closed(refused).Access, KeyViews.Closed(refused).Denial));
        // 서버에 못 닿은 채 저장된 확인(사흘)이 다 됨
        var until = open.Lease!.Until;
        Assert.False(KeyViews.ShouldClose(open, until.AddSeconds(-1)));
        Assert.True(KeyViews.ShouldClose(open, until));
        Assert.Equal(Access.Unreachable, KeyViews.Closed(open).Access);
        // 잠긴 상태 · 키 없음은 「열린 채 닫기」 가 아니다
        Assert.False(KeyViews.ShouldClose(new LicenseState(Access.NoKey), now));
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 7, 20, 0, TimeSpan.Zero);      // 한국 16:20

    [Theory]
    [InlineData("mistyped", null, "키 모양이 맞지 않아요")]
    [InlineData("unknown", null, "없는 키예요. 받은 키를 다시 확인해 주세요.")]
    [InlineData("unknown", "7KQ2M", "저장된 키(끝 7KQ2M)는 이제 없는 키예요")]
    [InlineData("revoked", null, "쓸 수 없게 된 키예요")]
    [InlineData("revoked", "7KQ2M", "저장된 키(끝 7KQ2M)는 쓸 수 없게 된 키예요")]
    [InlineData("expired", null, "기한이 지난 키예요")]
    [InlineData("devices", null, "쓸 수 있는 PC 수를 다 쓴 키예요")]
    [InlineData("unreachable", "7KQ2M", "키 서버에 닿지 못했어요")]
    public void Each_refusal_says_what_to_do(string which, string? tail, string expected)
    {
        var state = KeyDemo.State(which, Now);
        Assert.StartsWith(expected, KeyViews.Message(state, tail), StringComparison.Ordinal);
        Assert.True(KeyViews.IsProblem(state));
    }

    [Fact]
    public void Nothing_to_say_before_a_key_is_typed()
    {
        Assert.Equal("", KeyViews.Message(new LicenseState(Access.NoKey)));
        Assert.False(KeyViews.IsProblem(new LicenseState(Access.NoKey)));
        Assert.False(KeyViews.IsProblem(KeyDemo.State("open", Now)));
    }

    [Fact]
    public void Retry_only_makes_sense_for_a_saved_key()
    {
        Assert.True(KeyViews.CanRetry(new LicenseState(Access.Unreachable), hasSavedKey: true));
        Assert.True(KeyViews.CanRetry(new LicenseState(Access.Refused, Denial: Denial.Revoked), hasSavedKey: true));
        Assert.False(KeyViews.CanRetry(new LicenseState(Access.Unreachable), hasSavedKey: false));
        Assert.False(KeyViews.CanRetry(new LicenseState(Access.Mistyped), hasSavedKey: true));
        Assert.False(KeyViews.CanRetry(new LicenseState(Access.NoKey), hasSavedKey: true));
    }

    [Fact]
    public void Settings_line_shows_tail_expiry_and_last_check_in_korean_time()
    {
        var open = KeyDemo.State("open", Now);
        Assert.Equal("길드 친구 님의 키", KeyViews.Owner(open.Lease!));
        Assert.Equal("끝 7KQ2M · 2027년 2월 10일까지 · 3시간 전에 확인", KeyViews.Detail(open, Now));
        Assert.Equal("", KeyViews.Notice(open, Now));
        Assert.Equal("끝 7KQ2M · 기한 없음 · 3시간 전에 확인", KeyViews.Detail(KeyDemo.State("forever", Now), Now));
        Assert.Equal("", KeyViews.Detail(new LicenseState(Access.NoKey), Now));
    }

    [Fact]
    public void Until_uses_the_korean_day_not_the_utc_day()
    {
        // 12월 31일 15:30 UTC = 1월 1일 00:30 KST → 해가 바뀐 날짜로 보인다
        Assert.Equal("2027년 1월 1일까지", KeyViews.Until(new DateTimeOffset(2026, 12, 31, 15, 30, 0, TimeSpan.Zero), Now));
        Assert.Equal("12월 31일까지", KeyViews.Until(new DateTimeOffset(2026, 12, 31, 14, 30, 0, TimeSpan.Zero), Now));
    }

    [Fact]
    public void Notices_warn_in_order_refused_then_ending_then_offline()
    {
        Assert.StartsWith("이 키가 끊겼어요", KeyViews.Notice(KeyDemo.State("later", Now), Now), StringComparison.Ordinal);
        Assert.StartsWith("키 기한이 12월 14일까지예요", KeyViews.Notice(KeyDemo.State("ending", Now), Now), StringComparison.Ordinal);
        Assert.StartsWith("키 서버에 닿지 못해서", KeyViews.Notice(KeyDemo.State("offline", Now), Now), StringComparison.Ordinal);
        // 기한이 이미 지난 키는 「곧 끝나요」 가 아니다 (서버가 거절할 일)
        var past = KeyDemo.State("open", Now) with { };
        var lease = past.Lease! with { KeyUntilSeconds = Now.AddHours(-1).ToUnixTimeSeconds() };
        Assert.Equal("", KeyViews.Notice(past with { Lease = lease }, Now));
    }

    [Fact]
    public void Device_line_matches_the_admin_page_shape()
    {
        Assert.Equal("이 PC: 3f2a · 91c0", KeyViews.Device(KeyDemo.Device));
        Assert.Equal("", KeyViews.Device("abc"));
    }

    [Fact]
    public void Demo_states_never_carry_real_values()
    {
        foreach (var which in KeyDemo.LockedStates.Concat(["open", "offline", "ending", "later", "forever"]))
        {
            var state = KeyDemo.State(which, Now);
            Assert.Equal(KeyDemo.IsLocked(which), !state.IsOpen);
            if (state.Lease is { } lease)
            {
                Assert.Equal("k1", lease.Kid);
                Assert.Equal(KeyDemo.Tail, lease.Tail);
                Assert.Equal(KeyDemo.Device, lease.Device);
            }
        }
    }

    [Fact]
    public async Task Demo_server_signs_only_for_its_own_trust_never_the_release_one()
    {
        using var server = new DemoKeyServer();
        var body = KeyCode.New();
        var reply = await server.ActivateAsync(new ActivateRequest { Key = KeyCode.Format(body), Device = KeyDemo.Device }, default);
        var granted = Assert.IsType<Activation.Granted>(reply);
        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Check(granted.Lease, server.Trust, KeyDemo.Device, DateTimeOffset.UtcNow, null, out _));
        Assert.NotEqual(LeaseVerdict.Ok, LeaseToken.Check(granted.Lease, LeaseTrust.Release, KeyDemo.Device, DateTimeOffset.UtcNow, null, out _));

        server.Refuse[body] = Denial.Revoked;
        Assert.Equal(new Activation.Refused(Denial.Revoked), await server.ActivateAsync(new ActivateRequest { Key = body.ToLowerInvariant(), Device = KeyDemo.Device }, default));
        server.Down = true;
        Assert.IsType<Activation.Unreachable>(await server.ActivateAsync(new ActivateRequest { Key = body, Device = KeyDemo.Device }, default));
        Assert.Equal(3, server.Calls);
    }
}
