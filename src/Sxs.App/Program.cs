using System.IO;
using System.Windows;
using System.Windows.Media;
using Sxs.App.Updates;
using Sxs.Core;
using Sxs.Core.Gather;
using Sxs.Core.Homework;
using Sxs.Core.Licensing;
using Sxs.Core.Maps;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Updates;
using Sxs.Windows.Chat;
using Velopack;

namespace Sxs.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Velopack 이 설치 · 업데이트 · 제거 때 앱을 잠깐 켜서 일을 시킨다. 다른 무엇보다 먼저 불러야 한다
        var restarted = false;      // 업데이트를 바꿔 끼운 뒤 Velopack 이 다시 켠 것인가
        VelopackApp.Build().OnRestarted(_ => restarted = true).Run();
        // 창 스레드 밖(매크로 · 타이머 스레드)에서 난 오류도 꺼지기 전에 crash.log 에 남긴다 — 무엇이 앱을 껐는지 알 수 있게
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception x) CrashLog.Write(x); };

        // 앱이 띄우는 adb 서버는 앱보다 오래 산다 → 앱 폴더를 이어받지 않게 먼저 나와 선다
        AppFolder.StepOut();

        if (Headless.TryRun(args, out var code)) return code;

        var store = new SettingsStore(AppPaths.SettingsFile);
        var app = CreateApp();
        // 창을 쓰다가 뜻밖의 오류가 나도 꺼지지 않게 한다 — 꺼지면 고친 버전을 받을 길(업데이트)도 같이 끊긴다
        app.DispatcherUnhandledException += (_, e) =>
        {
            CrashLog.Write(e.Exception);
            e.Handled = true;
        };

        MacroLog.Trim();
        SweepOldMap();
        // 숙제 대신 사기 · 자동 채집은 여기서만 진짜 길을 넘긴다 (창 없는 시험 · 그림은 가짜만 — 진짜 에뮬레이터 · 장부에 못 닿게)
        var host = new MacroHost(homework: HomeworkSession.RunAsync, gather: GatherSession.RunAsync, trip: GatherTrip.RunAsync) { OnLine = MacroLog.Append };
        var flow = new UpdateFlow(CreateUpdater()) { IsBusy = () => host.Running };
        var people = new PeopleStore(AppPaths.PeopleDir);
        // 채팅 화면: 입력기 스위치 · 엔터로 보내기 (키보드 훅은 「엔터로 보내기」 를 켰을 때만 건다)
        using var chat = new WindowsChat();
        // 사용 키: 받은 키가 있어야 창의 메뉴가 열린다 (업데이트는 키 없이도 된다)
        var gate = KeyRuntime.Create(AppInfo.Version, "win");
        var window = new MainWindow(store, store.Load(), flow, host, GameFiles.Load(), people, animate: true, bringToFront: restarted, chat: chat,
            gather: new GatherSource(new GatherStore(AppPaths.GatherDir, new GatherWeb())), gate: gate);
        return app.Run(window);
    }

    /// <summary>시험판 4 가 지도 사이트를 통째로 띄울 때 쓰던 웹 자료 폴더(쿠키 · 캐시). 이제 안 쓰므로 치운다.</summary>
    private static void SweepOldMap() => Task.Run(() =>
    {
        var old = Path.Combine(AppPaths.DataRoot, "webview");
        try { if (Directory.Exists(old)) Directory.Delete(old, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    });

    internal static IUpdater CreateUpdater()
    {
        try { return new VelopackUpdater(); }
        catch (Exception) { return new NoUpdater(); }
    }

    /// <summary>창을 띄울 바탕 (꾸밈 값 · 글꼴). 화면을 그림으로 뽑을 때도 같은 것을 쓴다.</summary>
    internal static Application CreateApp()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        // 글꼴: 실행 파일 안에 같이 든 Pretendard. 못 읽으면 윈도우 글꼴로 열린다
        app.Resources["UiFont"] = new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Pretendard, Malgun Gothic, Segoe UI");
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/SxsHelper;component/Theme.xaml", UriKind.Relative),
        });
        return app;
    }
}
