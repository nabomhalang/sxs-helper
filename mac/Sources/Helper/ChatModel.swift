import AppKit
import Combine
import SxsChatCore

/// 「최근」 줄 하나.
struct SendNoteItem: Equatable {
    var app: String
    var verdict: SendVerdict
    var diff: Double
    var at: Date
    /// 한글 입력칸으로 보낸 것.
    var byBar = false

    var text: String {
        let formatter = DateFormatter()
        formatter.dateFormat = "HH:mm:ss"
        return "\(formatter.string(from: at)) · \(byBar ? barNote(verdict, app: app) : sendNote(verdict, app: app))"
    }
}

/// 엔터로 보내기 · 한글 입력칸의 상태와 할 일 (도우미 앱에는 ChatServer 가 알린다).
@MainActor
final class ChatModel: ObservableObject {
    @Published private(set) var settings: ChatSettings
    @Published private(set) var accessibility = false
    @Published private(set) var screenRecording = false
    @Published private(set) var countdown: Int?
    @Published private(set) var picking = false
    @Published private(set) var pickError = ""
    @Published private(set) var pickDone = ""
    @Published private(set) var last: SendNoteItem?
    @Published private(set) var sent = 0
    @Published private(set) var skipped = 0
    @Published private(set) var saveError = ""
    @Published private(set) var asked = false
    @Published private(set) var barError = ""

    private let store: SettingsStore
    private var monitor: Any?
    private var filter = EnterFilter()
    private var busy = false
    private var poll: Timer?
    private var countdownTimer: Timer?
    private let bar = KoreanBar()
    private var barKey: HotKey?
    private var barApp: NSRunningApplication?
    /// 못 보낸 글 (다음에 열 때 그대로 다시 보인다).
    private var draft = ""
    /// 보내는 중에 누른 ⌥ Enter (다 보낸 뒤에 연다 — 그 사이에 열면 발송 버튼을 누르는 순간 키보드를 도로 뺏긴다).
    private var barQueued = false
    private var activated: NSObjectProtocol?

