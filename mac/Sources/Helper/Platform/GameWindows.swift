import AppKit
import ApplicationServices
import CoreGraphics
import SxsChatCore

/// 화면에 떠 있는 창 하나 (좌표는 포인트 · 주 화면 왼쪽 위가 0,0).
struct WindowInfo {
    let id: CGWindowID
    let pid: pid_t
    let owner: String
    let bounds: CGRect
    let layer: Int
}

/// 게임 창 찾기: 창 목록(CGWindowList) · 그 안의 게임을 그리는 곳(손쉬운 사용 요소).
enum GameWindows {
    static func onScreen() -> [WindowInfo] {
        guard let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else { return [] }
        return list.compactMap { item in
            guard let number = item[kCGWindowNumber as String] as? NSNumber,
                  let pid = item[kCGWindowOwnerPID as String] as? NSNumber,
                  let boundsDict = item[kCGWindowBounds as String] as? NSDictionary,
                  let bounds = CGRect(dictionaryRepresentation: boundsDict as CFDictionary) else { return nil }
            let alpha = (item[kCGWindowAlpha as String] as? NSNumber)?.doubleValue ?? 1
            guard alpha > 0.01 else { return nil }
            return WindowInfo(
                id: CGWindowID(number.uint32Value), pid: pid.int32Value,
                owner: item[kCGWindowOwnerName as String] as? String ?? "",
                bounds: bounds, layer: (item[kCGWindowLayer as String] as? NSNumber)?.intValue ?? 0)
        }
    }

    /// 그 자리 맨 앞의 보통 창 (이 앱 창은 건너뜀).
    static func under(_ point: CGPoint, excluding pid: pid_t) -> WindowInfo? {
        onScreen().first { $0.layer == 0 && $0.pid != pid && $0.bounds.contains(point) }
    }

    /// 그 자리를 그 앱의 떠 있는 창(보통 창보다 위)이 가리고 있나.
    static func covered(_ point: CGPoint, by pid: pid_t) -> Bool {
        onScreen().contains { $0.pid == pid && $0.layer > 0 && $0.bounds.contains(point) }
    }

    /// 그 앱의 가장 큰 보통 창.
    static func largest(of pid: pid_t) -> WindowInfo? {
        onScreen()
            .filter { $0.pid == pid && $0.layer == 0 && $0.bounds.width >= CGFloat(SendGate.minScreen) && $0.bounds.height >= CGFloat(SendGate.minScreen) }
            .max { area($0.bounds) < area($1.bounds) }
    }

    /// 창 안의 게임을 그리는 곳: 창과 크기가 다른 가장 큰 손쉬운 사용 요소 (제목 줄 아래 내용) →
    /// 그 안에 70% 넘게 차지하는 요소가 있으면 그리로 내려간다 (옆 단추 줄을 뺀 게임 그림).
    /// 손쉬운 사용 권한이 없거나 요소가 없으면 nil (창 전체를 쓴다).
    static func host(pid: pid_t, window: CGRect) -> CGRect? {
        host(pid: pid, window: window, trace: nil)
    }

    static func host(pid: pid_t, window: CGRect, trace: ((String) -> Void)?) -> CGRect? {
        guard AXIsProcessTrusted() else { return nil }
        let app = AXUIElementCreateApplication(pid)
        AXUIElementSetMessagingTimeout(app, 0.3)
        guard let windows: [AXUIElement] = attribute(app, kAXWindowsAttribute),
              let axWindow = windows.first(where: { frame($0).map { close($0, window) } ?? false }) else {
            trace?("ax 창 못 찾음")
            return nil
        }
        var best: (rect: CGRect, element: AXUIElement)?
        var queue: [(AXUIElement, Int)] = [(axWindow, 0)]
        var visited = 0
        while !queue.isEmpty && visited < 400 {
            let (element, depth) = queue.removeFirst()
            visited += 1
            guard depth < 6, let children: [AXUIElement] = attribute(element, kAXChildrenAttribute) else { continue }
            for child in children {
                guard let rect = frame(child) else { continue }
                if depth < 3 { trace?(String(repeating: "  ", count: depth + 1) + "\(role(child)) \(describe(rect))") }
                if inside(rect, window), rect.width >= 120, rect.height >= 120, !close(rect, window),
                   best.map({ area(rect) > area($0.rect) }) ?? true {
                    best = (rect, child)
                }
                queue.append((child, depth + 1))
            }
        }
        guard var current = best else { return nil }
        for _ in 0..<8 {
            guard let children: [AXUIElement] = attribute(current.element, kAXChildrenAttribute) else { break }
            let candidates = children.compactMap { child in frame(child).map { (rect: $0, element: child) } }
                .filter { inside($0.rect, current.rect) && area($0.rect) >= 0.7 * area(current.rect) }
            guard let next = candidates.max(by: { area($0.rect) < area($1.rect) }) else { break }
            current = next
        }
        return current.rect
    }

    static func area(_ r: CGRect) -> CGFloat { r.width * r.height }

    static func describe(_ r: CGRect) -> String { "\(Int(r.minX)),\(Int(r.minY)) \(Int(r.width))x\(Int(r.height))" }

    private static func close(_ a: CGRect, _ b: CGRect) -> Bool {
        abs(a.minX - b.minX) <= 2 && abs(a.minY - b.minY) <= 2 && abs(a.width - b.width) <= 2 && abs(a.height - b.height) <= 2
    }

    private static func inside(_ inner: CGRect, _ outer: CGRect) -> Bool { outer.insetBy(dx: -2, dy: -2).contains(inner) }

    private static func attribute<T>(_ element: AXUIElement, _ name: String) -> T? {
        var value: CFTypeRef?
        guard AXUIElementCopyAttributeValue(element, name as CFString, &value) == .success else { return nil }
        return value as? T
    }

    private static func role(_ element: AXUIElement) -> String {
        let role: String? = attribute(element, kAXRoleAttribute)
        return role ?? "?"
    }

    private static func frame(_ element: AXUIElement) -> CGRect? {
        var positionRef: CFTypeRef?
        var sizeRef: CFTypeRef?
        guard AXUIElementCopyAttributeValue(element, kAXPositionAttribute as CFString, &positionRef) == .success,
              AXUIElementCopyAttributeValue(element, kAXSizeAttribute as CFString, &sizeRef) == .success,
              let positionRef, let sizeRef,
              CFGetTypeID(positionRef) == AXValueGetTypeID(), CFGetTypeID(sizeRef) == AXValueGetTypeID() else { return nil }
        var point = CGPoint.zero
        var size = CGSize.zero
        guard AXValueGetValue(positionRef as! AXValue, .cgPoint, &point),
              AXValueGetValue(sizeRef as! AXValue, .cgSize, &size) else { return nil }
        return CGRect(origin: point, size: size)
    }
}

/// 앱을 가리키는 열쇠 (번들 id · 없으면 이름).
enum AppKey {
    static func of(_ app: NSRunningApplication) -> String {
        app.bundleIdentifier ?? "name:\(app.localizedName ?? "?")"
    }
}
