import AppKit
import SwiftUI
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

/// 창 · 메뉴 막대가 보는 상태와 할 일.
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
    @Published private(set) var copied = false

    private let store: SettingsStore?
    private let live: Bool
    private var monitor: Any?
    private var filter = EnterFilter()
    private var busy = false
    private var poll: Timer?
    private var countdownTimer: Timer?

    static func live() -> ChatModel { ChatModel(store: SettingsStore(url: SettingsStore.defaultURL()), live: true) }

    init(store: SettingsStore?, live: Bool, settings: ChatSettings? = nil) {
        self.store = store
        self.live = live
        self.settings = settings ?? store?.load() ?? ChatSettings()
        guard live else { return }
        refreshPermissions()
        installMonitor()
        poll = Timer.scheduledTimer(withTimeInterval: 1.5, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshPermissions() }
        }
    }

    var settingsPath: String { store?.url.path ?? "" }

    var recentLine: String { last?.text ?? "아직 엔터를 누르지 않았어요" }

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

    func relaunch() { Permissions.relaunch() }

    // ───── 엔터로 보내기 ─────

    func setEnterSend(_ on: Bool) {
        var next = settings
        next.enterSend = on
        save(next)
    }

    private func installMonitor() {
        guard live, monitor == nil else { return }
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
        guard let store else { return }
        do {
            try store.save(next)
            saveError = ""
        } catch {
            saveError = "설정을 저장하지 못했어요 · \(error.localizedDescription)"
        }
    }

    // ───── 진단 ─────

    func copyDiagnostics() {
        let settings = settings, path = settingsPath
        copied = false
        Task.detached(priority: .userInitiated) { [weak self] in
            let text = await Diagnostics.text(settings: settings, settingsPath: path)
            await self?.finishCopy(text)
        }
    }

    private func finishCopy(_ text: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
        copied = true
    }

    // ───── 그림 뽑기용 (가짜 상태) ─────

    enum Demo: String, CaseIterable {
        case permissions, off, on, nospot, error, countdown, longname
    }

    static func demo(_ state: Demo) -> ChatModel {
        let patch = Data(repeating: 0, count: SendGate.patchBytes).base64EncodedString()
        let spot = SendSpot(x: 0.93, y: 0.9, width: 1077, height: 606, patch: patch, aspect: 1077.0 / 606, app: "BlueStacks Air")
        let model = ChatModel(store: nil, live: false)
        let at = DateComponents(calendar: .current, year: 2026, month: 12, day: 16, hour: 21, minute: 4, second: 9).date ?? Date()
        model.accessibility = state != .permissions
        model.screenRecording = state != .permissions
        switch state {
        case .permissions:
            model.asked = true
        case .off:
            break
        case .on:
            model.settings = ChatSettings(enterSend: true, spots: ["com.bluestacks.air": spot])
            model.last = SendNoteItem(app: spot.app, verdict: .press, diff: 3.2, at: at)
            model.sent = 12
            model.skipped = 1
        case .nospot:
            model.settings = ChatSettings(enterSend: true)
            model.last = SendNoteItem(app: "BlueStacks Air", verdict: .noSpot, diff: 0, at: at)
            model.skipped = 1
        case .error:
            model.settings = ChatSettings(enterSend: true, spots: ["com.bluestacks.air": spot])
            model.pickError = "마우스가 게임 화면 밖에 있었어요 · 다시 해 주세요"
            model.last = SendNoteItem(app: spot.app, verdict: .different, diff: 61, at: at)
            model.sent = 3
            model.skipped = 2
        case .countdown:
            model.settings = ChatSettings(enterSend: true)
            model.countdown = 2
        case .longname:
            var long = spot
            long.app = "MuMuPlayer Pro — 소드 x 스태프 아주 긴 창 이름이 붙은 에뮬레이터"
            var mumu = spot
            mumu.app = "소드 x 스태프"
            mumu.aspect = 1080.0 / 1920
            model.settings = ChatSettings(enterSend: true, spots: ["com.netease.mumu": long, "com.boltray.sxs": mumu])
            model.pickDone = "\(long.app) 발송 버튼을 지정했어요"
            model.last = SendNoteItem(app: long.app, verdict: .noPermission, diff: 0, at: at)
            model.sent = 1234
            model.skipped = 56
        }
        return model
    }
}
