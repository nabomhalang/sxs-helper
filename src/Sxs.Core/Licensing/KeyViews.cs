using System.Globalization;
using Sxs.Licensing;

namespace Sxs.Core.Licensing;

/// <summary>키 화면 · 설정 › 키 에 보이는 말 (윈도우 · 맥이 같이 쓴다).</summary>
public static class KeyViews
{
    private static readonly CultureInfo Ko = CultureInfo.GetCultureInfo("ko-KR");
    private static readonly TimeZoneInfo Kst = FindKst();

    public const string Title = "키를 넣어 주세요";

    public const string TitleChecking = "키를 확인하고 있어요";

    public const string Lead = "도우미는 받은 키가 있어야 쓸 수 있어요. 키는 SXS- 로 시작하는 글자예요.";

    public const string Placeholder = "SXS-XXXXX-XXXXX-XXXXX-XXXXX";

    public const string Checking = "키를 확인하고 있어요…";

    public const string Foot = "키가 없으면 키를 준 사람에게 물어봐 주세요. 키 하나로 쓸 수 있는 PC 수가 정해져 있어요.";

    /// <summary>키 화면의 알림 한 줄 (말할 것이 없으면 빈 글).</summary>
    /// <param name="savedTail">켤 때 저장된 키로 물었으면 그 키 끝 5자 (넣은 키를 물은 것이면 null).</param>
    public static string Message(LicenseState state, string? savedTail = null)
    {
        string which = savedTail is { Length: > 0 } tail ? $"저장된 키(끝 {tail})는 " : "";
        return state.Access switch
        {
            Access.Mistyped => "키 모양이 맞지 않아요. 빠진 글자나 잘못 옮긴 글자가 없는지 봐 주세요.",
            Access.Refused => state.Denial switch
            {
                Denial.Revoked => $"{which}쓸 수 없게 된 키예요. 키를 준 사람에게 물어봐 주세요.",
                Denial.Expired => $"{which}기한이 지난 키예요. 키를 준 사람에게 기한을 늘려 달라고 해 주세요.",
                Denial.TooManyDevices => $"{which}쓸 수 있는 PC 수를 다 쓴 키예요. 키를 준 사람에게 자리를 풀어 달라고 해 주세요.",
                _ => savedTail is { Length: > 0 } ? $"{which}이제 없는 키예요. 새 키를 넣어 주세요." : "없는 키예요. 받은 키를 다시 확인해 주세요.",
            },
            Access.Unreachable => "키 서버에 닿지 못했어요. 인터넷을 확인하고 「다시 확인」 을 눌러 주세요.",
            _ => "",
        };
    }

    /// <summary>알림이 나쁜 소식인가 (빨간 글).</summary>
    public static bool IsProblem(LicenseState state) => state.Access is Access.Mistyped or Access.Refused or Access.Unreachable;

    /// <summary>「다시 확인」 을 보일까 (저장된 키가 있고 서버에 못 닿았을 때 · 끊겼다가 되살렸을 수도 있을 때).</summary>
    public static bool CanRetry(LicenseState state, bool hasSavedKey) => hasSavedKey && state.Access is Access.Unreachable or Access.Refused;

    /// <summary>설정 › 키 첫 줄: 「길드 친구 님의 키」.</summary>
    public static string Owner(Lease lease) => $"{lease.Who} 님의 키";

    /// <summary>설정 › 키 둘째 줄: 「끝 ABCDE · 12월 31일까지 · 3시간 전에 확인」.</summary>
    public static string Detail(LicenseState state, DateTimeOffset now)
    {
        if (state.Lease is not { } lease) return "";
        var parts = new List<string> { $"끝 {lease.Tail}", lease.KeyUntil is { } until ? Until(until, now) : "기한 없음" };
        parts.Add(state.Offline ? "서버에 못 닿아 저장된 확인으로 열었어요" : Ago(lease.Issued, now) + " 확인");
        return string.Join(" · ", parts);
    }

