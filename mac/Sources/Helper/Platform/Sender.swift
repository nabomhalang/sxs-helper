import AppKit
import SxsChatCore

/// 엔터 한 번: 게임 창을 찍고 판단해서 그럴 때만 누른다.
enum Sender {
    static func send(pid: pid_t, spot: SendSpot) async -> SendCheck {
        guard Permissions.accessibility else { return SendCheck(.noPermission) }
        guard await frontmost() == pid else { return SendCheck(.notFront) }
        guard let window = GameWindows.largest(of: pid) else { return SendCheck(.noScreen) }
        let image: RGBImage
        do {
            image = try await Capture.window(window)
        } catch CaptureError.noPermission {
            return SendCheck(.noPermission)
        } catch {
            return SendCheck(.error)
        }
        let check = SendGate.check(spot, image: image, host: hostRect(pid: pid, window: window, image: image))
        guard check.verdict == .press else { return check }
        // 찍는 동안 다른 창으로 갔으면 안 누른다
        guard await frontmost() == pid else { return SendCheck(.notFront, diff: check.diff) }
        // 게임 창만 찍어서 보므로, 그 위에 우리 작은 창이 떠 있어도 그림에는 안 보인다 → 자리를 따로 본다
        let point = globalPoint(window, image, check.x, check.y)
        guard !GameWindows.covered(point, by: getppid()) else { return SendCheck(.covered, diff: check.diff) }
        Clicker.click(at: point)
        return check
    }

    @MainActor
    static func frontmostPid() -> pid_t? { NSWorkspace.shared.frontmostApplication?.processIdentifier }

    static func frontmost() async -> pid_t? { await MainActor.run { frontmostPid() } }

    /// 게임을 그리는 곳 (그림 픽셀). 못 찾으면 창 전체.
    static func hostRect(pid: pid_t, window: WindowInfo, image: RGBImage, trace: ((String) -> Void)? = nil) -> PixelRect {
        guard let host = GameWindows.host(pid: pid, window: window.bounds, trace: trace) else { return image.bounds }
        let sx = Double(image.width) / window.bounds.width, sy = Double(image.height) / window.bounds.height
        let rect = PixelRect(
            x: Int(((host.minX - window.bounds.minX) * sx).rounded()), y: Int(((host.minY - window.bounds.minY) * sy).rounded()),
            width: Int((host.width * sx).rounded()), height: Int((host.height * sy).rounded()))
        return rect.intersection(image.bounds) ?? image.bounds
    }

    /// 그림 픽셀 → 화면 포인트.
    static func globalPoint(_ window: WindowInfo, _ image: RGBImage, _ x: Int, _ y: Int) -> CGPoint {
        CGPoint(
            x: window.bounds.minX + (Double(x) + 0.5) * window.bounds.width / Double(image.width),
            y: window.bounds.minY + (Double(y) + 0.5) * window.bounds.height / Double(image.height))
    }

    static func globalRect(_ window: WindowInfo, _ image: RGBImage, _ rect: PixelRect) -> CGRect {
        let sx = window.bounds.width / Double(image.width), sy = window.bounds.height / Double(image.height)
        return CGRect(x: window.bounds.minX + Double(rect.x) * sx, y: window.bounds.minY + Double(rect.y) * sy,
                      width: Double(rect.width) * sx, height: Double(rect.height) * sy)
    }
}

/// 발송 버튼 자리 지정 결과.
enum PickResult {
    case ok(key: String, spot: SendSpot, screen: CGRect, cursor: CGPoint)
    case fail(String)
}

/// 지금 마우스 자리를 발송 버튼으로 지정한다.
enum Picker {
    static func pickAtCursor() async -> PickResult {
        guard Permissions.screen else { return .fail("화면 기록을 먼저 허용해 주세요") }
        guard let cursor = CGEvent(source: nil)?.location else { return .fail("마우스 자리를 못 읽었어요 · 다시 해 주세요") }
        guard let window = GameWindows.under(cursor, excluding: getpid()) else { return .fail("마우스가 게임 창 위에 없었어요 · 다시 해 주세요") }
        guard let app = NSRunningApplication(processIdentifier: window.pid) else { return .fail("그 창의 앱을 못 찾았어요 · 다시 해 주세요") }
        if app.bundleIdentifier?.hasPrefix("com.apple.") == true { return .fail("게임 창이 아니에요 · 게임 창 위에 올려 주세요") }
        let image: RGBImage
        do {
            image = try await Capture.window(window)
        } catch CaptureError.noPermission {
            return .fail("화면 기록을 먼저 허용해 주세요")
        } catch {
            return .fail("게임 창을 찍지 못했어요 · 다시 해 주세요")
        }
        let host = Sender.hostRect(pid: window.pid, window: window, image: image)
        guard let screen = GameArea.findContent(image, in: host) else { return .fail("게임 화면이 너무 어두워요 · 채팅창을 연 채로 다시 해 주세요") }
        let px = Int(((cursor.x - window.bounds.minX) * Double(image.width) / window.bounds.width).rounded(.down))
        let py = Int(((cursor.y - window.bounds.minY) * Double(image.height) / window.bounds.height).rounded(.down))
        guard screen.contains(px, py) else { return .fail("마우스가 게임 화면 밖에 있었어요 · 다시 해 주세요") }
        let name = app.localizedName ?? window.owner
        guard let spot = SendGate.spot(cursorX: px, cursorY: py, screen: screen, image: image, app: name) else {
            return .fail("게임 화면이 너무 작아요 · 창을 키우고 다시 해 주세요")
        }
        return .ok(key: AppKey.of(app), spot: spot, screen: Sender.globalRect(window, image, screen), cursor: cursor)
    }
}
