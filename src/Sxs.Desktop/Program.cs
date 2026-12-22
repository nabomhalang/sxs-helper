using Avalonia;
using Avalonia.Platform;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Sxs.Core;
using Sxs.Core.Gather;
using Sxs.Core.Homework;
using Sxs.Core.Licensing;
using Sxs.Core.Mac;
using Sxs.Core.Maps;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Updates;

namespace Sxs.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // 창 스레드 밖(매크로 · 타이머 스레드)에서 난 오류도 꺼지기 전에 crash.log 에 남긴다 — 무엇이 앱을 껐는지 알 수 있게
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception x) CrashLog.Write(x); };
        if (Headless.TryRun(args, out int code)) return code;

        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = false })
            .StartWithClassicDesktopLifetime(args, desktop =>
            {
                desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
                desktop.Startup += (_, _) => Open(desktop);
            });
    }

    private static void Open(IClassicDesktopStyleApplicationLifetime desktop)
    {
        // 창을 쓰다가 뜻밖의 오류가 나도 꺼지지 않게 한다
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            CrashLog.Write(e.Exception);
            e.Handled = true;
        };
        MacroLog.Trim();
        MacAppSwap.Sweep(AppInfo.BundlePath, DateTime.UtcNow);
        var store = new SettingsStore(AppPaths.SettingsFile);
        // 숙제 대신 사기 · 자동 채집은 여기서만 진짜 길을 넘긴다 (창 없는 시험 · 그림은 가짜만 — 진짜 에뮬레이터 · 장부에 못 닿게)
        var host = new MacroHost(homework: HomeworkSession.RunAsync, gather: GatherSession.RunAsync, trip: GatherTrip.RunAsync) { OnLine = MacroLog.Append };
        var flow = new UpdateFlow(new ReleaseUpdater(exit: () => Dispatcher.UIThread.Post(() => desktop.Shutdown()))) { IsBusy = () => host.Running };
        var people = new PeopleStore(AppPaths.PeopleDir);
        // 채팅: 맥 일꾼 (엔터 보기는 「엔터로 보내기」 를 켜고 손쉬운 사용을 허용했을 때만)
        // 채팅 일꾼은 키가 풀린 뒤에 켠다 (창이 Wake 를 부른다)
        var chat = new MacChat(AppInfo.HelperFile, start: false);
        // 사용 키: 받은 키가 있어야 창의 메뉴가 열린다 (업데이트는 키 없이도 된다)
        var gate = KeyRuntime.Create(AppInfo.Version, "mac");
        var window = new MainWindow(store, store.Load(), flow, host, GameFiles.Load(AppInfo.DataDir), people, animate: true, chat: chat,
            gather: new GatherSource(new GatherStore(AppPaths.GatherDir, new GatherWeb())), gate: gate);
        desktop.Exit += (_, _) =>
        {
            chat.Dispose();
            (Macros.Ocr as IDisposable)?.Dispose();
        };
        desktop.MainWindow = window;
        if (Application.Current?.TryGetFeature<IActivatableLifetime>() is { } dock)
            dock.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) window.Reopen(); };
    }
}
