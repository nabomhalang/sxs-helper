// 한글 입력칸 · 엔터로 보내기를 진짜 키보드 · 마우스 신호로 끝까지 해 본다 (CI 전용 · 손쉬운 사용 · 화면 기록이 허용된 컴퓨터).
//   swiftc -o MuMuCheck mac/scripts/bar-check.swift && ./MuMuCheck <sxs-mac-helper> <그림 폴더>
// 이 프로그램이 가짜 게임이다 (이름에 MuMu 가 들어가야 일꾼이 게임으로 본다): 어두운 화면 · 아래에 입력칸과 발송 버튼.
// 보는 것: ⌥Enter 로 입력칸이 뜨나 → 한글로 쓰고 Enter → 게임 입력칸에 들어가나 → 발송 버튼 지정 → 보내지나
//          → 창 크기를 바꿔도 보내지나 → 게임이 아닌 앱에서는 안 뜨나
// 못 보는 것: 진짜 에뮬레이터가 ⌘V 를 받아 주는지
import AppKit
import Carbon.HIToolbox

setvbuf(stdout, nil, _IONBF, 0)
guard CommandLine.arguments.count > 2 else { print("쓰는 법: MuMuCheck <일꾼> <그림 폴더>"); exit(2) }
let helperPath = CommandLine.arguments[1], shots = CommandLine.arguments[2]

final class SendButton: NSView {
    var onPress: () -> Void = {}
    override func draw(_ dirty: NSRect) {
        NSColor(white: 0.96, alpha: 1).setFill()
        bounds.fill()
        NSColor(red: 0.04, green: 0.52, blue: 1, alpha: 1).setFill()
        bounds.insetBy(dx: bounds.width * 0.3, dy: bounds.height * 0.25).fill()
    }
    override func mouseDown(with event: NSEvent) { onPress() }
}

/// 게임 화면: 어디나 색이 조금씩 다르다 (빈 단색이면 자리 비교가 뜻이 없다).
final class Scene: NSView {
    let field = NSTextField()
    let button = SendButton()
    override var isFlipped: Bool { true }
    override func draw(_ dirty: NSRect) {
        NSGradient(starting: NSColor(red: 0.16, green: 0.2, blue: 0.28, alpha: 1), ending: NSColor(red: 0.5, green: 0.4, blue: 0.3, alpha: 1))?.draw(in: bounds, angle: 35)
    }
    override func layout() {
        super.layout()
        let w = bounds.width, h = bounds.height
        field.frame = NSRect(x: w * 0.05, y: h * 0.86, width: w * 0.8, height: 28)
        button.frame = NSRect(x: w * 0.88, y: h * 0.85, width: w * 0.08, height: h * 0.08)
        button.needsDisplay = true
        needsDisplay = true
    }
}

func onMain<T: Sendable>(_ body: @MainActor () -> T) -> T {
    Thread.isMainThread ? MainActor.assumeIsolated(body) : DispatchQueue.main.sync { MainActor.assumeIsolated(body) }
}

