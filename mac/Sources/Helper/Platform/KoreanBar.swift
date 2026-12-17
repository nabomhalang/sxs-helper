import AppKit
import CoreGraphics
import SxsChatCore

/// 게임 위에 뜨는 작은 한글 입력칸. 게임 앱은 맨 앞에 그대로 두고 키보드만 잠깐 가져온다 (Spotlight 처럼).
/// 여기서는 맥의 한글 입력기가 그대로 돌아서, 에뮬레이터가 한글을 못 받아도 쓸 수 있다.
@MainActor
final class KoreanBar: NSObject, NSTextFieldDelegate {
    private final class Panel: NSPanel {
        override var canBecomeKey: Bool { true }
        override var canBecomeMain: Bool { false }

        /// 메뉴가 없는 프로그램이라 ⌘A · ⌘C · ⌘V · ⌘X · ⌘Z 를 직접 넘긴다.
        override func performKeyEquivalent(with event: NSEvent) -> Bool {
            guard event.modifierFlags.intersection(.deviceIndependentFlagsMask).subtracting(.capsLock) == .command else {
                return super.performKeyEquivalent(with: event)
            }
            let action: Selector
            switch event.keyCode {
            case 0: action = #selector(NSText.selectAll(_:))
            case 6: action = Selector(("undo:"))
            case 7: action = #selector(NSText.cut(_:))
            case 8: action = #selector(NSText.copy(_:))
            case 9: action = #selector(NSText.paste(_:))
            default: return super.performKeyEquivalent(with: event)
            }
            return NSApp.sendAction(action, to: nil, from: self)
        }
    }

    private var panel: Panel?
    private let field = NSTextField()
    /// 자동으로 잡은 자리 · 쓰는 사람이 끌어서 옮긴 만큼 (다음에도 그만큼 옮겨서 띄운다).
    private var home = NSPoint.zero
    private var moved = NSPoint.zero
    var onSend: ((String) -> Void)?

    var isOpen: Bool { panel?.isVisible == true }

    /// game 은 게임 창 (화면 포인트 · 주 화면 왼쪽 위가 0,0).
    func open(over game: CGRect?, text: String) {
        let panel = self.panel ?? make()
        self.panel = panel
        field.stringValue = text
        place(panel, over: game)
        panel.makeKeyAndOrderFront(nil)
        panel.makeFirstResponder(field)
        field.currentEditor()?.selectedRange = NSRange(location: (text as NSString).length, length: 0)
    }

    func close() {
        guard let panel, panel.isVisible else { return }
        moved = NSPoint(x: panel.frame.minX - home.x, y: panel.frame.minY - home.y)
        panel.orderOut(nil)
    }

    private func place(_ panel: NSPanel, over game: CGRect?) {
        guard let primary = NSScreen.screens.first else { return }
        let top = primary.frame.height
        func flip(_ r: CGRect) -> CGRect { CGRect(x: r.minX, y: top - r.maxY, width: r.width, height: r.height) }
        let screens = NSScreen.screens.map { flip($0.visibleFrame) }
        let game = game ?? flip(primary.visibleFrame)
        let screen = screens.first { $0.contains(CGPoint(x: game.midX, y: game.midY)) } ?? flip(primary.visibleFrame)
        let size = KoreanBarPlan.size
        let origin = KoreanBarPlan.origin(game: game, screen: screen)
        home = NSPoint(x: origin.x, y: top - origin.y - size.height)
        var frame = NSRect(x: home.x + moved.x, y: home.y + moved.y, width: size.width, height: size.height)
        // 옮겨 둔 자리가 (화면이 바뀌어서) 밖이면 원래 자리로
        if !NSScreen.screens.contains(where: { $0.visibleFrame.contains(frame) }) {
            moved = .zero
            frame.origin = home
        }
        panel.setFrame(frame, display: true)
    }

