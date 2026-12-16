import CoreGraphics
import Foundation

/// 그 자리를 왼쪽 단추로 한 번 누르고 마우스를 원래 자리로 돌려 놓는다 (손쉬운 사용 권한 필요).
enum Clicker {
    static func click(at point: CGPoint) {
        let source = CGEventSource(stateID: .hidSystemState)
        let old = CGEvent(source: nil)?.location ?? point
        post(.mouseMoved, point, source)
        Thread.sleep(forTimeInterval: 0.025)
        post(.leftMouseDown, point, source)
        Thread.sleep(forTimeInterval: 0.05)
        post(.leftMouseUp, point, source)
        Thread.sleep(forTimeInterval: 0.06)
        CGWarpMouseCursorPosition(old)
        CGAssociateMouseAndMouseCursorPosition(1)
    }

    private static func post(_ type: CGEventType, _ point: CGPoint, _ source: CGEventSource?) {
        guard let event = CGEvent(mouseEventSource: source, mouseType: type, mouseCursorPosition: point, mouseButton: .left) else { return }
        if type != .mouseMoved { event.setIntegerValueField(.mouseEventClickState, value: 1) }
        event.post(tap: .cghidEventTap)
    }
}
