import AppKit
import Combine
import SxsChatCore

/// `--serve-chat`: 도우미 앱(C#) 안의 채팅 화면이 쓰는 엔터로 보내기 · 한글 입력칸. 창 없이(독에도 안 뜸) 돈다.
/// 설정은 mac-chat.json 이고, 상태가 바뀔 때마다 한 줄로 알린다.
///   받는 것: {"op":"enter","on":true} · {"op":"bar","on":true} · {"op":"pick"} · {"op":"cancel"} · {"op":"clear"} · {"op":"ask","what":"accessibility|screen"}
///            {"op":"diag"} · {"op":"state"} · {"op":"quit"}
///   내는 것: {"ev":"state",…} · {"ev":"diag","text":…}
@MainActor
enum ChatServer {
    static func run() -> Never {
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory)
        let server = Server(model: ChatModel(store: SettingsStore(url: SettingsStore.defaultURL())))
        server.start()
        app.run()
        exit(0)
    }
}

@MainActor
final class Server {
    private let model: ChatModel
    private var watch: AnyCancellable?
    private var queued = false

    init(model: ChatModel) {
        self.model = model
    }

    func start() {
        Server.current = self
        // 바뀌기 직전에 불린다 → 다음 차례에 새 값을 읽어 알린다 (한 번에 몰려도 한 줄)
        watch = model.objectWillChange.sink { [weak self] _ in self?.schedule() }
        Pipe.readLines({ line in
            DispatchQueue.main.async { MainActor.assumeIsolated { Server.current?.handle(line) } }
        }, done: {
            DispatchQueue.main.async { exit(0) }
        })
        emit()
    }

    static var current: Server?

    private func schedule() {
        guard !queued else { return }
        queued = true
        DispatchQueue.main.async { [weak self] in
            MainActor.assumeIsolated {
                self?.queued = false
                self?.emit()
            }
        }
    }

    func handle(_ line: String) {
        guard let message = Pipe.decode(line), let op = message["op"] as? String else { return }
        switch op {
        case "enter": model.setEnterSend(message["on"] as? Bool ?? false)
        case "bar": model.setKoreanBar(message["on"] as? Bool ?? false)
        case "pick": model.startPick()
        case "cancel": model.cancelPick()
        case "clear": model.clearSpots()
        case "ask":
            if message["what"] as? String == "screen" { model.requestScreen() } else { model.requestAccessibility() }
        case "diag":
            let settings = model.settings, path = model.settingsPath
            Task.detached(priority: .userInitiated) {
                let text = await Diagnostics.text(settings: settings, settingsPath: path)
                Pipe.write(["ev": "diag", "text": text])
            }
        case "quit": exit(0)
        default: break
        }
        emit()
    }

    func emit() {
        model.refreshPermissions()
        let spots = model.settings.spots.values.sorted { $0.app < $1.app }.map { spot -> [String: Any] in
            ["app": spot.app,
             "ok": spot.version == SendGate.spotVersion,
             "label": spot.version == SendGate.spotVersion ? "\(spot.app) · \(GameArea.aspectLabel(spot.aspect)) 화면" : "\(spot.app) · 다시 지정해 주세요"]
        }
        Pipe.write([
            "ev": "state",
            "accessibility": model.accessibility,
            "screen": model.screenRecording,
            "enter": model.settings.enterSend,
            "bar": model.settings.koreanBar,
            "barError": model.barError,
            "countdown": model.countdown.map { $0 as Any } ?? NSNull(),
            "picking": model.picking,
            "pickError": model.pickError,
            "pickDone": model.pickDone,
            "last": model.last?.text ?? "",
            "lastVerdict": model.last?.verdict.rawValue ?? "",
            "sent": model.sent,
            "skipped": model.skipped,
            "saveError": model.saveError,
            "asked": model.asked,
            "spots": spots,
            "settingsPath": model.settingsPath,
        ])
    }
}