let app = NSApplication.shared
app.setActivationPolicy(.regular)
let menu = NSMenu(), editItem = NSMenuItem(), edit = NSMenu(title: "Edit")
menu.addItem(editItem)
editItem.submenu = edit
edit.addItem(withTitle: "Paste", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
app.mainMenu = menu

let window = NSWindow(contentRect: NSRect(x: 60, y: 260, width: 800, height: 450), styleMask: [.titled, .resizable], backing: .buffered, defer: false)
window.title = "가짜 게임"
let view = Scene(frame: NSRect(x: 0, y: 0, width: 800, height: 450))
view.addSubview(view.field)
view.addSubview(view.button)
window.contentView = view
var sent: [String] = []
view.button.onPress = {
    sent.append(view.field.stringValue)
    view.field.stringValue = ""
    window.makeFirstResponder(view.field)
}
window.makeKeyAndOrderFront(nil)

// ───── 일꾼 ─────

let helper = Process(), toHelper = Pipe(), fromHelper = Pipe()
helper.executableURL = URL(fileURLWithPath: helperPath)
helper.arguments = ["--serve-chat"]
let data = FileManager.default.temporaryDirectory.appendingPathComponent("sxs-bar-\(UUID().uuidString)")
helper.environment = ProcessInfo.processInfo.environment.merging(["SXS_DATA_DIR": data.path]) { _, new in new }
helper.standardInput = toHelper
helper.standardOutput = fromHelper
let gate = NSLock()
var state: [String: Any] = [:]
func now(_ key: String) -> Any? { gate.lock(); defer { gate.unlock() }; return state[key] }
func say(_ line: String) { toHelper.fileHandleForWriting.write(Data((line + "\n").utf8)) }

// ───── 키보드 · 마우스 ─────

func key(_ code: Int, _ flags: CGEventFlags = []) {
    for down in [true, false] {
        guard let e = CGEvent(keyboardEventSource: CGEventSource(stateID: .hidSystemState), virtualKey: CGKeyCode(code), keyDown: down) else { continue }
        e.flags = flags
        e.post(tap: .cghidEventTap)
        usleep(30_000)
    }
    usleep(40_000)
}

func typeText(_ text: String) {
    for ch in text {
        let units = Array(String(ch).utf16)
        for down in [true, false] {
            guard let e = CGEvent(keyboardEventSource: nil, virtualKey: 0, keyDown: down) else { continue }
            e.keyboardSetUnicodeString(stringLength: units.count, unicodeString: units)
            e.post(tap: .cghidEventTap)
            usleep(20_000)
        }
    }
}

func source(_ id: String) -> TISInputSource? {
    let all = TISCreateInputSourceList([kTISPropertyInputSourceID as String: id] as CFDictionary, true)?.takeRetainedValue() as? [TISInputSource]
    return all?.first
}
func currentSource() -> String {
    guard let s = TISCopyCurrentKeyboardInputSource()?.takeRetainedValue(), let p = TISGetInputSourceProperty(s, kTISPropertyInputSourceID) else { return "?" }
    return Unmanaged<CFString>.fromOpaque(p).takeUnretainedValue() as String
}

func wait(_ seconds: Double, until done: () -> Bool = { false }) {
    let end = Date().addingTimeInterval(seconds)
    while Date() < end, !done() { usleep(50_000) }
}

func shot(_ name: String) {
    let p = Process()
    p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
    p.arguments = ["-x", "\(shots)/bar-\(name).png"]
    try? p.run()
    p.waitUntilExit()
}

/// 일꾼이 띄운 창 (한글 입력칸 크기인 것만 — 자리 지정 테두리는 뺀다).
func barFrame() -> CGRect? {
    let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? []
    return list.lazy.filter { ($0[kCGWindowOwnerPID as String] as? NSNumber)?.int32Value == helper.processIdentifier }
        .compactMap { ($0[kCGWindowBounds as String] as? NSDictionary).flatMap { CGRect(dictionaryRepresentation: $0 as CFDictionary) } }
        .first { abs($0.height - 52) < 1 }
}

var failed = 0
func check(_ what: String, _ ok: Bool, _ detail: String = "") {
    if !ok { failed += 1 }
    print("\(ok ? "ok  " : "FAIL") \(what)\(detail.isEmpty ? "" : " — \(detail)")")
}

func openBar() -> Bool {
    key(kVK_Return, .maskAlternate)
    wait(2) { barFrame() != nil }
    usleep(250_000)
    return barFrame() != nil
}

/// 한글 입력기로 「안녕」 을 쳐 본다 (마지막 글자는 조합 중인 채로). 입력기를 못 켜는 컴퓨터면 글자를 바로 넣는다.
func typeKorean(_ useIme: Bool) -> String {
    if useIme {
        for code in [kVK_ANSI_D, kVK_ANSI_K, kVK_ANSI_S, kVK_ANSI_S, kVK_ANSI_U, kVK_ANSI_D] { key(code) }
        return "안녕"
    }
    typeText("안녕하세요")
    return "안녕하세요"
}

func drive() {
    onMain {
        NSApp.activate(ignoringOtherApps: true)
        window.makeFirstResponder(view.field)
    }
    wait(1.5)
    do { try helper.run() } catch { check("일꾼 켜기", false, "\(error)"); finish() }
    Thread.detachNewThread {
        var rest = Data()
        while true {
            let chunk = fromHelper.fileHandleForReading.availableData
            if chunk.isEmpty { break }
            rest.append(chunk)
            while let cut = rest.firstIndex(of: 0x0A) {
                let line = rest[rest.startIndex..<cut]
                rest = Data(rest[(cut + 1)...])
                if let object = (try? JSONSerialization.jsonObject(with: Data(line))) as? [String: Any], object["ev"] as? String == "state" {
                    gate.lock(); state = object; gate.unlock()
                }
            }
        }
    }
    wait(5) { now("accessibility") != nil }
    check("일꾼이 답함", now("accessibility") != nil)
    guard now("accessibility") as? Bool == true, now("screen") as? Bool == true else {
        print("권한이 없는 컴퓨터라 여기까지 (손쉬운 사용 \(now("accessibility") ?? "?") · 화면 기록 \(now("screen") ?? "?"))")
        helper.terminate()
        exit(3)
    }
    check("맨 앞이 가짜 게임", NSWorkspace.shared.frontmostApplication?.processIdentifier == getpid(), NSWorkspace.shared.frontmostApplication?.localizedName ?? "?")

    check("꺼져 있으면 안 뜬다", !openBar())
    onMain { view.field.stringValue = "" }      // 맡지 않은 ⌥Enter 는 게임에 그대로 간다 (여기서는 줄바꿈)
    say(#"{"op":"bar","on":true}"#)
    wait(2) { now("bar") as? Bool == true }
    check("켜짐", now("bar") as? Bool == true, "\(now("barError") ?? "")")

    // 한글 입력기 (두벌식)
    let ime: Bool = onMain {
        guard let korean = source("com.apple.inputmethod.Korean.2SetKorean") else { return false }
        if let parent = source("com.apple.inputmethod.Korean") { TISEnableInputSource(parent) }
        TISEnableInputSource(korean)
        return TISSelectInputSource(korean) == noErr
    }
    wait(1.5)
    let useIme = ime && onMain { currentSource() }.contains("Korean")
    print("한글 입력기: \(useIme ? "진짜 두벌식으로 친다" : "못 켜서 글자를 바로 넣는다") (\(onMain { currentSource() }))")

    // 1) 발송 버튼을 아직 지정 안 함 → 붙여 넣기까지만
    check("⌥Enter 로 뜬다", openBar(), "\(barFrame() ?? .zero) · 게임 창 \(onMain { window.frame })")
    var want = typeKorean(useIme)
    usleep(300_000)
    shot("typing")
    check("쓰는 동안 게임 입력칸은 그대로", onMain { view.field.stringValue } == "")
    check("게임이 맨 앞 그대로", NSWorkspace.shared.frontmostApplication?.processIdentifier == getpid())
    key(kVK_Return)
    wait(3) { onMain { view.field.stringValue } == want }
    check("게임 입력칸에 들어감", onMain { view.field.stringValue } == want, "[\(onMain { view.field.stringValue })] 기대 [\(want)]")
    check("입력칸이 닫힘", barFrame() == nil)
    wait(2) { (now("last") as? String ?? "").contains("붙여 넣었어요") }
    check("최근 줄", (now("last") as? String ?? "").contains("붙여 넣었어요"), "\(now("last") ?? "")")
    shot("pasted")

    // 2) 발송 버튼 지정 → 이제 보내기까지
    func buttonCenter() -> CGPoint {
        onMain {
            let r = window.convertToScreen(view.button.convert(view.button.bounds, to: nil))
            return CGPoint(x: r.midX, y: (NSScreen.screens.first?.frame.height ?? 0) - r.midY)
        }
    }
    CGEvent(mouseEventSource: nil, mouseType: .mouseMoved, mouseCursorPosition: buttonCenter(), mouseButton: .left)?.post(tap: .cghidEventTap)
    say(#"{"op":"pick"}"#)
    wait(7) { !((now("spots") as? [Any]) ?? []).isEmpty || (now("pickError") as? String ?? "") != "" }
    check("발송 버튼 지정", ((now("spots") as? [Any]) ?? []).count == 1, "\(now("pickError") ?? "") \(now("pickDone") ?? "")")
    wait(2.5)      // 테두리가 사라질 때까지

    func sendOnce(_ what: String) {
        onMain {
            view.field.stringValue = ""
            window.makeFirstResponder(view.field)
        }
        let before = sent.count
        let told = now("sent") as? Int ?? 0      // 도우미가 센 횟수: 글이 같은 「최근 줄」 만 보면 바로 앞 것을 보고 지나간다
        check("\(what): 뜬다", openBar())
        want = typeKorean(useIme)
        key(kVK_Return)
        wait(4) { onMain { sent.count } > before }
        check("\(what): 보냄", onMain { sent.count } == before + 1 && onMain { sent.last } == want, "\(onMain { sent })")
        wait(3) { (now("sent") as? Int ?? 0) > told }
        check("\(what): 최근 줄", now("sent") as? Int == told + 1 && (now("last") as? String ?? "").contains("한글 입력칸에서 보냈어요"), "\(now("last") ?? "")")
    }
    sendOnce("보내기")
    onMain { window.setFrame(NSRect(x: 20, y: 120, width: 980, height: 579), display: true) }
    wait(0.8)
    sendOnce("창을 키운 뒤")
    onMain { window.setFrame(NSRect(x: 200, y: 300, width: 560, height: 343), display: true) }
    wait(0.8)
    sendOnce("창을 줄인 뒤")
    shot("small")

    // 3) 엔터로 보내기도 창 크기와 상관없이
    say(#"{"op":"enter","on":true}"#)
    wait(2) { now("enter") as? Bool == true }
    onMain {
        view.field.stringValue = "hello"
        window.makeFirstResponder(view.field)
    }
    let before = onMain { sent.count }
    key(kVK_Return)
    wait(4) { onMain { sent.count } > before }
    check("엔터로 보내기", onMain { sent.last } == "hello" && onMain { sent.count } == before + 1, "\(onMain { sent }) · \(now("last") ?? "")")

    // 4) 보내는 중에 바로 눌러도 (다 보낸 뒤에) 뜬다 · Esc · 다른 앱
    check("보내자마자 눌러도 뜬다", openBar())
    key(kVK_Escape)
    wait(1.5) { barFrame() == nil }
    check("Esc 로 닫힘", barFrame() == nil)
    if let finder = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.finder").first {
        finder.activate()
        wait(3) { NSWorkspace.shared.frontmostApplication?.bundleIdentifier == "com.apple.finder" }
        if NSWorkspace.shared.frontmostApplication?.bundleIdentifier == "com.apple.finder" {
            wait(0.5)
            check("게임이 아닌 앱에서는 안 뜬다", !openBar())
        } else {
            print("Finder 로 못 넘어가서 마지막 하나는 건너뜀")
        }
    }
    finish()
}

func finish() -> Never {
    helper.terminate()
    print(failed == 0 ? "result ok" : "result FAIL \(failed)")
    exit(failed == 0 ? 0 : 1)
}

DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { Thread.detachNewThread { drive() } }
app.run()
