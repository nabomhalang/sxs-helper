using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Sxs.Licensing;

namespace Sxs.Tests;

/// <summary>사용 키: 키 모양 · 사용권 서명 · 이 PC 값 · 저장 파일 · 켤 때 흐름 · 서버에 묻기.</summary>
public sealed class LicenseTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-license-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset T0 = new(2026, 10, 5, 12, 0, 0, TimeSpan.Zero);
    private const string Me = "0123456789abcdef0123456789abcdef";
    private const string OtherPc = "fedcba9876543210fedcba9876543210";

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    // ── 키 모양 ──────────────────────────────────────────────

    [Fact]
    public void New_keys_are_twenty_crockford_symbols_that_read_back()
    {
        var seen = new HashSet<string>();
        for (int i = 0; i < 500; i++)
        {
            string body = KeyCode.New();
            Assert.Equal(KeyCode.Length, body.Length);
            Assert.All(body, c => Assert.Contains(c, KeyCode.Alphabet));
            Assert.Equal(body, KeyCode.Normalize(body));
            Assert.Equal(body, KeyCode.Normalize(KeyCode.Format(body)));
            Assert.Matches("^SXS-[0-9A-Z]{5}-[0-9A-Z]{5}-[0-9A-Z]{5}-[0-9A-Z]{5}$", KeyCode.Format(body));
            Assert.True(seen.Add(body));
        }
    }

    [Fact]
    public void Typed_keys_forgive_case_spaces_prefix_and_lookalike_letters()
    {
        string body = KeyCode.New();
        string shown = KeyCode.Format(body);
        Assert.Equal(body, KeyCode.Normalize(shown.ToLowerInvariant()));
        Assert.Equal(body, KeyCode.Normalize("  " + shown.Replace("-", " ") + "\n"));
        Assert.Equal(body, KeyCode.Normalize(shown[4..]));                     // 「SXS-」 없이
        Assert.Equal(body, KeyCode.Normalize(shown.Replace("-", "")));        // 하이픈 없이
        // 0 · 1 을 O · I · L 로 잘못 옮겨 적어도 같은 키
        string withZeroOne = BodyWith('0', '1');
        string lookalike = withZeroOne.Replace('0', 'O').Replace('1', 'l');
        Assert.Equal(withZeroOne, KeyCode.Normalize(lookalike));
        Assert.Equal(withZeroOne, KeyCode.Normalize(lookalike.Replace('l', 'I')));
    }

    [Fact]
    public void A_body_that_itself_starts_with_SXS_still_reads_with_or_without_the_prefix()
    {
        string body = BodyStarting("SXS");
        Assert.Equal(body, KeyCode.Normalize(body));
        Assert.Equal(body, KeyCode.Normalize("SXS" + body));
        Assert.Equal(body, KeyCode.Normalize(KeyCode.Format(body)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("SXS-")]
    [InlineData("SXS-ABCDE-ABCDE-ABCDE-ABCD")]      // 19자
    [InlineData("SXS-ABCDE-ABCDE-ABCDE-ABCDEF")]    // 21자
    [InlineData("SXS-ABCDE-ABCDE-ABCDE-ABCDU")]     // U 는 Crockford 에 없음
    [InlineData("SXS-ABCDE-ABCDE-ABCDE-ABCD!")]
    [InlineData("SXS-가나다라마-ABCDE-ABCDE-ABCDE")]
    public void Wrong_shapes_are_not_keys(string? typed) => Assert.Null(KeyCode.Normalize(typed));

    [Fact]
    public void The_check_symbol_catches_almost_every_single_typo()
    {
        int tried = 0, caught = 0;
        for (int k = 0; k < 200; k++)
        {
            string body = KeyCode.New();
            // 마지막 글자(확인 글자)를 바꾸면 언제나 걸린다
            foreach (char c in KeyCode.Alphabet.Where(c => c != body[^1]))
                Assert.Null(KeyCode.Normalize(body[..^1] + c));
            // 앞 글자 하나를 바꾸면 거의 다 걸린다 (32 에 1 쯤은 우연히 맞는다)
            int at = k % (KeyCode.Length - 1);
            char other = KeyCode.Alphabet[(KeyCode.Alphabet.IndexOf(body[at]) + 1 + k % 31) % 32];
            tried++;
            if (KeyCode.Normalize(body[..at] + other + body[(at + 1)..]) is null) caught++;
        }
        Assert.True(caught >= tried * 0.9, $"{caught}/{tried}");
    }

    [Fact]
    public void Hash_and_tail_never_reveal_the_whole_key()
    {
        string body = KeyCode.New();
        string hash = KeyCode.Hash(body);
        Assert.Matches("^[0-9a-f]{64}$", hash);
        Assert.Equal(hash, KeyCode.Hash(body));
        Assert.NotEqual(hash, KeyCode.Hash(KeyCode.New()));
        Assert.DoesNotContain(body, hash, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(body[^5..], KeyCode.Tail(body));
        Assert.Throws<ArgumentException>(() => KeyCode.Format("ABC"));
    }

    // ── 사용권 ──────────────────────────────────────────────

    [Fact]
    public void A_signed_lease_reads_back_with_every_field()
    {
        using var key = NewKey();
        var trust = Trust(("k1", key));
        var lease = LeaseFor(Me, until: T0.AddDays(3), keyUntil: T0.AddDays(30));
        string token = LeaseToken.Sign(lease, key);

        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Read(token, trust, out var read));
        Assert.Equal(lease, read);
        Assert.Equal(T0.AddDays(3), read!.Until);
        Assert.Equal(T0.AddDays(30), read.KeyUntil);
        Assert.Equal(T0, read.Issued);
        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Check(token, trust, Me, T0.AddHours(1), seen: null, out _));
    }

    [Fact]
    public void A_lease_without_key_expiry_leaves_the_field_out()
    {
        using var key = NewKey();
        string token = LeaseToken.Sign(LeaseFor(Me, until: T0.AddDays(3)), key);
        string json = Encoding.UTF8.GetString(Convert.FromBase64String(Pad(token.Split('.')[0])));
        Assert.DoesNotContain("key_until", json);
        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Read(token, Trust(("k1", key)), out var read));
        Assert.Null(read!.KeyUntil);
    }

    [Fact]
    public void Changing_any_field_breaks_the_signature()
    {
        using var key = NewKey();
        var trust = Trust(("k1", key));
        string token = LeaseToken.Sign(LeaseFor(Me, until: T0.AddDays(3)), key);
        string[] parts = token.Split('.');
        foreach (var forged in new[]
        {
            LeaseFor(OtherPc, until: T0.AddDays(3)),                   // 다른 PC 로 옮기기
            LeaseFor(Me, until: T0.AddDays(300)),                       // 기한 늘리기
            LeaseFor(Me, until: T0.AddDays(3)) with { Who = "남" },
        })
        {
            string body = Base64Url(JsonSerializer.SerializeToUtf8Bytes(forged));
            Assert.Equal(LeaseVerdict.BadSignature, LeaseToken.Read(body + "." + parts[1], trust, out var read));
            Assert.Null(read);
        }
    }

    [Fact]
    public void Leases_from_another_signer_are_not_trusted()
    {
        using var real = NewKey();
        using var fake = NewKey();
        var trust = Trust(("k1", real));
        // 같은 이름 · 다른 비밀키
        Assert.Equal(LeaseVerdict.BadSignature, LeaseToken.Read(LeaseToken.Sign(LeaseFor(Me, T0.AddDays(3)), fake), trust, out _));
        // 모르는 이름
        Assert.Equal(LeaseVerdict.UnknownSigner, LeaseToken.Read(LeaseToken.Sign(LeaseFor(Me, T0.AddDays(3)) with { Kid = "k9" }, real), trust, out _));
        // 두 키를 같이 믿는 동안은 둘 다 된다 (비밀키를 바꾸는 판)
        var both = Trust(("k1", real), ("k2", fake));
        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Read(LeaseToken.Sign(LeaseFor(Me, T0.AddDays(3)) with { Kid = "k2" }, fake), both, out _));
    }

    [Fact]
    public void A_DER_encoded_signature_is_refused()
    {
        using var key = NewKey();
        var lease = LeaseFor(Me, T0.AddDays(3));
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(lease);
        byte[] der = key.SignData(body, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        Assert.Equal(LeaseVerdict.BadSignature, LeaseToken.Read(Base64Url(body) + "." + Base64Url(der), Trust(("k1", key)), out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData(".abc")]
    [InlineData("abc.")]
    [InlineData("a.b.c")]
    [InlineData("!!!.abc")]
    [InlineData("abc.a+b/")]
    [InlineData("a.abcd")]
    public void Broken_lease_strings_are_malformed(string? token) =>
        Assert.Equal(LeaseVerdict.Malformed, LeaseToken.Read(token, new LeaseTrust(new Dictionary<string, string>()), out _));

    [Fact]
    public void Lease_bodies_that_are_not_version_one_json_are_malformed()
    {
        using var key = NewKey();
        var trust = Trust(("k1", key));
        string Signed(string json)
        {
            byte[] body = Encoding.UTF8.GetBytes(json);
            return Base64Url(body) + "." + Base64Url(key.SignData(body, HashAlgorithmName.SHA256));
        }
        Assert.Equal(LeaseVerdict.Malformed, LeaseToken.Read(Signed("not json"), trust, out _));
        Assert.Equal(LeaseVerdict.Malformed, LeaseToken.Read(Signed("{}"), trust, out _));
        Assert.Equal(LeaseVerdict.Malformed, LeaseToken.Read(Signed("""{"v":2,"kid":"k1","who":"a","tail":"b","dev":"c","until":1,"iat":1}"""), trust, out _));
        Assert.Equal(LeaseVerdict.Malformed, LeaseToken.Read(Signed("""{"v":1,"kid":"k1","who":"a","tail":"b","dev":"","until":1,"iat":1}"""), trust, out _));
        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Read(Signed("""{"v":1,"kid":"k1","who":"a","tail":"b","dev":"c","until":1,"iat":1}"""), trust, out _));
        Assert.Equal(LeaseVerdict.Malformed, LeaseToken.Read(new string('a', 5000) + ".b", trust, out _));
    }

    [Fact]
    public void Check_refuses_other_pcs_expired_leases_and_rolled_back_clocks()
    {
        using var key = NewKey();
        var trust = Trust(("k1", key));
        string token = LeaseToken.Sign(LeaseFor(Me, until: T0.AddDays(3)), key);

        Assert.Equal(LeaseVerdict.OtherDevice, LeaseToken.Check(token, trust, OtherPc, T0, null, out _));
        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Check(token, trust, Me, T0.AddDays(3), null, out _));                // 기한 끝 그 순간까지
        Assert.Equal(LeaseVerdict.Expired, LeaseToken.Check(token, trust, Me, T0.AddDays(3).AddSeconds(1), null, out _));
        // 시계: 서명한 때보다 1시간까지 이른 것은 봐주고, 더 이르면 안 믿는다
        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Check(token, trust, Me, T0 - LeaseToken.ClockSlack, null, out _));
        Assert.Equal(LeaseVerdict.ClockBack, LeaseToken.Check(token, trust, Me, T0 - LeaseToken.ClockSlack - TimeSpan.FromSeconds(1), null, out _));
        // 마지막으로 본 때보다 이르다 = 시계를 되돌림 (사용권 기한 안이어도)
        Assert.Equal(LeaseVerdict.ClockBack, LeaseToken.Check(token, trust, Me, T0.AddDays(1), seen: T0.AddDays(2), out _));
        Assert.Equal(LeaseVerdict.Ok, LeaseToken.Check(token, trust, Me, T0.AddDays(2) - LeaseToken.ClockSlack, seen: T0.AddDays(2), out _));
    }

    [Fact]
    public void The_release_build_trusts_only_p256_keys()
    {
        using var rsa = RSA.Create(2048);
        Assert.ThrowsAny<Exception>(() => new LeaseTrust(new Dictionary<string, string> { ["r"] = Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()) }));
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        Assert.Throws<ArgumentException>(() => new LeaseTrust(new Dictionary<string, string> { ["p"] = Convert.ToBase64String(p384.ExportSubjectPublicKeyInfo()) }));
        // 릴리스는 키 서버의 공개키를 하나 이상 믿는다 (비어 있으면 아무도 못 연다)
        Assert.Contains("k1", LeaseTrust.Release.Names);
        Assert.All(LeaseTrust.Release.Names, kid => Assert.Equal(256, LeaseTrust.Release.Find(kid)!.KeySize));
    }

    // ── 이 PC 값 ─────────────────────────────────────────────

    [Fact]
    public void Device_codes_are_short_hashes_that_ignore_case_and_spaces()
    {
        string a = DeviceCode.From("4C4C4544-0043-3510-8052-B4C04F4B4E32");
        Assert.Matches("^[0-9a-f]{32}$", a);
        Assert.Equal(a, DeviceCode.From(" 4c4c4544-0043-3510-8052-b4c04f4b4e32\n"));
        Assert.NotEqual(a, DeviceCode.From("4C4C4544-0043-3510-8052-B4C04F4B4E33"));
        Assert.DoesNotContain("4c4c4544", a);
    }

    [Fact]
    public void The_mac_uuid_is_read_from_ioreg_output()
    {
        const string output = """
            +-o J314sAP  <class IOPlatformExpertDevice, id 0x100000201, registered, matched, active, busy 0 (69 ms), retain 39>
                {
                  "IOPlatformSerialNumber" = "C02XXXXXXX"
                  "IOPlatformUUID" = "A1B2C3D4-E5F6-7890-ABCD-EF1234567890"
                  "model" = <"MacBookPro18,1">
                }
            """;
        Assert.Equal("A1B2C3D4-E5F6-7890-ABCD-EF1234567890", DeviceCode.ParseIoreg(output));
        Assert.Null(DeviceCode.ParseIoreg("nothing here"));
    }

    [Fact]
    public void Without_a_machine_id_a_saved_random_id_is_used_and_kept()
    {
        string file = Path.Combine(_dir, "device-id");
        string first = DeviceCode.ThisMachine(file, () => null);
        Assert.True(File.Exists(file));
        Assert.Equal(first, DeviceCode.ThisMachine(file, () => null));
        Assert.Matches("^[0-9a-f]{32}$", first);
        // 원문을 읽을 수 있으면 파일은 안 쓴다
        Assert.Equal(DeviceCode.From("machine"), DeviceCode.ThisMachine(file, () => "machine"));
        // 이 시험 PC (리눅스 · 윈도우 · 맥) 에서도 값이 나온다
        Assert.Matches("^[0-9a-f]{32}$", DeviceCode.ThisMachine(Path.Combine(_dir, "real-id")));
    }

    // ── 저장 파일 ────────────────────────────────────────────

    [Fact]
    public void The_license_file_round_trips_and_forgives_damage()
    {
        var file = new LicenseFile(Path.Combine(_dir, "license.json"));
        Assert.Equal(LicenseData.Empty, file.Load());
        var data = new LicenseData { Key = KeyCode.New(), Lease = "a.b", SeenSeconds = T0.ToUnixTimeSeconds() };
        Assert.True(file.Save(data));
        Assert.Equal(data, file.Load());
        Assert.Equal(T0, file.Load().Seen);
        Assert.False(File.Exists(file.FilePath + ".tmp"));

        File.WriteAllText(file.FilePath, "{ 깨진");
        Assert.Equal(LicenseData.Empty, file.Load());
        File.WriteAllText(file.FilePath, "null");
        Assert.Equal(LicenseData.Empty, file.Load());
    }

    [Fact]
    public void A_license_file_that_cannot_be_written_says_so()
    {
        Directory.CreateDirectory(_dir);
        string blocker = Path.Combine(_dir, "blocker");
        File.WriteAllText(blocker, "파일");               // 폴더가 있어야 할 자리에 파일
        var file = new LicenseFile(Path.Combine(blocker, "license.json"));
        Assert.False(file.Save(new LicenseData { Key = "x" }));
    }

    // ── 켤 때 흐름 ───────────────────────────────────────────

    [Fact]
    public async Task Without_a_saved_key_the_gate_asks_for_one_and_never_calls_the_server()
    {
        var (gate, server, _, _) = Gate();
        var state = await gate.StartAsync();
        Assert.Equal(Access.NoKey, state.Access);
        Assert.Empty(server.Calls);
        Assert.Null(gate.SavedTail);
    }

    [Fact]
    public async Task A_granted_key_opens_and_is_saved_with_the_lease()
    {
        var (gate, server, file, _) = Gate();
        string body = KeyCode.New();
        server.Answer = server.Grant(Me);
        var state = await gate.EnterAsync(KeyCode.Format(body).ToLowerInvariant());

        Assert.Equal(Access.Open, state.Access);
        Assert.False(state.Offline);
        Assert.Equal("자기야 친구", state.Lease!.Who);
        Assert.Equal(state, gate.State);
        var saved = file.Load();
        Assert.Equal(body, saved.Key);                                  // 몸통만 · 대문자
        Assert.NotNull(saved.Lease);
        Assert.Equal(T0, saved.Seen);
        Assert.Equal(KeyCode.Tail(body), gate.SavedTail);
        // 서버에 간 것: 몸통 · 이 PC · 판 · 운영체제
        var call = Assert.Single(server.Calls);
        Assert.Equal((body, Me, "0.12.0", "win"), (call.Key, call.Device, call.Version, call.Platform));
    }

    [Fact]
    public async Task A_mistyped_key_is_caught_without_asking_the_server()
    {
        var (gate, server, file, _) = Gate();
        string body = KeyCode.New();
        string typo = body[..^1] + KeyCode.Alphabet.First(c => c != body[^1]);
        var state = await gate.EnterAsync(typo);
        Assert.Equal(Access.Mistyped, state.Access);
        Assert.Empty(server.Calls);
        Assert.Null(file.Load().Key);
    }

    [Theory]
    [InlineData(Denial.Unknown)]
    [InlineData(Denial.Revoked)]
    [InlineData(Denial.Expired)]
    [InlineData(Denial.TooManyDevices)]
    public async Task A_refused_key_is_not_saved_and_tells_why(Denial denial)
    {
        var (gate, server, file, _) = Gate();
        server.Answer = _ => new Activation.Refused(denial);
        var state = await gate.EnterAsync(KeyCode.New());
        Assert.Equal(Access.Refused, state.Access);
        Assert.Equal(denial, state.Denial);
        Assert.Null(file.Load().Key);
    }

    [Fact]
    public async Task At_start_a_saved_key_is_asked_again_and_the_lease_renewed()
    {
        var (gate, server, file, clock) = Gate();
        server.Answer = server.Grant(Me);
        await gate.EnterAsync(KeyCode.New());
        string first = file.Load().Lease!;

        clock.Now = T0.AddHours(30);
        var (again, _, _, _) = Gate(file, server, clock);
        var state = await again.StartAsync();
        Assert.Equal(Access.Open, state.Access);
        Assert.False(state.Offline);
        Assert.NotEqual(first, file.Load().Lease);
        Assert.Equal(T0.AddHours(30), file.Load().Seen);
        Assert.Equal(2, server.Calls.Count);
    }

    [Fact]
    public async Task A_pc_whose_clock_ran_ahead_opens_offline_again_once_the_server_has_answered()
    {
        var (gate, server, file, clock) = Gate();
        server.Answer = server.Grant(Me);
        server.ServerNow = T0;
        clock.Now = T0.AddDays(10);              // 이 PC 시계가 열흘 앞서 있었다 (서버는 바른 시각)
        Assert.Equal(Access.Open, (await gate.EnterAsync(KeyCode.New())).Access);
        Assert.Equal(T0, file.Load().Seen);      // 「마지막으로 본 시각」 은 서버 시각으로

        // 시계를 고친 뒤 서버에 못 닿아도 저장된 확인으로 열린다 (앞선 시각이 남아 있으면 「시계를 되돌렸다」 로 막혔다)
        clock.Now = T0.AddHours(2);
        server.Answer = _ => new Activation.Unreachable("timeout");
        var state = await Gate(file, server, clock).Gate.StartAsync();
        Assert.Equal((Access.Open, true), (state.Access, state.Offline));

        // 되돌리기는 여전히 막는다: 서버가 준 시각보다 한 시간 넘게 이르면 안 열린다
        clock.Now = T0.AddHours(-2);
        Assert.Equal(Access.Unreachable, (await Gate(file, server, clock).Gate.StartAsync()).Access);
    }

    [Fact]
    public async Task When_the_server_is_down_a_valid_saved_lease_still_opens()
    {
        var (gate, server, file, clock) = Gate();
        server.Answer = server.Grant(Me);
        await gate.EnterAsync(KeyCode.New());

        server.Answer = _ => new Activation.Unreachable("timeout");
        clock.Now = T0.AddDays(2);
        var state = await Gate(file, server, clock).Gate.StartAsync();
        Assert.Equal(Access.Open, state.Access);
        Assert.True(state.Offline);
        Assert.Equal(T0.AddDays(2), file.Load().Seen);

        // 사용권 기한(3일)이 지나면 서버에 닿을 때까지 못 연다
        clock.Now = T0.AddDays(3).AddMinutes(1);
        Assert.Equal(Access.Unreachable, (await Gate(file, server, clock).Gate.StartAsync()).Access);
        // 서버가 돌아오면 다시 열린다
        server.Answer = server.Grant(Me);
        Assert.Equal(Access.Open, (await Gate(file, server, clock).Gate.StartAsync()).Access);
    }

    [Fact]
    public async Task Peek_opens_from_the_saved_lease_without_asking_the_server()
    {
        var (gate, server, file, clock) = Gate();
        Assert.Null(gate.Peek());                                         // 키가 없으면 열 것도 없다
        server.Answer = server.Grant(Me);
        await gate.EnterAsync(KeyCode.New());

        var fresh = Gate(file, server, clock).Gate;
        int calls = server.Calls.Count;
        var peek = fresh.Peek();
        Assert.True(peek!.IsOpen);
        Assert.False(peek.Offline);                                       // 못 닿은 것이 아니라 아직 안 물은 것
        Assert.Equal(calls, server.Calls.Count);                        // 서버에 안 물음
        Assert.Equal(Access.NoKey, fresh.State.Access);                   // 상태는 StartAsync 가 정한다

        clock.Now = T0.AddDays(4);                                        // 사용권 기한이 지나면 바로 열지 않는다
        Assert.Null(fresh.Peek());
        clock.Now = T0;
        File.WriteAllText(file.FilePath, File.ReadAllText(file.FilePath).Replace("\"lease\"", "\"lease_gone\""));
        Assert.Null(fresh.Peek());                                        // 사용권이 없으면 (끊긴 뒤) 열지 않는다
    }

    [Fact]
    public async Task Rolling_the_clock_back_does_not_revive_a_saved_lease()
    {
        var (gate, server, file, clock) = Gate();
        server.Answer = server.Grant(Me);
        await gate.EnterAsync(KeyCode.New());
        clock.Now = T0.AddDays(2);
        server.Answer = _ => new Activation.Unreachable("timeout");
        Assert.True((await Gate(file, server, clock).Gate.StartAsync()).IsOpen);     // 2일째에 한 번 봄

        clock.Now = T0.AddDays(1);                                                     // 하루 되돌림 (사용권 기한 안)
        Assert.Equal(Access.Unreachable, (await Gate(file, server, clock).Gate.StartAsync()).Access);
    }

    [Fact]
    public async Task The_clock_cannot_creep_back_an_hour_at_a_time()
    {
        var (gate, server, file, clock) = Gate();
        server.Answer = server.Grant(Me);
        clock.Now = T0.AddDays(1);
        await gate.EnterAsync(KeyCode.New());                         // 1일째 · 사용권 4일째까지
        server.Answer = _ => new Activation.Unreachable("blocked");

        // 봐주는 폭(1시간)보다 조금씩만 되돌리며 켜기를 되풀이해도, 마지막으로 본 시각은 내려가지 않는다
        clock.Now = T0.AddDays(1) - TimeSpan.FromMinutes(59);
        Assert.True((await Gate(file, server, clock).Gate.StartAsync()).IsOpen);
        clock.Now -= TimeSpan.FromMinutes(59);
        Assert.False((await Gate(file, server, clock).Gate.StartAsync()).IsOpen);
        Assert.Equal(T0.AddDays(1), file.Load().Seen);
    }

    [Fact]
    public async Task A_lease_copied_from_another_pc_does_not_open_offline()
    {
        var (gate, server, file, clock) = Gate(device: OtherPc);
        server.Answer = server.Grant(OtherPc);
        await gate.EnterAsync(KeyCode.New());                         // 다른 PC 가 받은 license.json 을

        server.Answer = _ => new Activation.Unreachable("offline");
        var state = await Gate(file, server, clock).Gate.StartAsync(); // 이 PC 로 가져옴
        Assert.Equal(Access.Unreachable, state.Access);
    }

    [Fact]
    public async Task A_server_reply_that_does_not_verify_is_treated_as_unreachable()
    {
        var (gate, server, file, clock) = Gate();
        server.Answer = server.Grant(Me);
        await gate.EnterAsync(KeyCode.New());

        using var stranger = NewKey();
        foreach (var bad in new Func<ActivateRequest, Activation>[]
        {
            _ => new Activation.Granted(LeaseToken.Sign(LeaseFor(Me, T0.AddDays(3)), stranger)),   // 다른 비밀키
            server.Grant(OtherPc),                                                                 // 다른 PC 의 것
            _ => new Activation.Granted("garbage"),
            _ => throw new InvalidOperationException("서버 고장"),
        })
        {
            server.Answer = bad;
            var state = await Gate(file, server, clock).Gate.StartAsync();
            Assert.Equal(Access.Open, state.Access);
            Assert.True(state.Offline);                              // 저장된 사용권으로 열고, 저장된 것은 그대로
            Assert.Equal(LeaseVerdict.Ok, LeaseToken.Check(file.Load().Lease, server.Trust, Me, clock.Now, null, out _));
        }
    }

    [Fact]
    public async Task A_fresh_lease_opens_even_if_this_pc_clock_is_behind()
    {
        var (gate, server, _, clock) = Gate();
        server.Answer = server.Grant(Me);
        clock.Now = T0.AddHours(-5);                                   // 서버는 T0 에 서명 · 이 PC 시계는 5시간 늦음
        Assert.True((await gate.EnterAsync(KeyCode.New())).IsOpen);
    }

    [Fact]
    public async Task A_key_refused_at_start_keeps_the_key_but_drops_the_lease()
    {
        var (gate, server, file, clock) = Gate();
        server.Answer = server.Grant(Me);
        string body = KeyCode.New();
        await gate.EnterAsync(body);

        server.Answer = _ => new Activation.Refused(Denial.Revoked);
        var state = await Gate(file, server, clock).Gate.StartAsync();
        Assert.Equal(Access.Refused, state.Access);
        Assert.Equal(Denial.Revoked, state.Denial);
        Assert.Equal(body, file.Load().Key);
        Assert.Null(file.Load().Lease);

        // 끊긴 뒤에는 서버를 막아도 저장된 사용권으로 못 연다
        server.Answer = _ => new Activation.Unreachable("blocked");
        Assert.Equal(Access.Unreachable, (await Gate(file, server, clock).Gate.StartAsync()).Access);
        // 자기야가 되살리면 다음에 켤 때 바로 열린다
        server.Answer = server.Grant(Me);
        Assert.True((await Gate(file, server, clock).Gate.StartAsync()).IsOpen);
    }

    [Fact]
    public async Task Refreshing_while_open_renews_quietly_and_a_refusal_waits_for_the_next_start()
    {
        var (gate, server, file, clock) = Gate();
        server.Answer = server.Grant(Me);
        await gate.EnterAsync(KeyCode.New());

        clock.Now = T0.AddHours(6);
        var renewed = await gate.RefreshAsync();
        Assert.True(renewed.IsOpen);
        Assert.Equal(T0.AddHours(6), renewed.Lease!.Issued);

        server.Answer = _ => new Activation.Unreachable("timeout");
        Assert.Same(renewed, await gate.RefreshAsync());                  // 못 닿으면 그대로

        server.Answer = _ => new Activation.Refused(Denial.Revoked);
        var refused = await gate.RefreshAsync();
        Assert.True(refused.IsOpen);                                       // 도는 것은 안 끊는다
        Assert.Equal(Denial.Revoked, refused.RefusedLater);
        Assert.Null(file.Load().Lease);                                     // 다음에 켤 때는 막힌다
        server.Answer = _ => new Activation.Unreachable("timeout");
        Assert.False((await Gate(file, server, clock).Gate.StartAsync()).IsOpen);
    }

    [Fact]
    public async Task Refresh_does_nothing_unless_open()
    {
        var (gate, server, _, _) = Gate();
        server.Answer = server.Grant(Me);
        Assert.Equal(Access.NoKey, (await gate.RefreshAsync()).Access);
        Assert.Empty(server.Calls);
    }

    [Fact]
    public async Task Changing_the_key_while_open_keeps_the_old_one_unless_the_new_one_works()
    {
        var (gate, server, file, _) = Gate();
        server.Answer = server.Grant(Me);
        string old = KeyCode.New();
        var open = await gate.EnterAsync(old);

        server.Answer = _ => new Activation.Refused(Denial.Unknown);
        var tried = await gate.EnterAsync(KeyCode.New());
        Assert.Equal(Access.Refused, tried.Access);
        Assert.Same(open, gate.State);
        Assert.Equal(old, file.Load().Key);

        Assert.Equal(Access.Mistyped, (await gate.EnterAsync("SXS-0")).Access);
        Assert.Same(open, gate.State);

        server.Answer = server.Grant(Me, who: "새 키");
        string fresh = KeyCode.New();
        Assert.Equal("새 키", (await gate.EnterAsync(fresh)).Lease!.Who);
        Assert.Equal(fresh, file.Load().Key);
    }

    [Fact]
    public async Task Cancelling_a_start_is_not_mistaken_for_an_offline_server()
    {
        var (gate, server, _, _) = Gate();
        server.Answer = server.Grant(Me);
        await gate.EnterAsync(KeyCode.New());
        server.Answer = _ => throw new OperationCanceledException();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gate.StartAsync(cts.Token));
    }

    // ── 서버에 묻기 (HTTP) ───────────────────────────────────

    [Fact]
    public async Task The_client_posts_the_request_to_v1_activate()
    {
        var handler = new StubHandler((_, _) => Json(HttpStatusCode.OK, """{"lease":"a.b"}"""));
        var client = new KeyClient(new HttpClient(handler), new Uri("https://keys.example/base/"));
        var answer = await client.ActivateAsync(new ActivateRequest { Key = "K", Device = "D", Version = "1.2.3", Platform = "mac" }, default);

        Assert.Equal(new Activation.Granted("a.b"), answer);
        var (method, uri, body) = Assert.Single(handler.Seen);
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("https://keys.example/base/v1/activate", uri.ToString());
        using var json = JsonDocument.Parse(body);
        Assert.Equal("K", json.RootElement.GetProperty("key").GetString());
        Assert.Equal("D", json.RootElement.GetProperty("device").GetString());
        Assert.Equal("1.2.3", json.RootElement.GetProperty("version").GetString());
        Assert.Equal("mac", json.RootElement.GetProperty("platform").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, """{"code":"revoked"}""", "Refused:Revoked")]
    [InlineData(HttpStatusCode.Forbidden, """{"code":"too_many_devices"}""", "Refused:TooManyDevices")]
    [InlineData(HttpStatusCode.Forbidden, """{"code":"expired"}""", "Refused:Expired")]
    [InlineData(HttpStatusCode.Forbidden, """{"code":"unknown"}""", "Refused:Unknown")]
    [InlineData(HttpStatusCode.Forbidden, """{"code":"weird"}""", "Unreachable")]
    [InlineData(HttpStatusCode.Forbidden, "<html>Cloudflare</html>", "Unreachable")]   // CF 가 막은 것은 거절이 아니다
    [InlineData(HttpStatusCode.OK, """{"code":"revoked"}""", "Unreachable")]
    [InlineData(HttpStatusCode.OK, "{}", "Unreachable")]
    [InlineData(HttpStatusCode.OK, "<html>", "Unreachable")]
    [InlineData(HttpStatusCode.TooManyRequests, """{"code":"revoked"}""", "Unreachable")]
    [InlineData(HttpStatusCode.InternalServerError, "", "Unreachable")]
    [InlineData(HttpStatusCode.BadGateway, "<html>", "Unreachable")]
    public async Task Only_a_known_json_refusal_counts_as_refused(HttpStatusCode status, string body, string expected)
    {
        var client = new KeyClient(new HttpClient(new StubHandler((_, _) => Json(status, body))), new Uri("https://keys.example/"));
        var answer = await client.ActivateAsync(new ActivateRequest { Key = "K", Device = "D" }, default);
        string got = answer switch
        {
            Activation.Refused r => "Refused:" + r.Denial,
            Activation.Unreachable => "Unreachable",
            _ => "Granted",
        };
        Assert.Equal(expected, got);
    }

    [Fact]
    public async Task Network_failures_and_timeouts_are_unreachable_but_a_caller_cancel_throws()
    {
        var refused = new KeyClient(new HttpClient(new StubHandler((Func<HttpRequestMessage, CancellationToken, HttpResponseMessage>)((_, _) => throw new HttpRequestException(HttpRequestError.ConnectionError, "no")))), new Uri("https://keys.example/"));
        Assert.IsType<Activation.Unreachable>(await refused.ActivateAsync(new ActivateRequest { Key = "K", Device = "D" }, default));

        var slow = new KeyClient(new HttpClient(new StubHandler(async (_, ct) => { await Task.Delay(5000, ct); return Json(HttpStatusCode.OK, "{}"); }))
            { Timeout = TimeSpan.FromMilliseconds(100) }, new Uri("https://keys.example/"));
        Assert.Equal(new Activation.Unreachable("timeout"), await slow.ActivateAsync(new ActivateRequest { Key = "K", Device = "D" }, default));

        using var cts = new CancellationTokenSource(50);
        var hang = new KeyClient(new HttpClient(new StubHandler(async (_, ct) => { await Task.Delay(5000, ct); return Json(HttpStatusCode.OK, "{}"); })), new Uri("https://keys.example/"));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => hang.ActivateAsync(new ActivateRequest { Key = "K", Device = "D" }, cts.Token));
    }

    [Fact]
    public void The_default_client_uses_the_release_server_unless_told_otherwise()
    {
        Assert.Equal("https://key.nabomhalang.co.kr/", KeyClient.DefaultServer.ToString());
        Assert.Equal(TimeSpan.FromSeconds(8), KeyClient.Timeout);
    }

    // ── 도우미 ───────────────────────────────────────────────

    private static ECDsa NewKey() => ECDsa.Create(ECCurve.NamedCurves.nistP256);

    private static LeaseTrust Trust(params (string Kid, ECDsa Key)[] keys) =>
        new(keys.ToDictionary(k => k.Kid, k => Convert.ToBase64String(k.Key.ExportSubjectPublicKeyInfo())));

    private static Lease LeaseFor(string device, DateTimeOffset until, DateTimeOffset? keyUntil = null) => new()
    {
        Kid = "k1",
        Who = "자기야 친구",
        Tail = "ABCDE",
        Device = device,
        KeyUntilSeconds = keyUntil?.ToUnixTimeSeconds(),
        UntilSeconds = until.ToUnixTimeSeconds(),
        IssuedSeconds = T0.ToUnixTimeSeconds(),
    };

    private (LicenseGate Gate, FakeKeyServer Server, LicenseFile File, Clock Clock) Gate(LicenseFile? file = null, FakeKeyServer? server = null, Clock? clock = null, string device = Me)
    {
        file ??= new LicenseFile(Path.Combine(_dir, "license.json"));
        clock ??= new Clock { Now = T0 };
        server ??= new FakeKeyServer(clock);
        return (new LicenseGate(file, server, server.Trust, device, "0.12.0", "win", () => clock.Now), server, file, clock);
    }

    private static string BodyWith(char a, char b)
    {
        while (true)
        {
            string body = KeyCode.New();
            if (body[..^1].Contains(a) && body[..^1].Contains(b)) return body;
        }
    }

    private static string BodyStarting(string head)
    {
        while (true)
        {
            string body = KeyCode.New();
            string candidate = head + body[head.Length..^1];
            // 확인 글자를 다시 셈하려면 Normalize 가 받는 끝 글자를 찾는다
            foreach (char c in KeyCode.Alphabet)
                if (KeyCode.Normalize(candidate + c) is { } ok) return ok;
        }
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Pad(string b64url)
    {
        string s = b64url.Replace('-', '+').Replace('_', '/');
        return s + new string('=', (4 - s.Length % 4) % 4);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, body.StartsWith('<') ? "text/html" : "application/json") };

    private sealed class Clock
    {
        public DateTimeOffset Now { get; set; }
    }

    /// <summary>가짜 키 서버: 진짜처럼 비밀키로 서명한다 (사용권 기한 3일 · 서명 시각 = 서버 시계 T0 기준 + 흐른 만큼).</summary>
    private sealed class FakeKeyServer : IKeyServer, IDisposable
    {
        private readonly ECDsa _key = NewKey();
        private readonly Clock _clock;

        public FakeKeyServer(Clock clock)
        {
            _clock = clock;
            Trust = LicenseTests.Trust(("k1", _key));
        }

        public LeaseTrust Trust { get; }
        public List<ActivateRequest> Calls { get; } = [];
        public Func<ActivateRequest, Activation> Answer { get; set; } = _ => new Activation.Unreachable("off");

        /// <summary>서버 시계를 이 PC 시계와 따로 둘 때 (이 PC 시계가 앞서 있는 경우).</summary>
        public DateTimeOffset? ServerNow { get; set; }

        public Func<ActivateRequest, Activation> Grant(string device, string who = "자기야 친구") => _ =>
        {
            // 서버 시계는 언제나 바른 시각 (이 PC 시계가 T0 보다 늦게 맞춰져 있어도 서버는 T0 이후)
            var now = ServerNow ?? (_clock.Now < T0 ? T0 : _clock.Now);
            return new Activation.Granted(LeaseToken.Sign(new Lease
            {
                Kid = "k1",
                Who = who,
                Tail = "ABCDE",
                Device = device,
                UntilSeconds = now.AddDays(3).ToUnixTimeSeconds(),
                IssuedSeconds = now.ToUnixTimeSeconds(),
            }, _key));
        };

        public Task<Activation> ActivateAsync(ActivateRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls.Add(request);
            return Task.FromResult(Answer(request));
        }

        public void Dispose() => _key.Dispose();
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        public StubHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> reply) : this((r, ct) => Task.FromResult(reply(r, ct))) { }

        public List<(HttpMethod Method, Uri Uri, string Body)> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            string body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Seen.Add((request.Method, request.RequestUri!, body));
            return await reply(request, ct);
        }
    }
}
