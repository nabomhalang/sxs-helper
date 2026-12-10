using System.ComponentModel;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;

namespace Sxs.Core.Emulators;

/// <summary>진짜 컴퓨터. 레지스트리 · 다른 프로세스의 명령줄은 윈도우에서만 읽힌다 (다른 곳에서는 「없음」).</summary>
public sealed class SystemHost : IHost
{
    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public IReadOnlyList<string>? ReadLines(string path)
    {
        try
        {
            return File.ReadAllLines(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public string? FindFile(string dir, string fileName, int depth)
    {
        try
        {
            var options = new System.IO.EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = depth, IgnoreInaccessible = true };
            return Directory.EnumerateFiles(dir, fileName, options).FirstOrDefault();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public string? Env(string name) => Environment.GetEnvironmentVariable(name);

    public string? RegistryValue(string key, string name)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var opened = Open(key);
            return opened?.GetValue(name)?.ToString();
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    public IReadOnlyList<IReadOnlyDictionary<string, string>> RegistryChildren(string key)
    {
        var list = new List<IReadOnlyDictionary<string, string>>();
        if (!OperatingSystem.IsWindows()) return list;
        try
        {
            using var opened = Open(key);
            if (opened is null) return list;
            foreach (var childName in opened.GetSubKeyNames())
            {
                try
                {
                    using var child = opened.OpenSubKey(childName);
                    if (child is null) continue;
                    var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var valueName in child.GetValueNames()) values[valueName] = child.GetValue(valueName)?.ToString() ?? "";
                    list.Add(values);
                }
                catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
                {
                    // 못 여는 키는 건너뛴다
                }
            }
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
        }
        return list;
    }

    [SupportedOSPlatform("windows")]
    private static RegistryKey? Open(string key)
    {
        int cut = key.IndexOf('\\');
        var hive = key[..cut] switch
        {
            "HKLM" => Registry.LocalMachine,
            "HKCU" => Registry.CurrentUser,
            var other => throw new ArgumentException($"모르는 레지스트리 뿌리: {other}"),
        };
        return hive.OpenSubKey(key[(cut + 1)..]);
    }

    public IReadOnlyList<string> CommandLines(string processName)
    {
        var list = new List<string>();
        if (!OperatingSystem.IsWindows()) return list;
        try
        {
            using var searcher = new ManagementObjectSearcher($"SELECT CommandLine FROM Win32_Process WHERE Name='{processName.Replace("'", "")}'");
            using var found = searcher.Get();
            foreach (var process in found)
                using (process) list.Add(process["CommandLine"] as string ?? "");
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
        }
        return list;
    }

    public async Task<string?> RunAsync(string exe, string arguments, int timeoutMs, CancellationToken ct = default)
    {
        Process? process;
        try
        {
            process = Process.Start(new ProcessStartInfo(exe, arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            });
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
        if (process is null) return null;
        using (process)
        {
            var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            // 오류 통로는 막히지 않게 비우기만 한다
            Forget(process.StandardError.ReadToEndAsync(CancellationToken.None));
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(timeoutMs);
            try
            {
                await process.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill();
                }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception)
                {
                }
                Forget(output);
                ct.ThrowIfCancellationRequested();
                return null;
            }
            // 출력 통로를 다른 프로세스(예: 처음 뜬 adb 서버)가 잡고 있으면 끝없이 기다리지 않는다
            try
            {
                return await output.WaitAsync(TimeSpan.FromSeconds(5), ct);
            }
            catch (TimeoutException)
            {
                Forget(output);
                return null;
            }
            catch (OperationCanceledException)
            {
                Forget(output);
                throw;
            }
        }
    }

    public async Task StartAsync(string exe, string arguments, int waitMs, CancellationToken ct = default)
    {
        Process? process;
        try
        {
            process = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden });
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
        {
            return;
        }
        if (process is null) return;
        using (process)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(waitMs);
            try
            {
                await process.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                ct.ThrowIfCancellationRequested();
            }
        }
    }

    /// <summary>끝까지 안 기다리는 일이 나중에 실패해도 조용히 넘어가게.</summary>
    private static void Forget(Task task) =>
        task.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
}
