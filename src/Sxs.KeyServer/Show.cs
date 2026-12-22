using System.Globalization;
using Sxs.Licensing;

namespace Sxs.KeyServer;

/// <summary>관리 화면 · 명령줄에 보이는 말 (한국 시각 · 해요체).</summary>
public static class Show
{
    private static readonly CultureInfo Ko = CultureInfo.GetCultureInfo("ko-KR");

    public static DateTimeOffset Kst(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, KeyDesk.Kst);

    /// <summary>「12월 31일 23:59」 (해가 다르면 해까지).</summary>
    public static string When(DateTimeOffset at, DateTimeOffset? now = null)
    {
        var k = Kst(at);
        var n = Kst(now ?? DateTimeOffset.UtcNow);
        return k.Year == n.Year ? k.ToString("M월 d일 HH:mm", Ko) : k.ToString("yyyy년 M월 d일 HH:mm", Ko);
    }

    /// <summary>「3시간 전」 · 「방금」 · 「5일 전」.</summary>
    public static string Ago(DateTimeOffset at, DateTimeOffset now)
    {
        var gap = now - at;
        if (gap < TimeSpan.FromMinutes(1)) return "방금";
        if (gap < TimeSpan.FromHours(1)) return $"{(int)gap.TotalMinutes}분 전";
        if (gap < TimeSpan.FromDays(1)) return $"{(int)gap.TotalHours}시간 전";
        return $"{(int)gap.TotalDays}일 전";
    }

    /// <summary>「12월 31일까지」 · 「기한 없음」.</summary>
    public static string Until(DateTimeOffset? until, DateTimeOffset? now = null)
    {
        if (until is not { } u) return "기한 없음";
        var k = Kst(u);
        var n = Kst(now ?? DateTimeOffset.UtcNow);
        return (k.Year == n.Year ? k.ToString("M월 d일", Ko) : k.ToString("yyyy년 M월 d일", Ko)) + "까지";
    }

    /// <summary>「9일 남음」 · 「오늘까지」 · 「3일 지남」.</summary>
    public static string Left(DateTimeOffset? until, DateTimeOffset now)
    {
        if (until is not { } u) return "";
        int days = (Kst(u).Date - Kst(now).Date).Days;
        return u <= now ? $"{Math.Max(1, -days)}일 지남" : days == 0 ? "오늘까지" : $"{days}일 남음";
    }

    public static string Status(KeyStatus status) => status switch
    {
        KeyStatus.Active => "쓰는 중",
        KeyStatus.Unused => "아직 안 씀",
        KeyStatus.Expired => "기한 지남",
        KeyStatus.Revoked => "끊음",
        _ => "",
    };

    public static string StatusClass(KeyStatus status) => status switch
    {
        KeyStatus.Active => "ok",
        KeyStatus.Unused => "idle",
        KeyStatus.Expired => "warn",
        _ => "bad",
    };

    public static string Platform(string platform) => platform switch
    {
        "win" => "윈도우",
        "mac" => "맥",
        "" => "모름",
        _ => platform,
    };

    public static string Code(string code) => DenialCodes.Parse(code) switch
    {
        Denial.TooManyDevices => "PC 수를 넘어 거절",
        Denial.Revoked => "끊은 키로 시도",
        Denial.Expired => "기한 지난 키로 시도",
        _ => code,
    };

    /// <summary>PC 값 앞 8자를 4자씩 (「3f2a · 91c0」).</summary>
    public static string Device(string device) => device.Length >= 8 ? $"{device[..4]} · {device[4..8]}" : device;
}
