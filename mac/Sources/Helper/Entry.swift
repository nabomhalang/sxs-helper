import AppKit

/// 맥 일꾼: 도우미 앱(C# · src/Sxs.Desktop)이 띄우는 창 없는 프로그램.
///   `--serve-chat` 엔터로 채팅 보내기 · `--serve-ocr` 글자 읽기 (둘 다 한 줄에 json 하나)
///   `--version` · `--bench` (판단 시간) · `--ocr <png>` · `--ocr-selftest` (한국어를 읽나)
@main
@MainActor
enum Entry {
    static func main() {
        let args = CommandLine.arguments
        if args.contains("--serve-chat") { ChatServer.run() }
        if args.contains("--serve-ocr") { OcrServer.run() }
        if let i = args.firstIndex(of: "--ocr"), i + 1 < args.count {
            exit(OcrServer.once(path: args[i + 1]))
        }
        if args.contains("--ocr-selftest") { exit(OcrServer.selftest()) }
        if args.contains("--bench") { exit(Bench.run()) }
        print("sxs-mac-helper \(AppInfo.version)")
    }
}

enum AppInfo {
    /// 앱 묶음의 버전 (일꾼은 묶음 안 Contents/MacOS 에 있어서 Info.plist 를 같이 본다).
    static var version: String {
        (Bundle.main.object(forInfoDictionaryKey: "SxsVersion") as? String)
            ?? (Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String)
            ?? "dev"
    }
}
