using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sxs.App.Updates;
using Sxs.Core;
using Sxs.Core.Updates;

namespace Sxs.App;

/// <summary>
/// 창을 띄우지 않고 하는 일 (점검 · 시험용).
///   --version                      버전
///   --info                         버전 · 설치 여부 · 설정 폴더
///   --check-update                 새 버전이 있는지만 확인
///   --self-update                  새 버전이 있으면 받아서 바꿔 끼움 (다시 켜지는 않음)
///   --render 그림.png [--state 상태] [--scale 2]   창을 그림으로 뽑음 (화면에는 안 뜸)
/// 결과는 표준 출력에, --out 파일 을 주면 그 파일에도 적는다.
/// </summary>
internal static class Headless
{
    private static string? _outFile;

    public static bool TryRun(string[] args, out int code)
    {
        code = 0;
        if (args.Length == 0 || !args[0].StartsWith("--")) return false;
        _outFile = Value(args, "--out");
        try
        {
            switch (args[0])
            {
                case "--version": Say(AppInfo.Version); return true;
                case "--info": Info(); return true;
                case "--check-update": code = Update(apply: false).GetAwaiter().GetResult(); return true;
                case "--self-update": code = Update(apply: true).GetAwaiter().GetResult(); return true;
                case "--render": code = Render(args); return true;
                default: return false;
            }
        }
        catch (Exception e)
        {
            Say("error " + e.GetType().Name + ": " + e.Message);
            code = 1;
            return true;
        }
    }

    private static void Info()
    {
        var updater = Program.CreateUpdater();
        Say("version " + AppInfo.Version);
        Say("installed " + (updater.CanUpdate ? updater.CurrentVersion : "no"));
        Say("portable " + (updater is VelopackUpdater { IsPortable: true } ? "yes" : "no"));
        Say("data " + AppPaths.DataRoot);
        Say("settings " + (File.Exists(AppPaths.SettingsFile) ? "exists" : "none"));
    }

    private static async Task<int> Update(bool apply)
    {
        var updater = Program.CreateUpdater();
        if (!updater.CanUpdate) { Say("unavailable (not installed)"); return 2; }

        var offer = await updater.CheckAsync(CancellationToken.None);
        if (updater is VelopackUpdater checkedBy) Say("source " + checkedBy.Source);
        if (offer is null) { Say("up-to-date " + updater.CurrentVersion); return 0; }
        Say($"offer {updater.CurrentVersion} -> {offer.Version} ({offer.DownloadBytes} bytes)");
        foreach (var line in ReleaseNotes.ToLines(offer.Notes)) Say("note " + line);
        if (!apply) return 0;

        var last = -1;
        await updater.DownloadAsync(p => { if (p / 25 != last) { last = p / 25; Say($"download {p}%"); } }, CancellationToken.None);
        Say("downloaded");
        ((VelopackUpdater)updater).ApplyAfterExit();
        Say("applying after exit");
        return 0;
    }

    /// <summary>창을 화면에 띄우지 않고 그림으로 뽑는다. 상태: start · dev · uptodate · checkfailed · offer · downloading · waiting · applying · failed · updated</summary>
    private static int Render(string[] args)
    {
        var path = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;
        if (path is null) { Say("usage: --render <png> [--state offer] [--scale 2]"); return 2; }
        var state = Value(args, "--state") ?? "start";
        var scale = double.TryParse(Value(args, "--scale"), out var s) && s is >= 1 and <= 4 ? s : 1;

        // 그림만 뽑는 것이니 진짜 설정 파일은 건드리지 않는다
        var temp = Path.Combine(Path.GetTempPath(), "sxs-render-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(temp, "settings.json"));
        var settings = new AppSettings { LastRunVersion = state == "updated" ? "0.0.0" : "0.0.1", CheckUpdatesOnStart = state != "dev" };

        Program.CreateApp();
        var flow = new UpdateFlow(new DemoUpdater(state)) { IsBusy = () => state == "waiting" };
        var window = new MainWindow(store, settings, flow, animate: false);

        if (state != "start" && state != "updated")
        {
            _ = flow.CheckAsync(manual: true);          // 가짜라 바로 끝난다
            if (state is "downloading" or "waiting" or "applying" or "failed") _ = flow.AcceptAsync();
        }

        var root = (FrameworkElement)window.Content;
        // 창 높이는 내용에 맞춰진다 (SizeToContent) → 너비만 주고 높이는 재어서 쓴다
        root.Measure(new Size(window.Width, double.PositiveInfinity));
        var size = new Size(window.Width, Math.Ceiling(root.DesiredSize.Height));
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();

        var bitmap = new RenderTargetBitmap((int)(size.Width * scale), (int)(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using (var file = File.Create(path)) encoder.Save(file);

        try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch (IOException) { }
        Say($"rendered {state} {bitmap.PixelWidth}x{bitmap.PixelHeight} font={FontOf(window)}");
        return 0;
    }

    /// <summary>굵은 글씨가 실제로 어느 글꼴 파일에서 나오는지 (같이 든 Pretendard 가 쓰였는지 확인용).</summary>
    private static string FontOf(Window window)
    {
        var face = new Typeface(window.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        return face.TryGetGlyphTypeface(out var glyph) ? Path.GetFileName(glyph.FontUri.LocalPath) : "?";
    }

    private static string? Value(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static void Say(string line)
    {
        if (_outFile is not null) File.AppendAllText(_outFile, line + Environment.NewLine);
        try
        {
            // 창 프로그램이라 콘솔이 없다. 명령 창에서 켰으면 그 창에 붙어서 적는다
            if (!_attached) { _attached = true; AttachConsole(-1); }
            Console.Out.WriteLine(line);
            Console.Out.Flush();
        }
        catch (IOException) { }
    }

    private static bool _attached;

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);
}
