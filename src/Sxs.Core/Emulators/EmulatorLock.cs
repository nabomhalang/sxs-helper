namespace Sxs.Core.Emulators;

/// <summary>
/// 한 에뮬레이터 창을 한 번에 한 프로그램만 쓰게 하는 잠금 (윈도우의 이름 붙은 뮤텍스).
/// PowerShell 판과 같은 이름을 써서, 옛 것과 새 것을 같이 켜도 한쪽만 누른다.
/// </summary>
public static class EmulatorLock
{
    /// <summary>LD 는 창 번호와 상관없이 하나다 — PowerShell 판이 그렇게 잡는다 (ld.exe 는 한 번에 하나만 불러야 해서).</summary>
    public static string Name(EmulatorOptions options) => options.Kind switch
    {
        EmulatorKind.MuMu or EmulatorKind.MuMuMac => $@"Global\sxs-macro-mumu-{options.Index}",
        EmulatorKind.BlueStacks or EmulatorKind.BlueStacksMac => $@"Global\sxs-macro-bluestacks-{options.Index}",
        EmulatorKind.Nox => $@"Global\sxs-macro-nox-{options.Index}",
        _ => @"Global\sxs-macro-ld",
    };

    /// <summary>
    /// 잠금을 잡는다. 다른 프로그램(또는 이 프로그램의 다른 곳)이 쓰고 있으면 null.
    /// 돌려받은 것을 Dispose 하면 풀린다 — 어느 스레드에서 해도 된다.
    /// </summary>
    public static IDisposable? TryTake(EmulatorOptions options) => Holder.Take(Name(options));

    /// <summary>저장 화면 재생(시험)의 잠금 이름. 에뮬레이터 잠금과 따로라서, 진짜 매크로가 도는 중에도 재생은 돌릴 수 있다.</summary>
    public const string ReplayName = @"Global\sxs-macro-replay";

    /// <summary>재생 잠금을 잡는다. 다른 재생이 돌고 있으면 null.</summary>
    public static IDisposable? TryTakeReplay() => Holder.Take(ReplayName);

    /// <summary>
    /// 뮤텍스는 잡은 스레드만 풀 수 있다. await 를 지나면 스레드가 바뀌므로, 잡고 푸는 일만 하는 스레드를 따로 둔다.
    /// 배경 스레드라서 프로그램이 그냥 꺼져도 잠금은 풀린다.
    /// </summary>
    private sealed class Holder : IDisposable
    {
        private readonly ManualResetEventSlim _decided = new();
        private readonly ManualResetEventSlim _release = new();
        private readonly Thread _thread;
        private bool _got;
        private int _disposed;

        private Holder(string name)
        {
            _thread = new Thread(() => Hold(name)) { IsBackground = true, Name = "sxs-emulator-lock" };
            _thread.Start();
            _decided.Wait();
        }

        public static Holder? Take(string name)
        {
            var holder = new Holder(name);
            if (holder._got) return holder;
            holder.Dispose();
            return null;
        }

        private void Hold(string name)
        {
            Mutex? mutex = null;
            try
            {
                mutex = new Mutex(false, name);
                try
                {
                    _got = mutex.WaitOne(0);
                }
                catch (AbandonedMutexException)
                {
                    _got = true;        // 잡고 있던 프로그램이 죽은 것 — 이제 내 것
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException or IOException)
            {
                _got = false;           // 권한이 다른 프로그램이 쥐고 있다 = 쓰는 중
            }
            _decided.Set();
            if (_got)
            {
                _release.Wait();
                mutex!.ReleaseMutex();
            }
            mutex?.Dispose();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _release.Set();
            _thread.Join();
            _release.Dispose();
            _decided.Dispose();
        }
    }
}
