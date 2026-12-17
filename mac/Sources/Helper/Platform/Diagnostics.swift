import AppKit
import SxsChatCore

/// 「진단 정보 복사」: 권한 · 설정 · 게임 창 · 게임을 그리는 곳 · 띠 뺀 게임 화면 · 판단(누르지 않음).
/// 창 제목 · 글자 · 그림은 넣지 않는다 (앱 이름 · 크기 · 숫자만).
enum Diagnostics {
    static func text(settings: ChatSettings, settingsPath: String) async -> String {
        var lines: [String] = []
        let os = ProcessInfo.processInfo.operatingSystemVersionString
        lines.append("sxs-mac-helper \(AppInfo.version) · macOS \(os)")
        lines.append("권한 손쉬운사용=\(Permissions.accessibility ? "허용" : "없음") 화면기록=\(Permissions.screen ? "허용" : "없음")")
        lines.append("설정 \(settingsPath) 엔터=\(settings.enterSend ? "켬" : "끔") 한글입력칸=\(settings.koreanBar ? "켬" : "끔")")
        for (key, spot) in settings.spots.sorted(by: { $0.key < $1.key }) {
            lines.append(String(format: "자리 %@ v%d %dx%d @%.3f,%.3f %@ (%@)", key, spot.version, spot.width, spot.height, spot.x, spot.y,
                                GameArea.aspectLabel(spot.aspect), spot.app))
        }
        let windows = GameWindows.onScreen().filter { $0.layer == 0 && $0.pid != getpid() }
        var shown = 0
        for window in windows {
            let app = NSRunningApplication(processIdentifier: window.pid)
            let key = app.map(AppKey.of) ?? "?"
            let spot = settings.spots[key]
            guard spot != nil || GameApps.looksLikeGame(name: app?.localizedName ?? window.owner, bundle: app?.bundleIdentifier) else { continue }
            shown += 1
            lines.append("창 \(window.owner) [\(key)] pid \(window.pid) id \(window.id) \(GameWindows.describe(window.bounds))" + (spot != nil ? " · 자리 있음" : ""))
            var trace: [String] = []
            let image: RGBImage
            do {
                image = try await Capture.window(window)
            } catch {
                lines.append("  찍지 못함 (\(error))")
                if let host = GameWindows.host(pid: window.pid, window: window.bounds, trace: { trace.append($0) }) {
                    lines.append(contentsOf: trace.map { "  ax" + $0 })
                    lines.append("  그리는 곳 \(GameWindows.describe(host))")
                }
                continue
            }
            let host = Sender.hostRect(pid: window.pid, window: window, image: image, trace: { trace.append($0) })
            lines.append(contentsOf: trace.prefix(40).map { "  ax" + $0 })
            lines.append("  찍음 \(image.width)x\(image.height) · 그리는 곳 \(host)" + (host == image.bounds ? " (창 전체)" : ""))
            if let screen = GameArea.findContent(image, in: host) {
                lines.append("  띠 뺀 게임 화면 \(screen) (\(GameArea.aspectLabel(screen.aspect)))")
            } else {
                lines.append("  띠 뺀 게임 화면 못 찾음 (너무 어두움)")
            }
            if let spot {
                let check = SendGate.check(spot, image: image, host: host)
                lines.append(String(format: "  판단 %@ 차이 %.1f 자리 %d,%d — 누르지 않음", check.verdict.rawValue, check.diff, check.x, check.y))
            }
        }
        if shown == 0 {
            let owners = Array(Set(windows.map(\.owner))).sorted().prefix(12)
            lines.append("게임 창 없음 · 떠 있는 앱: \(owners.joined(separator: ", "))")
        }
        return lines.joined(separator: "\n")
    }
}
