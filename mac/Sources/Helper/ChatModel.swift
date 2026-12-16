import AppKit
import Combine
import SxsChatCore

/// 「최근」 줄 하나.
struct SendNoteItem: Equatable {
    var app: String
    var verdict: SendVerdict
    var diff: Double
    var at: Date

    var text: String {
        let formatter = DateFormatter()
        formatter.dateFormat = "HH:mm:ss"
        return "\(formatter.string(from: at)) · \(sendNote(verdict, app: app))"
    }
}

/// 엔터로 보내기의 상태와 할 일 (도우미 앱에는 ChatServer 가 알린다).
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

    private let store: SettingsStore
    private var monitor: Any?
    private var filter = EnterFilter()
    private var busy = false
    private var poll: Timer?
    private var countdownTimer: Timer?

    init(store: SettingsStore) {
        self.store = store
        self.settings = store.load()
        refreshPermissions()
        installMonitor()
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
    }

    private func report(_ note: SendNoteItem) {
        if note.verdict == .press { sent += 1 } else { skipped += 1 }
        last = note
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
            pickDone = "\(spot.app) 발송 버튼을 지정했어요"
            Overlay.flash(screen: screen, dot: cursor)
        }
    }

    func clearSpots() {
        var next = settings
        next.spots = [:]
        save(next)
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