    private func make() -> Panel {
        let size = KoreanBarPlan.size
        let panel = Panel(contentRect: NSRect(origin: .zero, size: size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.level = .statusBar
        panel.isFloatingPanel = true
        panel.hidesOnDeactivate = false
        panel.becomesKeyOnlyIfNeeded = false
        panel.isMovableByWindowBackground = true
        panel.isReleasedWhenClosed = false
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.animationBehavior = .none
        panel.appearance = NSAppearance(named: .darkAqua)
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        panel.title = "한글 입력칸"

        let back = NSVisualEffectView(frame: NSRect(origin: .zero, size: size))
        back.material = .hudWindow
        back.blendingMode = .behindWindow
        back.state = .active
        // 창 모양 자체를 둥글게 (그래야 그림자 · 테두리도 둥글다 — 겹만 깎으면 모서리에 네모난 금이 남는다)
        back.maskImage = Self.rounded(14)

        // 흐린 바탕만으로는 밝은 게임 위에서 글자가 묻힌다 → 어두운 판을 한 겹
        let plate = NSView(frame: back.bounds)
        plate.autoresizingMask = [.width, .height]
        plate.wantsLayer = true
        plate.layer?.cornerRadius = 14
        plate.layer?.borderWidth = 1
        plate.layer?.borderColor = NSColor(white: 1, alpha: 0.16).cgColor
        plate.layer?.backgroundColor = NSColor(white: 0.08, alpha: 0.72).cgColor
        back.addSubview(plate)

        field.isBordered = false
        field.drawsBackground = false
        field.focusRingType = .none
        field.font = .systemFont(ofSize: 16, weight: .medium)
        field.textColor = .white
        field.usesSingleLineMode = true
        field.cell?.wraps = false
        field.cell?.isScrollable = true
        field.placeholderAttributedString = NSAttributedString(string: "게임에 보낼 말", attributes: [
            .font: NSFont.systemFont(ofSize: 16, weight: .medium), .foregroundColor: NSColor(white: 1, alpha: 0.45),
        ])
        field.setAccessibilityLabel("한글 입력칸")
        field.delegate = self

        let hint = NSTextField(labelWithString: "Enter 보내기 · Esc 닫기")
        hint.font = .systemFont(ofSize: 11.5, weight: .medium)
        hint.textColor = NSColor(white: 1, alpha: 0.6)
        hint.setContentCompressionResistancePriority(.required, for: .horizontal)

        for view in [field, hint] {
            view.translatesAutoresizingMaskIntoConstraints = false
            back.addSubview(view)
        }
        NSLayoutConstraint.activate([
            field.leadingAnchor.constraint(equalTo: back.leadingAnchor, constant: 18),
            field.centerYAnchor.constraint(equalTo: back.centerYAnchor),
            field.trailingAnchor.constraint(equalTo: hint.leadingAnchor, constant: -12),
            hint.trailingAnchor.constraint(equalTo: back.trailingAnchor, constant: -18),
            hint.centerYAnchor.constraint(equalTo: back.centerYAnchor),
        ])
        panel.contentView = back
        panel.initialFirstResponder = field
        return panel
    }

    /// 모서리만 안 늘어나는 둥근 네모.
    private static func rounded(_ radius: CGFloat) -> NSImage {
        let side = radius * 2 + 1
        let image = NSImage(size: NSSize(width: side, height: side), flipped: false) { rect in
            NSColor.black.setFill()
            NSBezierPath(roundedRect: rect, xRadius: radius, yRadius: radius).fill()
            return true
        }
        image.capInsets = NSEdgeInsets(top: radius, left: radius, bottom: radius, right: radius)
        image.resizingMode = .stretch
        return image
    }

    func control(_ control: NSControl, textView: NSTextView, doCommandBy selector: Selector) -> Bool {
        switch selector {
        case #selector(NSResponder.insertNewline(_:)), #selector(NSResponder.insertLineBreak(_:)), #selector(NSResponder.insertNewlineIgnoringFieldEditor(_:)):
            // 쓰던 글자는 이 앞에서 입력기가 이미 확정했다
            if let text = KoreanBarPlan.clean(textView.string) { onSend?(text) } else { close() }
            return true
        case #selector(NSResponder.cancelOperation(_:)):
            close()
            return true
        default:
            return false
        }
    }
}

/// 글을 클립보드로 옮기고 게임에 ⌘V → 발송 버튼.
enum Paster {
    /// 원래 클립보드는 되돌리지 않는다: 읽으면 맥이 묻는 창을 띄울 수 있고, 못 들어갔을 때 손으로 ⌘V 할 수 있어야 해서.
    @MainActor
    static func copy(_ text: String) -> Bool {
        NSPasteboard.general.clearContents()
        return NSPasteboard.general.setString(text, forType: .string)
    }

    /// 클립보드에 글이 든 다음에 부른다.
    static func send(pid: pid_t, spot: SendSpot?) async -> SendCheck {
        guard Permissions.accessibility else { return SendCheck(.noPermission) }
        await wait(KoreanBarPlan.focusMs)
        guard await Sender.frontmost() == pid else { return SendCheck(.notFront) }
        commandV()
        guard let spot else { return SendCheck(.noSpot) }
        await wait(KoreanBarPlan.pasteMs)
        var check = SendCheck(.error)
        for attempt in 0..<KoreanBarPlan.tries {
            if attempt > 0 { await wait(KoreanBarPlan.retryMs) }
            check = await Sender.send(pid: pid, spot: spot)
            if check.verdict != .different { break }
        }
        return check
    }

    private static func wait(_ ms: Int) async { try? await Task.sleep(nanoseconds: UInt64(ms) * 1_000_000) }

    /// ⌘ 누름 → V → ⌘ 뗌 (에뮬레이터가 ⌘ 을 따로 보고 있어도 되게 진짜 순서대로).
    private static func commandV() {
        let source = CGEventSource(stateID: .hidSystemState)
        let command = CGEventFlags(rawValue: CGEventFlags.maskCommand.rawValue | 0x8)      // 0x8 = 왼쪽 ⌘
        for (code, down, flags) in [(CGKeyCode(55), true, command), (9, true, command), (9, false, command), (55, false, CGEventFlags())] {
            guard let event = CGEvent(keyboardEventSource: source, virtualKey: code, keyDown: down) else { continue }
            event.flags = flags
            event.post(tap: .cghidEventTap)
            Thread.sleep(forTimeInterval: 0.03)
        }
    }
}