    /// <summary>
    /// 열린 채 쓰다가 닫아야 하나: 서버가 거절했거나 (<see cref="LicenseState.RefusedLater"/>),
    /// 서버에 못 닿은 채 저장된 확인의 기한이 지났으면. 창은 매크로가 안 돌 때만 닫는다 (도는 것은 끊지 않는다).
    /// </summary>
    public static bool ShouldClose(LicenseState state, DateTimeOffset now) =>
        state.RefusedLater is not null || (state.IsOpen && state.Lease is { } lease && now >= lease.Until);

    /// <summary><see cref="ShouldClose"/> 일 때 키 화면에 보일 상태.</summary>
    public static LicenseState Closed(LicenseState state) =>
        state.RefusedLater is { } denial ? new LicenseState(Access.Refused, Denial: denial) : new LicenseState(Access.Unreachable);

    /// <summary>설정 › 키 알림 (쓰는 중에 거절됨 · 기한이 곧 끝남 · 서버에 못 닿음). 없으면 빈 글.</summary>
    public static string Notice(LicenseState state, DateTimeOffset now)
    {
        if (state.RefusedLater is { } later)
            return later switch
            {
                Denial.Revoked => "이 키가 끊겼어요. 도는 매크로는 끝까지 하고, 멈추면 키 화면으로 바뀌어요.",
                Denial.Expired => "이 키의 기한이 지났어요. 도는 매크로는 끝까지 하고, 멈추면 키 화면으로 바뀌어요.",
                Denial.TooManyDevices => "이 PC 의 자리가 풀렸어요. 도는 매크로는 끝까지 하고, 멈추면 키 화면으로 바뀌어요.",
                _ => "이 키를 서버가 더 받지 않아요. 도는 매크로는 끝까지 하고, 멈추면 키 화면으로 바뀌어요.",
            };
        if (state.Lease is { } lease && lease.KeyUntil is { } until && until - now < TimeSpan.FromDays(3) && until > now)
            return $"키 기한이 {Until(until, now)}예요. 계속 쓰려면 키를 준 사람에게 늘려 달라고 해 주세요.";
        if (state.Offline && state.Lease is { } offline)
            return $"키 서버에 닿지 못해서 저장해 둔 확인으로 열었어요. {When(offline.Until, now)}까지 서버에 한 번 닿아야 해요.";
        return "";
    }

    /// <summary>이 PC 를 가리키는 짧은 글 (관리 화면의 「3f2a · 91c0」 과 같은 모양 — 자리를 풀어 달라고 할 때).</summary>
    public static string Device(string device) => device.Length >= 8 ? $"이 PC: {device[..4]} · {device[4..8]}" : "";

    public static string Until(DateTimeOffset until, DateTimeOffset now)
    {
        var k = TimeZoneInfo.ConvertTime(until, Kst);
        var n = TimeZoneInfo.ConvertTime(now, Kst);
        return (k.Year == n.Year ? k.ToString("M월 d일", Ko) : k.ToString("yyyy년 M월 d일", Ko)) + "까지";
    }

    private static string When(DateTimeOffset at, DateTimeOffset now)
    {
        var k = TimeZoneInfo.ConvertTime(at, Kst);
        var n = TimeZoneInfo.ConvertTime(now, Kst);
        return k.ToString(k.Year == n.Year ? "M월 d일 HH:mm" : "yyyy년 M월 d일 HH:mm", Ko);
    }

    private static string Ago(DateTimeOffset at, DateTimeOffset now)
    {
        var gap = now - at;
        if (gap < TimeSpan.FromMinutes(1)) return "방금";
        if (gap < TimeSpan.FromHours(1)) return $"{(int)gap.TotalMinutes}분 전에";
        if (gap < TimeSpan.FromDays(1)) return $"{(int)gap.TotalHours}시간 전에";
        return $"{(int)gap.TotalDays}일 전에";
    }

