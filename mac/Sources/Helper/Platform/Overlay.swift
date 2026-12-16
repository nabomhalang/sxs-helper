import AppKit
import SwiftUI

/// 지정한 게임 화면에 파란 테두리 · 발송 버튼 자리에 점을 잠깐 띄운다 (마우스는 그대로 지나감).
@MainActor
enum Overlay {
    private static var panel: NSPanel?

    /// screen · dot 은 화면 포인트 (주 화면 왼쪽 위가 0,0).
    static func flash(screen: CGRect, dot: CGPoint) {
        panel?.orderOut(nil)
        guard let primary = NSScreen.screens.first else { return }
        let frame = NSRect(x: screen.minX, y: primary.frame.height - screen.maxY, width: screen.width, height: screen.height)
        let panel = NSPanel(contentRect: frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.level = .screenSaver
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.ignoresMouseEvents = true
        panel.isReleasedWhenClosed = false
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        panel.contentView = NSHostingView(rootView: OverlayView(dot: CGPoint(x: dot.x - screen.minX, y: dot.y - screen.minY)))
        panel.alphaValue = 0
        panel.orderFrontRegardless()
        NSAnimationContext.runAnimationGroup { context in
            context.duration = 0.15
            panel.animator().alphaValue = 1
        }
        self.panel = panel
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.8) {
            NSAnimationContext.runAnimationGroup({ context in
                context.duration = 0.3
                panel.animator().alphaValue = 0
            }, completionHandler: {
                panel.orderOut(nil)
            })
        }
    }
}

private struct OverlayView: View {
    let dot: CGPoint
    private let blue = Color(red: 0.04, green: 0.52, blue: 1)

    var body: some View {
        ZStack {
            RoundedRectangle(cornerRadius: 6).strokeBorder(blue, lineWidth: 3)
            Circle().fill(blue)
                .overlay(Circle().stroke(.white, lineWidth: 2))
                .frame(width: 14, height: 14)
                .position(dot)
        }
    }
}
