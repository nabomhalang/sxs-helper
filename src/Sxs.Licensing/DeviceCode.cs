using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Sxs.Licensing;

/// <summary>
/// 이 PC 를 가리키는 값 (키 하나에 PC 몇 대인지 세려고). 원문(윈도우 MachineGuid · 맥 IOPlatformUUID)은 서버로 보내지 않고 해시만 보낸다.
/// 원문을 못 읽는 PC 는 자료 폴더에 만들어 둔 난수를 쓴다.
/// </summary>
public static partial class DeviceCode
{
    /// <summary>원문 → 서버에 보내는 값 (16진수 32자).</summary>
    public static string From(string raw) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("sxs-device-v1:" + raw.Trim().ToLowerInvariant())))[..32];

    /// <summary>이 PC 의 값. <paramref name="fallbackFile"/> = 원문을 못 읽을 때 난수를 적어 두는 파일.</summary>
    public static string ThisMachine(string fallbackFile) => ThisMachine(fallbackFile, ReadRaw);

    internal static string ThisMachine(string fallbackFile, Func<string?> raw) => From(raw() ?? Fallback(fallbackFile));

    /// <summary>운영체제가 주는 PC 고유값. 못 읽으면 null.</summary>
    public static string? ReadRaw()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return WindowsGuid();
            if (OperatingSystem.IsMacOS()) return MacUuid();
            if (OperatingSystem.IsLinux())
                foreach (var path in new[] { "/etc/machine-id", "/var/lib/dbus/machine-id" })
                    if (File.Exists(path) && File.ReadAllText(path).Trim() is { Length: >= 16 } id) return id;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return null;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string? WindowsGuid()
    {
        // 64비트 쪽을 본다 (32비트 앱이 읽으면 다른 곳으로 돌려진다)
        using var root = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
        using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
        return key?.GetValue("MachineGuid") is string { Length: >= 16 } guid ? guid : null;
    }

    private static string? MacUuid()
    {
        var start = new ProcessStartInfo("/usr/sbin/ioreg", "-rd1 -c IOPlatformExpertDevice")
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = Process.Start(start);
        if (process is null) return null;
        string output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(5000)) { try { process.Kill(); } catch (InvalidOperationException) { } return null; }
        return ParseIoreg(output);
    }

    /// <summary><c>"IOPlatformUUID" = "…"</c> 줄에서 값만.</summary>
    public static string? ParseIoreg(string output) =>
        IoregUuid().Match(output) is { Success: true } m ? m.Groups[1].Value : null;

    private static string Fallback(string file)
    {
        try
        {
            if (File.Exists(file) && File.ReadAllText(file).Trim() is { Length: 32 } saved) return "fallback:" + saved;
            string made = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            File.WriteAllText(file, made);
            return "fallback:" + made;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 적지도 못하면 이번에만 쓰는 값 (켤 때마다 새 PC 로 세어지지만 막히지는 않게 — 서버가 오래 안 본 PC 는 세지 않는다)
            return "fallback:" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        }
    }

    [GeneratedRegex("\"IOPlatformUUID\"\\s*=\\s*\"([0-9A-Fa-f-]{16,})\"")]
    private static partial Regex IoregUuid();
}