    private static TimeZoneInfo FindKst()
    {
        foreach (var id in new[] { "Asia/Seoul", "Korea Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("KST", TimeSpan.FromHours(9), "KST", "KST");
    }
}

/// <summary>릴리스 앱이 쓰는 키 확인 (이 PC 의 license.json · 진짜 키 서버 · 박힌 공개키).</summary>
public static class KeyRuntime
{
    public static string LicenseFile => Path.Combine(AppPaths.DataRoot, "license.json");

    public static string DeviceFallbackFile => Path.Combine(AppPaths.DataRoot, "device-id");

    /// <summary>이 PC 의 값 (한 번 읽어 둔다 — 맥은 ioreg 를 부른다).</summary>
    public static string Device => _device.Value;

    private static readonly Lazy<string> _device = new(() => DeviceCode.ThisMachine(DeviceFallbackFile));

    public static LicenseGate Create(string version, string platform) =>
        new(new LicenseFile(LicenseFile), KeyClient.CreateDefault(), LeaseTrust.Release, Device, version, platform);
}

/// <summary>그림 뽑기용 지어낸 키 상태 (<c>--render … --key revoked</c>). 실제 값은 하나도 없다.</summary>
public static class KeyDemo
{
    public const string Device = "3f2a91c0d4e5b6a7c8d9e0f1a2b3c4d5";

    public const string Tail = "7KQ2M";

    /// <summary>키 화면에 보일 상태들 (나머지는 열린 창 · 설정 › 키).</summary>
    public static readonly string[] LockedStates = ["none", "checking", "mistyped", "unknown", "revoked", "expired", "devices", "unreachable"];

    public static bool IsLocked(string which) => LockedStates.Contains(which);

    /// <summary>저장된 키로 물은 모습인가 (알림에 「저장된 키(끝 …)는」 이 붙는다).</summary>
    public static string? SavedTail(string which) => which is "checking" or "revoked" or "expired" or "devices" or "unreachable" ? Tail : null;

    public static LicenseState State(string which, DateTimeOffset now) => which switch
    {
        "none" or "checking" => new(Access.NoKey),
        "mistyped" => new(Access.Mistyped),
        "unknown" => new(Access.Refused, Denial: Denial.Unknown),
        "revoked" => new(Access.Refused, Denial: Denial.Revoked),
        "expired" => new(Access.Refused, Denial: Denial.Expired),
        "devices" => new(Access.Refused, Denial: Denial.TooManyDevices),
        "unreachable" => new(Access.Unreachable),
        "offline" => new(Access.Open, Lease(now, keyDays: 60, issuedAgo: TimeSpan.FromHours(30)), Offline: true),
        "ending" => new(Access.Open, Lease(now, keyDays: 2, issuedAgo: TimeSpan.FromMinutes(20))),
        "later" => new(Access.Open, Lease(now, keyDays: 60, issuedAgo: TimeSpan.FromHours(6))) { RefusedLater = Denial.Revoked },
        "forever" => new(Access.Open, Lease(now, keyDays: null, issuedAgo: TimeSpan.FromHours(3))),
        _ => new(Access.Open, Lease(now, keyDays: 60, issuedAgo: TimeSpan.FromHours(3))),
    };

    private static Lease Lease(DateTimeOffset now, int? keyDays, TimeSpan issuedAgo)
    {
        var issued = now - issuedAgo;
        return new Lease
        {
            Kid = "k1",
            Who = "길드 친구",
            Tail = Tail,
            Device = Device,
            KeyUntilSeconds = keyDays is { } days ? now.AddDays(days).ToUnixTimeSeconds() : null,
            UntilSeconds = issued.AddDays(3).ToUnixTimeSeconds(),
            IssuedSeconds = issued.ToUnixTimeSeconds(),
        };
    }
}
