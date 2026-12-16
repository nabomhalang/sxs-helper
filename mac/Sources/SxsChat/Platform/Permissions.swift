import AppKit
import ApplicationServices
import CoreGraphics

/// 손쉬운 사용 (엔터 보기 · 누르기) · 화면 기록 (발송 버튼 자리 그림 비교).
enum Permissions {
    enum Pane: String {
        case accessibility = "Privacy_Accessibility"
        case screen = "Privacy_ScreenCapture"
    }

    static var accessibility: Bool { AXIsProcessTrusted() }
    static var screen: Bool { CGPreflightScreenCaptureAccess() }

    /// 목록에 이 앱을 올리고(처음엔 시스템이 묻는 창) 설정의 그 칸을 연다.
    static func requestAccessibility() {
        let options = [kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary
        _ = AXIsProcessTrustedWithOptions(options)
        open(.accessibility)
    }

    static func requestScreen() {
        _ = CGRequestScreenCaptureAccess()
        open(.screen)
    }

    static func open(_ pane: Pane) {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?\(pane.rawValue)") {
            NSWorkspace.shared.open(url)
        }
    }

    /// 권한은 앱을 다시 열어야 적용되는 일이 많다 → 새로 띄우고 이건 끝낸다.
    @MainActor
    static func relaunch() {
        let config = NSWorkspace.OpenConfiguration()
        config.createsNewApplicationInstance = true
        NSWorkspace.shared.openApplication(at: Bundle.main.bundleURL, configuration: config) { _, _ in
            DispatchQueue.main.async { NSApp.terminate(nil) }
        }
    }
}
