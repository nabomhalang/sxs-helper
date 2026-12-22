using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sxs.KeyServer;
using Sxs.Licensing;

namespace Sxs.Tests;

/// <summary>키 서버: 앱이 묻는 곳(/v1/activate) · PC 세기 · 관리 화면 · 명령줄 · 저장소.</summary>
public sealed partial class KeyServerTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 5, 3, 0, 0, TimeSpan.Zero);   // 한국 12:00
    private const string Owner = "owner-sub";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-keyserver-" + Guid.NewGuid().ToString("N"));
    private readonly List<IDisposable> _cleanup = [];

    public KeyServerTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        foreach (var d in _cleanup) d.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    // ── 앱이 묻는 곳 ─────────────────────────────────────────

    [Fact]
    public async Task A_good_key_gets_a_lease_the_app_trusts()
    {
        var s = Server();
        var (key, body) = await s.Desk.CreateAsync("길드 친구", "메모", 30, 2, default);
        var reply = await s.Activate(body, Pc(1), version: "0.12.0", platform: "win");

        Assert.Equal(HttpStatusCode.OK, reply.Status);
        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Check(reply.Lease, s.Trust, Pc(1), T0, null, out var lease));
        Assert.Equal("길드 친구", lease!.Who);
        Assert.Equal(key.Tail, lease.Tail);
        Assert.Equal("k1", lease.Kid);
        Assert.Equal(T0, lease.Issued);
        Assert.Equal(T0 + KeyDesk.LeaseFor, lease.Until);
        // 키 기한 = 30일 뒤 그날 한국 시각 23:59:59
        Assert.Equal(new DateTimeOffset(2026, 11, 4, 23, 59, 59, TimeSpan.FromHours(9)), lease.KeyUntil);
        // 앱의 흐름 그대로도 열린다 (진짜 HTTP 클라이언트 · 사용권 확인)
        var gate = new LicenseGate(new LicenseFile(Path.Combine(_dir, "license.json")), new KeyClient(s.Client, s.Client.BaseAddress!), s.Trust, Pc(1), "0.12.0", "win", () => T0);
        Assert.True((await gate.EnterAsync(KeyCode.Format(body))).IsOpen);
    }

    [Fact]
    public async Task The_lease_never_outlives_the_key()
    {
        var s = Server();
        var (_, body) = await s.Desk.CreateAsync("하루", null, 1, 2, default);
        var reply = await s.Activate(body, Pc(1));
        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Read(reply.Lease, s.Trust, out var lease));
        Assert.Equal(lease!.KeyUntil, lease.Until);
        Assert.True(lease.Until < T0 + KeyDesk.LeaseFor);

        var (_, forever) = await s.Desk.CreateAsync("기한 없음", null, null, 2, default);
        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Read((await s.Activate(forever, Pc(1))).Lease, s.Trust, out var open));
        Assert.Null(open!.KeyUntil);
        Assert.Equal(T0 + KeyDesk.LeaseFor, open.Until);
    }

    [Fact]
    public async Task Unknown_and_badly_shaped_keys_get_the_same_answer()
    {
        var s = Server();
        Assert.Equal((HttpStatusCode.Forbidden, "unknown"), Short(await s.Activate(KeyCode.New(), Pc(1))));
        Assert.Equal((HttpStatusCode.Forbidden, "unknown"), Short(await s.Activate("SXS-HELLO", Pc(1))));
        Assert.Equal((HttpStatusCode.Forbidden, "unknown"), Short(await s.Activate("", Pc(1))));
    }

    [Theory]
    [InlineData("short")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF")]       // 대문자
    [InlineData("0123456789abcdef0123456789abcdeg")]
    [InlineData("")]
    public async Task A_device_value_the_app_would_never_send_is_a_bad_request(string device)
    {
        var s = Server();
        var (_, body) = await s.Desk.CreateAsync("a", null, 30, 2, default);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Activate(body, device)).Status);
    }

    [Fact]
    public async Task Broken_bodies_are_bad_requests_and_big_ones_are_refused()
    {
        var s = Server();
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.PostAsync("/v1/activate", new StringContent("not json", Encoding.UTF8, "application/json"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.PostAsync("/v1/activate", new StringContent("null", Encoding.UTF8, "application/json"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.PostAsync("/v1/activate", new StringContent("{}", Encoding.UTF8, "application/json"))).StatusCode);
        string big = "{\"key\":\"" + new string('A', 5000) + "\",\"device\":\"" + Pc(1) + "\"}";
        var tooBig = await s.Client.PostAsync("/v1/activate", new StringContent(big, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooBig.StatusCode);
    }

    [Fact]
    public async Task Revoked_and_expired_keys_are_refused_and_come_back_when_fixed()
    {
        var s = Server();
        var (key, body) = await s.Desk.CreateAsync("a", null, 7, 2, default);
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(1))).Status);

        Assert.True(await s.Desk.RevokeAsync(key.Id, default));
        Assert.Equal((HttpStatusCode.Forbidden, "revoked"), Short(await s.Activate(body, Pc(1))));
        Assert.True(await s.Desk.RestoreAsync(key.Id, default));
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(1))).Status);

        s.Time.Now = T0.AddDays(8);
        Assert.Equal((HttpStatusCode.Forbidden, "expired"), Short(await s.Activate(body, Pc(1))));
        Assert.True(await s.Desk.ExtendAsync(key.Id, 30, default));            // 지난 기한은 오늘부터 늘어난다
        Assert.Equal((await s.Desk.DetailAsync(key.Id, default))!.View.Key.Until, KeyDesk.EndOfDay(T0.AddDays(38)));
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(1))).Status);
    }

    [Fact]
    public async Task A_key_is_used_on_at_most_its_pc_count()
    {
        var s = Server();
        var (key, body) = await s.Desk.CreateAsync("a", null, null, 2, default);
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(1))).Status);
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(2))).Status);
        Assert.Equal((HttpStatusCode.Forbidden, "too_many_devices"), Short(await s.Activate(body, Pc(3), version: "0.12.0", platform: "mac")));
        // 이미 자리를 가진 PC 는 몇 번이고 된다
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(1))).Status);
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(2))).Status);

        var detail = (await s.Desk.DetailAsync(key.Id, default))!;
        Assert.Equal(2, detail.View.ActiveDevices);
        var attempt = Assert.Single(detail.Attempts);
        Assert.Equal((Pc(3), "too_many_devices", "0.12.0", "mac"), (attempt.Device, attempt.Code, attempt.Version, attempt.Platform));
        Assert.Equal(1, Assert.Single(await s.Desk.ListAsync(default)).RecentAttempts);
    }

    [Fact]
    public async Task Pcs_unseen_for_two_weeks_stop_holding_a_seat()
    {
        var s = Server();
        var (_, body) = await s.Desk.CreateAsync("a", null, null, 2, default);
        await s.Activate(body, Pc(1));
        await s.Activate(body, Pc(2));

        s.Time.Now = T0 + KeyDesk.StaleAfter - TimeSpan.FromMinutes(1);
        await s.Activate(body, Pc(2));
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Activate(body, Pc(3))).Status);    // PC1 은 아직 14일 안

        s.Time.Now = T0 + KeyDesk.StaleAfter + TimeSpan.FromMinutes(1);
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(3))).Status);           // PC1 자리를 가져감
        // 오래 쉬던 PC1 이 돌아와도 자리가 없다 (PC2 · PC3 이 차지)
        Assert.Equal((HttpStatusCode.Forbidden, "too_many_devices"), Short(await s.Activate(body, Pc(1))));
    }

    [Fact]
    public async Task Releasing_a_seat_lets_another_pc_in()
    {
        var s = Server();
        var (key, body) = await s.Desk.CreateAsync("a", null, null, 1, default);
        await s.Activate(body, Pc(1));
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Activate(body, Pc(2))).Status);
        Assert.True(await s.Desk.ReleaseAsync(key.Id, Pc(1), default));
        Assert.False(await s.Desk.ReleaseAsync(key.Id, Pc(9), default));
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(2))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Activate(body, Pc(1))).Status);    // 풀어 준 PC 는 빈자리가 있을 때만
        var devices = (await s.Desk.DetailAsync(key.Id, default))!.Devices;
        Assert.NotNull(devices.Single(d => d.Device == Pc(1)).Released);
        Assert.Null(devices.Single(d => d.Device == Pc(2)).Released);
    }

    [Fact]
    public async Task Lowering_the_pc_count_keeps_the_pcs_that_came_first()
    {
        var s = Server();
        var (key, body) = await s.Desk.CreateAsync("a", null, null, 3, default);
        for (int i = 1; i <= 3; i++)
        {
            s.Time.Now = T0.AddMinutes(i);
            Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(i))).Status);
        }
        Assert.True(await s.Desk.SetMaxDevicesAsync(key.Id, 1, default));
        s.Time.Now = T0.AddHours(6);
        // 나중에 온 PC 2 · 3 은 이미 자리가 있었어도 더 못 받는다 · 먼저 온 PC 1 만
        Assert.Equal((HttpStatusCode.Forbidden, "too_many_devices"), Short(await s.Activate(body, Pc(3))));
        Assert.Equal((HttpStatusCode.Forbidden, "too_many_devices"), Short(await s.Activate(body, Pc(2))));
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(1))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Activate(body, Pc(4))).Status);
        // PC 1 자리를 풀면 그다음 먼저 온 PC 2 차례
        Assert.True(await s.Desk.ReleaseAsync(key.Id, Pc(1), default));
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Activate(body, Pc(3))).Status);
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(2))).Status);
        // 다시 늘리면 PC 3 도 그대로 돌아온다
        Assert.True(await s.Desk.SetMaxDevicesAsync(key.Id, 2, default));
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(3))).Status);
    }

    [Fact]
    public async Task Old_refusal_records_are_swept_when_the_server_starts()
    {
        var store = new MemoryKeyStore();
        var key = await store.AddKeyAsync(new KeyRecord { Hash = Hex(5), Tail = "AAAAA", Who = "a", Created = T0, MaxDevices = 1 }, default);
        var now = T0.AddDays(40);
        foreach (var at in new[] { T0, now.AddDays(-31), now.AddDays(-29), now.AddHours(-1) })
            await store.WithKeyAsync(Hex(5), async held =>
            {
                await held!.AddAttemptAsync(new AttemptRecord { KeyId = key.Id, Device = Pc(2), At = at, Code = DenialCodes.TooManyDevices }, default);
                return 0;
            }, default);

        using var sweeper = new AttemptSweeper(store, new SettableTime { Now = now }, Microsoft.Extensions.Logging.Abstractions.NullLogger<AttemptSweeper>.Instance);
        await sweeper.StartAsync(default);
        var left = await store.AttemptsAsync(key.Id, T0.AddDays(-1), 10, default);
        for (var until = DateTime.UtcNow.AddSeconds(5); left.Count != 2 && DateTime.UtcNow < until; left = await store.AttemptsAsync(key.Id, T0.AddDays(-1), 10, default))
            await Task.Delay(20);
        await sweeper.StopAsync(default);
        // 30일이 지난 둘만 지운다
        Assert.Equal(new[] { now.AddHours(-1), now.AddDays(-29) }, left.Select(a => a.At).ToArray());
    }

    [Fact]
    public async Task Many_pcs_at_once_still_get_only_the_pc_count()
    {
        var s = Server();
        var (_, body) = await s.Desk.CreateAsync("a", null, null, 2, default);
        var replies = await Task.WhenAll(Enumerable.Range(1, 12).Select(i => s.Activate(body, Pc(i))));
        Assert.Equal(2, replies.Count(r => r.Status == HttpStatusCode.OK));
        Assert.Equal(10, replies.Count(r => r.Code == "too_many_devices"));
    }

    [Fact]
    public async Task One_address_asking_too_often_is_slowed_down()
    {
        var s = Server(perMinute: 3);
        var (_, body) = await s.Desk.CreateAsync("a", null, null, 2, default);
        for (int i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(1))).Status);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await s.Activate(body, Pc(1))).Status);
    }

    [Fact]
    public async Task The_key_itself_is_never_written_to_the_log()
    {
        var s = Server();
        var (_, body) = await s.Desk.CreateAsync("a", null, null, 1, default);
        await s.Activate(body, Pc(1));
        await s.Activate(body, Pc(2));
        await s.Activate(KeyCode.New(), Pc(1));
        Assert.Contains(s.Logs, l => l.Contains("granted") && l.Contains(KeyCode.Tail(body)));
        Assert.Contains(s.Logs, l => l.Contains("too_many_devices"));
        Assert.DoesNotContain(s.Logs, l => l.Contains(body[..10]));
        Assert.DoesNotContain(s.Logs, l => l.Contains(Pc(1)));                  // PC 값도 앞 8자만
    }

    [Fact]
    public async Task Health_answers_and_pages_carry_security_headers()
    {
        var s = Server();
        var health = await s.Client.GetAsync("/health");
        Assert.Equal("ok", await health.Content.ReadAsStringAsync());
        string csp = health.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Matches("script-src 'self' 'nonce-[A-Za-z0-9+/=]{24}'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Equal("nosniff", health.Headers.GetValues("X-Content-Type-Options").Single());
        var again = (await s.Client.GetAsync("/health")).Headers.GetValues("Content-Security-Policy").Single();
        Assert.NotEqual(csp, again);                                             // nonce 는 요청마다 새것

        var login = await s.Client.GetAsync("/admin/login");
        Assert.Equal("no-store", login.Headers.CacheControl?.ToString());
    }

    // ── 관리 화면 ────────────────────────────────────────────

    [Fact]
    public async Task The_admin_pages_need_a_login_and_the_right_account()
    {
        var s = Server();
        var anonymous = await s.Client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
        Assert.StartsWith("/admin/login", anonymous.Headers.Location!.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/admin/login")).StatusCode);

        var stranger = s.As("someone-else");
        var denied = await stranger.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.StartsWith("/admin/denied", denied.Headers.Location!.PathAndQuery);
        Assert.Equal(HttpStatusCode.Redirect, (await stranger.GetAsync("/admin/keys/1")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await s.As(Owner).GetAsync("/admin")).StatusCode);
    }

    [Fact]
    public async Task Making_a_key_shows_it_once_and_it_works_in_the_app()
    {
        var s = Server();
        var owner = s.As(Owner);
        var form = await Form(owner, "/admin");
        Assert.Contains("새 키 만들기", form.Html);
        Assert.Contains("아직 만든 키가 없어요", form.Html);

        var made = await owner.PostAsync("/admin?handler=Create", Fields(form,
            ("Form.Who", "길드 <b>친구</b>"), ("Form.Days", "30"), ("Form.Pcs", "3"), ("Form.Note", "메모")));
        string html = await made.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, made.StatusCode);
        string shown = KeyShown().Match(html).Value;
        Assert.Matches("^SXS-", shown);
        Assert.Contains("지금만 보여요", html);
        Assert.DoesNotContain("<b>친구</b>", html);                                // 이름은 글자 그대로 (HTML 이 아님)
        Assert.Contains("길드 &lt;b&gt;친구&lt;/b&gt;", html);

        var key = Assert.Single(await s.Desk.ListAsync(default)).Key;
        Assert.Equal((3, "메모"), (key.MaxDevices, key.Note));
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(shown, Pc(1))).Status);

        // 목록으로 다시 오면 키 글자는 없다
        string list = await owner.GetStringAsync("/admin");
        Assert.DoesNotContain(shown, list);
        Assert.Contains("…" + key.Tail, list);
    }

    [Fact]
    public async Task Sending_the_same_form_twice_makes_one_key()
    {
        var s = Server();
        var owner = s.As(Owner);
        var form = await Form(owner, "/admin");
        var fields = Fields(form, ("Form.Who", "a"), ("Form.Days", "7"), ("Form.Pcs", "2"));
        await owner.PostAsync("/admin?handler=Create", fields);
        var again = await owner.PostAsync("/admin?handler=Create", Fields(form, ("Form.Who", "a"), ("Form.Days", "7"), ("Form.Pcs", "2")));
        string html = await again.Content.ReadAsStringAsync();
        Assert.Contains("이미 만든 키예요", html);
        Assert.DoesNotMatch(KeyShown(), html);
        Assert.Single(await s.Desk.ListAsync(default));
    }

    [Fact]
    public async Task A_form_without_a_name_or_with_a_made_up_duration_makes_nothing()
    {
        var s = Server();
        var owner = s.As(Owner);
        var form = await Form(owner, "/admin");
        var noName = await owner.PostAsync("/admin?handler=Create", Fields(form, ("Form.Who", "  "), ("Form.Days", "30"), ("Form.Pcs", "2")));
        Assert.Contains("누구에게 줄 키인지 적어 주세요", await noName.Content.ReadAsStringAsync());
        var weird = await owner.PostAsync("/admin?handler=Create", Fields(await Form(owner, "/admin"), ("Form.Who", "a"), ("Form.Days", "12"), ("Form.Pcs", "2")));
        Assert.Contains("기한을 골라 주세요", await weird.Content.ReadAsStringAsync());
        Assert.Empty(await s.Desk.ListAsync(default));
    }

    [Fact]
    public async Task Admin_posts_without_the_antiforgery_token_are_refused()
    {
        var s = Server();
        var owner = s.As(Owner);
        var forged = await owner.PostAsync("/admin?handler=Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Form.Who"] = "a", ["Form.Days"] = "30", ["Form.Pcs"] = "2", ["Form.Ticket"] = CreateTicket(),
        }));
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        Assert.Empty(await s.Desk.ListAsync(default));
    }

    [Fact]
    public async Task The_key_page_revokes_extends_resizes_renames_and_frees_seats()
    {
        var s = Server();
        var owner = s.As(Owner);
        var (key, body) = await s.Desk.CreateAsync("처음 이름", null, 7, 1, default);
        await s.Activate(body, Pc(1), version: "0.12.0", platform: "win");
        await s.Activate(body, Pc(2));                                            // 넘침 → 시도 기록
        string page = $"/admin/keys/{key.Id}";

        var html = (await Form(owner, page)).Html;
        Assert.Contains("처음 이름", html);
        Assert.Contains("윈도우 · 0.12.0", html);
        Assert.Contains("PC 수를 넘어 거절", html);
        Assert.Contains(Show.Device(Pc(2)), html);

        await Post(owner, page, "Extend", ("days", "30"));
        Assert.Equal(KeyDesk.EndOfDay(KeyDesk.EndOfDay(T0.AddDays(7)).AddDays(30)), (await s.Desk.DetailAsync(key.Id, default))!.View.Key.Until);
        var done = await owner.GetStringAsync(page);
        Assert.Contains("기한을 30일 늘렸어요", done);
        Assert.DoesNotContain("기한을 30일 늘렸어요", await owner.GetStringAsync(page));   // 알림은 한 번만

        await Post(owner, page, "Extend", ("days", "0"));
        Assert.Null((await s.Desk.DetailAsync(key.Id, default))!.View.Key.Until);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostRaw(owner, page, "Extend", ("days", "12"))).StatusCode);

        await Post(owner, page, "Max", ("max", "2"));
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(2))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostRaw(owner, page, "Max", ("max", "99"))).StatusCode);

        await Post(owner, page, "Edit", ("Who", "새 이름"), ("Note", "길드장"));
        Assert.True(LeaseToken.Read((await s.Activate(body, Pc(1))).Lease, s.Trust, out var renamed) == LeaseVerdict.Ok && renamed!.Who == "새 이름");
        Assert.Contains("이름을 적어 주세요", await (await PostRaw(owner, page, "Edit", ("Who", ""), ("Note", ""))).Content.ReadAsStringAsync());

        await Post(owner, page, "Release", ("device", Pc(2)));
        Assert.Equal(1, (await s.Desk.DetailAsync(key.Id, default))!.View.ActiveDevices);

        await Post(owner, page, "Revoke");
        Assert.Equal((HttpStatusCode.Forbidden, "revoked"), Short(await s.Activate(body, Pc(1))));
        Assert.Contains("되살리기", await owner.GetStringAsync(page));
        await Post(owner, page, "Restore");
        Assert.Equal(HttpStatusCode.OK, (await s.Activate(body, Pc(1))).Status);
    }

    [Fact]
    public async Task A_key_page_that_does_not_exist_is_not_found()
    {
        var s = Server();
        var owner = s.As(Owner);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/admin/keys/999")).StatusCode);
        var (key, _) = await s.Desk.CreateAsync("a", null, 7, 1, default);
        var form = await Form(owner, $"/admin/keys/{key.Id}");
        var missing = await owner.PostAsync("/admin/keys/999?handler=Revoke", Fields(form));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Signing_out_drops_the_session()
    {
        var s = Server();
        var owner = await s.SignedInAsync(Owner);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/admin")).StatusCode);      // 쿠키로
        var form = await Form(owner, "/admin");
        var signedOut = await owner.PostAsync("/admin/login?handler=SignOut", Fields(form));
        Assert.Equal("/admin/login?out=1", signedOut.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await owner.GetAsync("/admin")).StatusCode);
        Assert.Contains("로그아웃했어요", await owner.GetStringAsync("/admin/login?out=1"));
    }

    // ── 저장소 (메모리 · 시험 DB 가 있으면 MariaDB 도) ───────

    public static TheoryData<string> Stores()
    {
        var data = new TheoryData<string> { "memory" };
        if (Environment.GetEnvironmentVariable(TestDbVariable) is { Length: > 0 }) data.Add("mariadb");
        return data;
    }

    private const string TestDbVariable = "SXS_KEYS_TEST_DB";

    [Theory]
    [MemberData(nameof(Stores))]
    public async Task Stores_keep_keys_devices_and_attempts(string kind)
    {
        var store = await NewStore(kind);
        var t = T0.AddMilliseconds(400);                                          // 초 아래는 버린다
        var a = await store.AddKeyAsync(new KeyRecord { Hash = Hex(1), Tail = "AAAAA", Who = "한글 이름", Note = "메모", Created = t, Until = t.AddDays(3), MaxDevices = 2 }, default);
        var b = await store.AddKeyAsync(new KeyRecord { Hash = Hex(2), Tail = "BBBBB", Who = "b", Created = t, MaxDevices = 1 }, default);
        Assert.True(b.Id > a.Id);
        await Assert.ThrowsAnyAsync<Exception>(() => store.AddKeyAsync(new KeyRecord { Hash = Hex(1), Tail = "CCCCC", Who = "c", Created = t, MaxDevices = 1 }, default));

        Assert.Equal(new[] { b.Id, a.Id }, (await store.KeysAsync(default)).Select(k => k.Id));
        var found = (await store.FindAsync(a.Id, default))!;
        Assert.Equal(("한글 이름", "메모", T0, (DateTimeOffset?)T0.AddDays(3), 2, (DateTimeOffset?)null), (found.Who, found.Note, found.Created, found.Until, found.MaxDevices, found.Revoked));
        Assert.Null(await store.FindAsync(987654, default));

        Assert.True(await store.UpdateKeyAsync(found with { Who = "바뀜", Revoked = T0, Until = null, MaxDevices = 5 }, default));
        Assert.True(await store.UpdateKeyAsync(found with { Who = "바뀜", Revoked = T0, Until = null, MaxDevices = 5 }, default));   // 같은 값이어도 찾았으면 true
        Assert.False(await store.UpdateKeyAsync(found with { Id = 987654 }, default));
        var changed = (await store.FindAsync(a.Id, default))!;
        Assert.Equal(("바뀜", (DateTimeOffset?)T0, (DateTimeOffset?)null, 5), (changed.Who, changed.Revoked, changed.Until, changed.MaxDevices));

        string seen = await store.WithKeyAsync(Hex(1), async held =>
        {
            Assert.NotNull(held);
            Assert.Empty(held.Devices);
            await held.SaveDeviceAsync(new DeviceRecord { KeyId = a.Id, Device = Pc(1), FirstSeen = T0, LastSeen = T0, Version = "1", Platform = "win" }, default);
            await held.AddAttemptAsync(new AttemptRecord { KeyId = a.Id, Device = Pc(2), At = T0, Code = "too_many_devices", Version = "1", Platform = "mac" }, default);
            return "ok";
        }, default);
        Assert.Equal("ok", seen);
        await store.WithKeyAsync(Hex(1), async held =>
        {
            var pc = Assert.Single(held!.Devices);
            await held.SaveDeviceAsync(pc with { LastSeen = T0.AddHours(1), Version = "2" }, default);   // 같은 PC 는 덮어쓴다
            return 0;
        }, default);
        Assert.Null(await store.WithKeyAsync<string?>(Hex(9), held => Task.FromResult(held is null ? null : "있음"), default));

        var device = Assert.Single(await store.DevicesAsync(a.Id, default));
        Assert.Equal((T0, T0.AddHours(1), "2", "win", (DateTimeOffset?)null), (device.FirstSeen, device.LastSeen, device.Version, device.Platform, device.Released));
        Assert.Single(await store.AllDevicesAsync(default));
        Assert.Empty(await store.DevicesAsync(b.Id, default));
        Assert.True(await store.ReleaseDeviceAsync(a.Id, Pc(1), T0.AddHours(2), default));
        Assert.False(await store.ReleaseDeviceAsync(a.Id, Pc(7), T0, default));
        Assert.Equal(T0.AddHours(2), Assert.Single(await store.DevicesAsync(a.Id, default)).Released);

        var attempt = Assert.Single(await store.AttemptsAsync(a.Id, T0.AddDays(-1), 10, default));
        Assert.Equal((Pc(2), T0, "too_many_devices", "mac"), (attempt.Device, attempt.At, attempt.Code, attempt.Platform));
        Assert.Single(await store.AttemptsAsync(null, T0.AddDays(-1), 10, default));
        Assert.Empty(await store.AttemptsAsync(b.Id, T0.AddDays(-1), 10, default));
        Assert.Empty(await store.AttemptsAsync(null, T0.AddSeconds(1), 10, default));
        Assert.Equal(1, await store.TrimAttemptsAsync(T0.AddSeconds(1), default));
        Assert.Empty(await store.AttemptsAsync(null, T0.AddDays(-1), 10, default));
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public async Task A_failed_activation_leaves_nothing_behind(string kind)
    {
        var store = await NewStore(kind);
        var key = await store.AddKeyAsync(new KeyRecord { Hash = Hex(3), Tail = "AAAAA", Who = "a", Created = T0, MaxDevices = 1 }, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.WithKeyAsync<int>(Hex(3), async held =>
        {
            await held!.SaveDeviceAsync(new DeviceRecord { KeyId = key.Id, Device = Pc(1), FirstSeen = T0, LastSeen = T0 }, default);
            await held.AddAttemptAsync(new AttemptRecord { KeyId = key.Id, Device = Pc(1), At = T0, Code = "x" }, default);
            throw new InvalidOperationException("중간에 고장");
        }, default));
        Assert.Empty(await store.DevicesAsync(key.Id, default));
        Assert.Empty(await store.AttemptsAsync(key.Id, T0.AddDays(-1), 10, default));
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public async Task The_pc_count_holds_under_a_crowd_on_every_store(string kind)
    {
        var store = await NewStore(kind);
        var s = Server(store: store);
        var (_, body) = await s.Desk.CreateAsync("a", null, null, 3, default);
        var replies = await Task.WhenAll(Enumerable.Range(1, 15).Select(i => s.Activate(body, Pc(i))));
        Assert.Equal(3, replies.Count(r => r.Status == HttpStatusCode.OK));
    }

    // ── 명령줄 ───────────────────────────────────────────────

    [Fact]
    public async Task Keygen_writes_a_private_file_once_and_pubkey_matches_it()
    {
        string pem = Path.Combine(_dir, "signing.pem");
        var output = new StringWriter();
        Assert.Equal(0, await Cli.RunAsync(["keygen", pem], output));
        string publicKey = output.ToString().Trim();
        Assert.True(File.Exists(pem));
        if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(pem));
        Assert.Contains("BEGIN PRIVATE KEY", File.ReadAllText(pem));
        Assert.DoesNotContain("PRIVATE", publicKey);

        var again = new StringWriter();
        string before = File.ReadAllText(pem);
        Assert.Equal(2, await Cli.RunAsync(["keygen", pem], again));
        Assert.Contains("덮지 않아요", again.ToString());
        Assert.Equal(before, File.ReadAllText(pem));

        var pub = new StringWriter();
        Assert.Equal(0, await Cli.RunAsync(["pubkey"], pub, b => b.Configuration["Keys:SigningKey"] = pem));
        Assert.Equal("k1 " + publicKey, pub.ToString().Trim());
        // 그 공개키로 믿는 앱은 이 서버의 사용권을 받는다
        var trust = new LeaseTrust(new Dictionary<string, string> { ["k1"] = publicKey });
        var signer = LeaseSigner.FromPemFile(pem, "k1");
        string token = signer.Sign(new Lease { Kid = "k1", Who = "a", Tail = "AAAAA", Device = Pc(1), UntilSeconds = 9, IssuedSeconds = 1 });
        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Read(token, trust, out _));
    }

    [Fact]
    public async Task The_command_line_makes_lists_and_revokes_keys()
    {
        string pem = WriteSigningKey(out _);
        var store = new MemoryKeyStore();
        void Configure(Microsoft.AspNetCore.Builder.WebApplicationBuilder b)
        {
            b.Configuration["Keys:SigningKey"] = pem;
            b.Services.Replace(ServiceDescriptor.Singleton<IKeyStore>(store));
        }

        var made = new StringWriter();
        Assert.Equal(0, await Cli.RunAsync(["keys", "new", "--who", "철수", "--days", "7", "--pcs", "3", "--note", "메모"], made, Configure));
        string[] lines = made.ToString().Trim().Split('\n');
        string body = KeyCode.Normalize(lines[0].Trim())!;
        Assert.NotNull(body);
        Assert.Contains("철수", lines[1]);
        Assert.Contains("PC 3대", lines[1]);

        var list = new StringWriter();
        Assert.Equal(0, await Cli.RunAsync(["keys", "list"], list, Configure));
        Assert.Contains("…" + KeyCode.Tail(body), list.ToString());
        Assert.Contains("아직 안 씀", list.ToString());

        var revoke = new StringWriter();
        Assert.Equal(0, await Cli.RunAsync(["keys", "revoke", KeyCode.Tail(body).ToLowerInvariant()], revoke, Configure));
        Assert.NotNull(Assert.Single(await store.KeysAsync(default)).Revoked);
        Assert.Equal(0, await Cli.RunAsync(["keys", "extend", "1", "forever"], new StringWriter(), Configure));
        Assert.Null(Assert.Single(await store.KeysAsync(default)).Until);

        var bad = new StringWriter();
        Assert.Equal(2, await Cli.RunAsync(["keys", "revoke", "ZZZZZ"], bad, Configure));
        Assert.Contains("그런 키가 없어요", bad.ToString());
        Assert.Equal(2, await Cli.RunAsync(["keys", "new"], new StringWriter(), Configure));
        Assert.Equal(2, await Cli.RunAsync(["keys", "explode"], new StringWriter(), Configure));
    }

    [Fact]
    public void Days_left_and_ends_of_day_are_counted_in_korean_time()
    {
        // 한국 12-31 23:30 = UTC 14:30 → 그날 끝은 한국 12-31 23:59:59
        var lateNight = new DateTimeOffset(2026, 12, 31, 14, 30, 0, TimeSpan.Zero);
        Assert.Equal(new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.FromHours(9)), KeyDesk.EndOfDay(lateNight));
        // 한국 01-01 00:30 (UTC 12-31 15:30) → 01-01 끝
        var newYear = new DateTimeOffset(2026, 12, 31, 15, 30, 0, TimeSpan.Zero);
        Assert.Equal(new DateTimeOffset(2027, 1, 1, 23, 59, 59, TimeSpan.FromHours(9)), KeyDesk.EndOfDay(newYear));

        var now = new DateTimeOffset(2026, 10, 5, 12, 0, 0, TimeSpan.FromHours(9));
        Assert.Equal("오늘까지", Show.Left(KeyDesk.EndOfDay(now), now));
        Assert.Equal("1일 남음", Show.Left(KeyDesk.EndOfDay(now.AddDays(1)), now));
        Assert.Equal("1일 지남", Show.Left(now.AddMinutes(-1), now));
        Assert.Equal("", Show.Left(null, now));
        Assert.Equal("10월 5일까지", Show.Until(now, now));
        Assert.Equal("2027년 1월 1일까지", Show.Until(newYear.AddHours(1), now));
        Assert.Equal("기한 없음", Show.Until(null, now));
        Assert.Equal("방금", Show.Ago(now, now));
        Assert.Equal("3시간 전", Show.Ago(now.AddHours(-3), now));
        Assert.Equal("2일 전", Show.Ago(now.AddDays(-2), now));
    }

    // ── 도우미 ───────────────────────────────────────────────

    private static string Pc(int n) => DeviceCode.From("pc-" + n);

    private static string Hex(int n) => Convert.ToHexStringLower(SHA256.HashData([(byte)n]));

    private static string CreateTicket() => Guid.NewGuid().ToString("N");

    private static (HttpStatusCode, string?) Short(Reply r) => (r.Status, r.Code);

    private string WriteSigningKey(out ECDsa key)
    {
        key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        _cleanup.Add(key);
        string pem = Path.Combine(_dir, $"signing-{Guid.NewGuid():N}.pem");
        File.WriteAllText(pem, key.ExportPkcs8PrivateKeyPem());
        return pem;
    }

    private async Task<IKeyStore> NewStore(string kind)
    {
        if (kind == "memory") return new MemoryKeyStore();
        // 시험 DB: 표를 지우고 다시 만든다 (운영 DB 이름이면 멈춘다)
        string cs = Environment.GetEnvironmentVariable(TestDbVariable)!;
        Assert.Contains("_test", cs, StringComparison.Ordinal);
        await using (var db = new MySqlConnector.MySqlConnection(cs))
        {
            await db.OpenAsync();
            await using var drop = new MySqlConnector.MySqlCommand("DROP TABLE IF EXISTS sxs_attempts, sxs_devices, sxs_keys", db);
            await drop.ExecuteNonQueryAsync();
        }
        var store = new MySqlKeyStore(cs);
        await store.EnsureSchemaAsync(default);
        await store.EnsureSchemaAsync(default);                                  // 두 번 해도 된다
        return store;
    }

    private Rig Server(int perMinute = 10000, IKeyStore? store = null)
    {
        string pem = WriteSigningKey(out var key);
        var logs = new ConcurrentQueue<string>();
        var time = new SettableTime { Now = T0 };
        store ??= new MemoryKeyStore();
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("Keys:Store", "memory");
            b.UseSetting("Keys:SigningKey", pem);
            b.UseSetting("Keys:Kid", "k1");
            b.UseSetting("Keys:ActivatePerMinute", perMinute.ToString());
            b.UseSetting("Admin:Allowed", Owner + ",also-owner");
            b.ConfigureLogging(l => l.AddProvider(new ListLogger(logs)));
            b.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(time));
                services.Replace(ServiceDescriptor.Singleton(store));
                services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, HeaderAuth>(HeaderAuth.Name, null);
                services.PostConfigure<Microsoft.AspNetCore.Authentication.AuthenticationOptions>(o =>
                {
                    o.DefaultAuthenticateScheme = HeaderAuth.Name;
                });
            });
        });
        _cleanup.Add(factory);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var trust = new LeaseTrust(new Dictionary<string, string> { ["k1"] = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()) });
        return new Rig(factory, client, factory.Services.GetRequiredService<KeyDesk>(), time, trust, logs);
    }

    private sealed record Reply(HttpStatusCode Status, string? Lease, string? Code);

    private sealed record Rig(WebApplicationFactory<Program> Factory, HttpClient Client, KeyDesk Desk, SettableTime Time, LeaseTrust Trust, ConcurrentQueue<string> Logs)
    {
        public async Task<Reply> Activate(string key, string device, string version = "", string platform = "")
        {
            using var response = await Client.PostAsJsonAsync("/v1/activate", new ActivateRequest { Key = key, Device = device, Version = version, Platform = platform });
            ActivateReply? reply = null;
            try { reply = await response.Content.ReadFromJsonAsync<ActivateReply>(); }
            catch (Exception e) when (e is System.Text.Json.JsonException or NotSupportedException or InvalidOperationException) { }
            return new Reply(response.StatusCode, reply?.Lease, reply?.Code);
        }

        /// <summary>그 사용자로 로그인한 손님 (요청마다 머리말로).</summary>
        public HttpClient As(string sub)
        {
            var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
            client.DefaultRequestHeaders.Add(HeaderAuth.Header, sub);
            return client;
        }

        /// <summary>진짜 로그인 쿠키를 받은 손님 (첫 요청에만 머리말 · 그 뒤로는 쿠키로만).</summary>
        public async Task<HttpClient> SignedInAsync(string sub)
        {
            var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
            using var first = new HttpRequestMessage(HttpMethod.Get, "/admin");
            first.Headers.Add(HeaderAuth.Header, "cookie:" + sub);
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(first)).StatusCode);
            return client;
        }
    }

    private sealed record FormPage(string Html, string Token, string? Ticket);

    private static async Task<FormPage> Form(HttpClient client, string path)
    {
        string html = await client.GetStringAsync(path);
        string token = AntiforgeryToken().Match(html).Groups[1].Value;
        Assert.NotEmpty(token);
        var ticket = TicketField().Match(html);
        return new FormPage(html, token, ticket.Success ? ticket.Groups[1].Value : null);
    }

    private static FormUrlEncodedContent Fields(FormPage form, params (string Name, string Value)[] fields)
    {
        var all = new Dictionary<string, string> { ["__RequestVerificationToken"] = form.Token };
        if (form.Ticket is { } ticket) all["Form.Ticket"] = ticket;
        foreach (var (name, value) in fields) all[name] = value;
        return new FormUrlEncodedContent(all);
    }

    private static async Task Post(HttpClient client, string page, string handler, params (string, string)[] fields)
    {
        var response = await PostRaw(client, page, handler, fields);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostRaw(HttpClient client, string page, string handler, params (string, string)[] fields)
    {
        var form = await Form(client, page);
        return await client.PostAsync($"{page}?handler={handler}", Fields(form with { Ticket = null }, fields));
    }

    [GeneratedRegex("SXS-[0-9A-Z]{5}-[0-9A-Z]{5}-[0-9A-Z]{5}-[0-9A-Z]{5}")]
    private static partial Regex KeyShown();

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();

    [GeneratedRegex("name=\"Form.Ticket\" value=\"([0-9a-f]{32})\"")]
    private static partial Regex TicketField();

    private sealed class SettableTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>시험용 로그인: 머리말의 sub 로 들어온다. 「cookie:」 로 시작하면 진짜 쿠키를 발급해 그 뒤로는 쿠키로만.</summary>
    private sealed class HeaderAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string Name = "Header";
        public const string Header = "X-Test-Sub";

        protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var cookie = await Context.AuthenticateAsync(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme);
            if (cookie.Succeeded) return AuthenticateResult.Success(new AuthenticationTicket(cookie.Principal!, Name));
            if (Request.Headers[Header].ToString() is not { Length: > 0 } sub) return AuthenticateResult.NoResult();
            bool viaCookie = sub.StartsWith("cookie:", StringComparison.Ordinal);
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", viaCookie ? sub[7..] : sub)], Name));
            if (viaCookie)
            {
                // 쿠키를 준다 (그다음 요청부터는 머리말 없이 쿠키로 — 로그아웃 시험)
                await Context.SignInAsync(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme,
                    new ClaimsPrincipal(new ClaimsIdentity(principal.Claims, "Cookies")));
            }
            return AuthenticateResult.Success(new AuthenticationTicket(principal, Name));
        }
    }

    private sealed class ListLogger(ConcurrentQueue<string> lines) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new Line(lines);
        public void Dispose() { }

        private sealed class Line(ConcurrentQueue<string> lines) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                lines.Enqueue(formatter(state, exception));
        }
    }
}
