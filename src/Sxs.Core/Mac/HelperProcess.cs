using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

namespace Sxs.Core.Mac;

/// <summary>
/// 맥 도우미 일꾼(Swift) 하나: 한 줄에 하나씩 주고받는 프로세스. 앱이 꺼지면 표준 입력이 닫혀서 일꾼도 스스로 끝난다.
/// 줄은 전부 UTF-8 (맥 · 리눅스 기본과 상관없이 BOM 없이).
/// </summary>
public sealed class HelperProcess : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly Process _process;
    private readonly Lock _writing = new();
    private int _ended;

    /// <summary>한 줄이 올 때마다 (읽는 스레드에서). 끝나면 null 하나.</summary>
    private readonly Action<string?> _onLine;

    private HelperProcess(Process process, Action<string?> onLine)
    {
        _process = process;
        _onLine = onLine;
    }

    public bool Alive
    {
        get
        {
            try { return Volatile.Read(ref _ended) == 0 && !_process.HasExited; }
            catch (InvalidOperationException) { return false; }
        }
    }

    /// <summary>못 켜면 null — 까닭은 problem 에.</summary>
    public static HelperProcess? Start(string file, IReadOnlyList<string> args, Action<string?> onLine, out string problem)
    {
        problem = "";
        if (!File.Exists(file))
        {
            problem = "맥 도우미 파일을 못 찾았어요 · 앱을 다시 받아 주세요";
            return null;
        }
        var info = new ProcessStartInfo(file)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardInputEncoding = Utf8,
            StandardOutputEncoding = Utf8,
        };
        foreach (string a in args) info.ArgumentList.Add(a);
        try
        {
            var process = new Process { StartInfo = info };
            if (!process.Start())
            {
                problem = "맥 도우미를 켜지 못했어요";
                return null;
            }
            var helper = new HelperProcess(process, onLine);
            new Thread(helper.ReadLoop) { IsBackground = true, Name = "mac-helper" }.Start();
            return helper;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            problem = "맥 도우미를 켜지 못했어요 · " + e.Message;
            return null;
        }
    }

    private void ReadLoop()
    {
        try
        {
            while (_process.StandardOutput.ReadLine() is { } line) _onLine(line);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // 끝났거나 치워졌다
        }
        if (Interlocked.Exchange(ref _ended, 1) == 0) _onLine(null);
    }

    /// <summary>한 줄 보낸다. 일꾼이 끝났으면 false.</summary>
    public bool Write(string line)
    {
        lock (_writing)
        {
            try
            {
                _process.StandardInput.Write(line);
                _process.StandardInput.Write('\n');
                _process.StandardInput.Flush();
                return true;
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
            {
                return false;
            }
        }
    }

    public void Dispose()
    {
        try { _process.StandardInput.Close(); }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
        try
        {
            if (!_process.WaitForExit(800)) _process.Kill();
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        _process.Dispose();
    }
}

/// <summary>답 하나씩 기다리는 줄 주고받기 (글자 읽기용).</summary>
internal sealed class LineExchange : IDisposable
{
    private readonly BlockingCollection<string?> _answers = [];
    private readonly HelperProcess _helper;

    private LineExchange(HelperProcess helper) => _helper = helper;

    public bool Alive => _helper.Alive;

    public static LineExchange? Start(string file, IReadOnlyList<string> args, out string problem)
    {
        LineExchange? me = null;
        var early = new ConcurrentQueue<string?>();
        var helper = HelperProcess.Start(file, args, line =>
        {
            if (me is { } m) m._answers.Add(line);
            else early.Enqueue(line);
        }, out problem);
        if (helper is null) return null;
        var made = new LineExchange(helper);
        while (early.TryDequeue(out var line)) made._answers.Add(line);
        me = made;
        return made;
    }

    /// <summary>한 줄 보내고 한 줄 받는다. 시간 안에 안 오거나 끝났으면 null.</summary>
    public string? Ask(string line, TimeSpan timeout)
    {
        while (_answers.TryTake(out _)) { }     // 늦게 온 옛 답은 버린다
        if (!_helper.Write(line)) return null;
        return _answers.TryTake(out var answer, timeout) ? answer : null;
    }

    public void Dispose()
    {
        _helper.Dispose();
        _answers.Dispose();
    }
}
