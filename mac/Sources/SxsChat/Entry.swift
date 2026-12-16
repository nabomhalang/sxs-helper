import AppKit
import SwiftUI

/// 들어오는 곳: `--version` · `--render <폴더>` (창을 그림으로) · `--serve-chat` · `--serve-ocr` (도우미 앱의 일꾼) · 그 밖엔 앱.
@main
@MainActor
enum Entry {
    static func main() {
        let args = CommandLine.arguments
        if args.contains("--version") {
            print("SxsChat \(AppInfo.version)")
            return
        }
        if args.contains("--bench") {
            exit(Bench.run())
        }
        if let i = args.firstIndex(of: "--render"), i + 1 < args.count {
            exit(Renderer.run(outputDir: args[i + 1]))
        }
        // 도우미 앱(C#)이 띄우는 일꾼: 엔터로 보내기 · 글자 읽기
        if args.contains("--serve-chat") { ChatServer.run() }
        if args.contains("--serve-ocr") { OcrServer.run() }
        if let i = args.firstIndex(of: "--ocr"), i + 1 < args.count {
            exit(OcrServer.once(path: args[i + 1]))
        }
        if args.contains("--ocr-selftest") { exit(OcrServer.selftest()) }
        SxsChatApp.main()
    }
}

enum AppInfo {
    static var version: String {
        (Bundle.main.object(forInfoDictionaryKey: "SxsChatVersion") as? String)
            ?? (Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String)
            ?? "dev"
    }
}

struct SxsChatApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate
    @StateObject private var model = ChatModel.live()

    var body: some Scene {
        Window("소드 x 스태프 채팅", id: "main") {
            ChatWindow(model: model)
        }
        .defaultSize(width: 540, height: 760)
        .windowResizability(.contentMinSize)

        MenuBarExtra {
            MenuContent(model: model)
        } label: {
            Image(systemName: model.settings.enterSend ? "bubble.left.fill" : "bubble.left")
        }
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate {
    /// 창을 닫아도 엔터로 보내기는 계속 (메뉴 막대에서 다시 열기 · 끝내기).
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }
}

struct MenuContent: View {
    @ObservedObject var model: ChatModel
    @Environment(\.openWindow) private var openWindow

    var body: some View {
        Toggle("엔터로 보내기", isOn: Binding(get: { model.settings.enterSend }, set: { model.setEnterSend($0) }))
        Text(model.recentLine)
        Divider()
        Button("창 열기") {
            NSApp.activate(ignoringOtherApps: true)
            openWindow(id: "main")
        }
        Button("끝내기") { NSApp.terminate(nil) }
            .keyboardShortcut("q")
    }
}