    init(store: SettingsStore) {
        self.store = store
        self.settings = store.load()
        refreshPermissions()
        installMonitor()
        barKey = HotKey { [weak self] in self?.toggleBar() }
        bar.onSend = { [weak self] text in self?.sendFromBar(text) }
        activated = NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshBar() }
        }
        refreshBar()
        poll = Timer.scheduledTimer(withTimeInterval: 1.5, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshPermissions() }
        }
    }

    var settingsPath: String { store.url.path }

    // ───── 권한 ─────

    func refreshPermissions() {
        let ax = Permissions.accessibility, screen = Permissions.screen
        if ax != accessibility {
            accessibility = ax
            // 허용되면 엔터 보기를 새로 건다
            removeMonitor()
            installMonitor()
            refreshBar()
        }
        if screen != screenRecording { screenRecording = screen }
    }

    func requestAccessibility() {
        asked = true
        Permissions.requestAccessibility()
    }

    func requestScreen() {
        asked = true
        Permissions.requestScreen()
    }

    // ───── 엔터로 보내기 ─────

    func setEnterSend(_ on: Bool) {
        var next = settings
        next.enterSend = on
        save(next)
    }

    private func installMonitor() {
        guard monitor == nil else { return }
        let me = Int64(getpid())
        monitor = NSEvent.addGlobalMonitorForEvents(matching: .keyDown) { [weak self] event in
            let code = event.keyCode
            let isRepeat = event.isARepeat
            let withModifier = !event.modifierFlags.intersection([.command, .option, .control]).isEmpty
            let source = event.cgEvent?.getIntegerValueField(.eventSourceUnixProcessID) ?? 0
            MainActor.assumeIsolated {
                self?.keyDown(code: code, isRepeat: isRepeat, withModifier: withModifier, injected: source == me)
            }
        }
    }

    private func removeMonitor() {
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil
    }

    func keyDown(code: UInt16, isRepeat: Bool, withModifier: Bool, injected: Bool) {
        guard settings.enterSend,
              filter.accept(keyCode: code, isRepeat: isRepeat, withModifier: withModifier, injected: injected, nowMs: ProcessInfo.processInfo.systemUptime * 1000),
              let app = NSWorkspace.shared.frontmostApplication, app.processIdentifier != getpid() else { return }
        let key = AppKey.of(app)
        guard let spot = settings.spots[key] else {
            if GameApps.looksLikeGame(name: app.localizedName, bundle: app.bundleIdentifier) {
                report(SendNoteItem(app: app.localizedName ?? key, verdict: .noSpot, diff: 0, at: Date()))
            }
            return
        }
        guard !busy else { return }
        busy = true
        let pid = app.processIdentifier
        Task.detached(priority: .userInitiated) { [weak self] in
            try? await Task.sleep(nanoseconds: UInt64(SendGate.delayMs) * 1_000_000)
            let check = await Sender.send(pid: pid, spot: spot)
            await self?.finishSend(check, app: spot.app)
        }
    }

    private func finishSend(_ check: SendCheck, app: String) {
        busy = false
        report(SendNoteItem(app: app, verdict: check.verdict, diff: check.diff, at: Date()))
        openQueuedBar()
    }

    private func report(_ note: SendNoteItem) {
        if note.verdict == .press { sent += 1 } else { skipped += 1 }
        last = note
    }

    // ───── 한글 입력칸 ─────

    func setKoreanBar(_ on: Bool) {
        var next = settings
        next.koreanBar = on
        save(next)
        if !on { draft = "" }
        refreshBar()
    }

    private func isGame(_ app: NSRunningApplication) -> Bool {
        app.processIdentifier != getpid()
            && (settings.spots[AppKey.of(app)] != nil || GameApps.looksLikeGame(name: app.localizedName, bundle: app.bundleIdentifier))
    }

    /// 켜져 있고 게임이 맨 앞일 때만 ⌥ Enter 를 맡는다. 다른 앱으로 가면 열린 입력칸도 닫는다.
    private func refreshBar() {
        let front = NSWorkspace.shared.frontmostApplication
        let on = settings.koreanBar && accessibility && front.map(isGame) == true
        if bar.isOpen, !on || front?.processIdentifier != barApp?.processIdentifier { bar.close() }
        let problem = barKey?.set(on) == false ? "⌥ Enter 를 다른 프로그램이 쓰고 있어요" : ""
        if problem != barError { barError = problem }
    }

    private func toggleBar() {
        if bar.isOpen { return bar.close() }
        if busy {
            barQueued.toggle()
            return
        }
        guard settings.koreanBar, let app = NSWorkspace.shared.frontmostApplication, isGame(app) else { return }
        barApp = app
        bar.open(over: GameWindows.largest(of: app.processIdentifier)?.bounds, text: draft)
    }

    private func sendFromBar(_ text: String) {
        guard !busy, let app = barApp else { return }
        draft = text
        let name = app.localizedName ?? AppKey.of(app)
        guard Paster.copy(text) else {
            return report(SendNoteItem(app: name, verdict: .error, diff: 0, at: Date(), byBar: true))
        }
        busy = true
        bar.close()
        let pid = app.processIdentifier, spot = settings.spots[AppKey.of(app)]
        Task.detached(priority: .userInitiated) { [weak self] in
            let check = await Paster.send(pid: pid, spot: spot)
            await self?.finishBar(check, app: name)
        }
    }

    private func finishBar(_ check: SendCheck, app: String) {
        busy = false
        if [.press, .noSpot, .outdated].contains(check.verdict) { draft = "" }
        report(SendNoteItem(app: app, verdict: check.verdict, diff: check.diff, at: Date(), byBar: true))
        openQueuedBar()
    }

    private func openQueuedBar() {
        guard barQueued else { return }
        barQueued = false
        toggleBar()
    }

    // ───── 발송 버튼 자리 ─────

    func startPick() {
        guard countdown == nil, !picking else { return }
        pickError = ""
        pickDone = ""
        countdown = 3
        countdownTimer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] timer in
            MainActor.assumeIsolated {
                guard let self, let count = self.countdown else {
                    timer.invalidate()
                    return
                }
                if count > 1 {
                    self.countdown = count - 1
                } else {
                    timer.invalidate()
                    self.countdown = nil
                    self.pickNow()
                }
            }
        }
    }

    func cancelPick() {
        countdownTimer?.invalidate()
        countdownTimer = nil
        countdown = nil
    }

    private func pickNow() {
        picking = true
        Task.detached(priority: .userInitiated) { [weak self] in
            let result = await Picker.pickAtCursor()
            await self?.finishPick(result)
        }
    }

    private func finishPick(_ result: PickResult) {
        picking = false
        switch result {
        case .fail(let message):
            pickError = message
        case let .ok(key, spot, screen, cursor):
            var next = settings
            next.spots[key] = spot
            save(next)
            refreshBar()
            pickDone = "\(spot.app) 발송 버튼을 지정했어요"
            Overlay.flash(screen: screen, dot: cursor)
        }
    }

    func clearSpots() {
        var next = settings
        next.spots = [:]
        save(next)
        refreshBar()
        pickDone = ""
        pickError = ""
    }

    private func save(_ next: ChatSettings) {
        settings = next
        do {
            try store.save(next)
            saveError = ""
        } catch {
            saveError = "설정을 저장하지 못했어요 · \(error.localizedDescription)"
        }
    }
}
