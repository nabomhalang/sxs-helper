import Carbon.HIToolbox

/// ⌥ Enter 를 맡아 두는 단축키. 맡아 둔 동안 그 키는 다른 앱에 안 간다 → 게임이 맨 앞에 있을 때만 켠다.
@MainActor
final class HotKey {
    private var key: EventHotKeyRef?
    private var handler: EventHandlerRef?
    private let action: @MainActor () -> Void

    init(action: @escaping @MainActor () -> Void) { self.action = action }

    /// 켜거나 끈다. 켜지 못했으면 false.
    @discardableResult
    func set(_ on: Bool) -> Bool {
        if !on {
            if let key { UnregisterEventHotKey(key) }
            key = nil
            return true
        }
        if key != nil { return true }
        if handler == nil {
            var type = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
            let status = InstallEventHandler(GetApplicationEventTarget(), { _, _, userData in
                guard let userData else { return OSStatus(eventNotHandledErr) }
                let me = Unmanaged<HotKey>.fromOpaque(userData).takeUnretainedValue()
                MainActor.assumeIsolated { me.action() }
                return noErr
            }, 1, &type, Unmanaged.passUnretained(self).toOpaque(), &handler)
            guard status == noErr else { return false }
        }
        let id = EventHotKeyID(signature: OSType(0x53585331), id: 1)      // "SXS1"
        return RegisterEventHotKey(UInt32(kVK_Return), UInt32(optionKey), id, GetApplicationEventTarget(), 0, &key) == noErr
    }
}
