import SwiftUI

/// 색 (밝음 · 어두움). 시스템 색 대신 정해 둔 값 → 그림으로 뽑을 때도 같은 모습.
struct Palette {
    let background: Color
    let card: Color
    let line: Color
    let text: Color
    let secondary: Color
    let accent: Color
    let green: Color
    let greenText: Color
    let orange: Color
    let red: Color
    let switchOff: Color
    let button: Color

    static func of(_ scheme: ColorScheme) -> Palette {
        scheme == .dark
            ? Palette(
                background: hex(0x1C1C1E), card: hex(0x2C2C2E), line: hex(0x3A3A3C), text: hex(0xF5F5F7), secondary: hex(0xA1A1A6),
                accent: hex(0x0A84FF), green: hex(0x30D158), greenText: hex(0x30D158), orange: hex(0xFF9F0A), red: hex(0xFF6961),
                switchOff: hex(0x48484A), button: hex(0x3A3A3C))
            : Palette(
                background: hex(0xF2F2F7), card: hex(0xFFFFFF), line: hex(0xE5E5EA), text: hex(0x1D1D1F), secondary: hex(0x6E6E73),
                accent: hex(0x007AFF), green: hex(0x34C759), greenText: hex(0x248A3D), orange: hex(0xC93400), red: hex(0xD70015),
                switchOff: hex(0xE9E9EB), button: hex(0xE9E9EB))
    }

    private static func hex(_ value: UInt32) -> Color {
        Color(red: Double((value >> 16) & 0xFF) / 255, green: Double((value >> 8) & 0xFF) / 255, blue: Double(value & 0xFF) / 255)
    }
}

/// 켜고 끄는 스위치 (모양을 직접 그림 · 누르는 순간 바로 움직임).
struct SwitchStyle: ToggleStyle {
    let palette: Palette

    func makeBody(configuration: Configuration) -> some View {
        HStack(alignment: .center, spacing: 12) {
            configuration.label
            Spacer(minLength: 8)
            ZStack(alignment: configuration.isOn ? .trailing : .leading) {
                Capsule().fill(configuration.isOn ? palette.green : palette.switchOff)
                Circle().fill(.white)
                    .shadow(color: .black.opacity(0.22), radius: 1, y: 1)
                    .padding(2)
            }
            .frame(width: 40, height: 24)
            .animation(.spring(response: 0.25, dampingFraction: 1), value: configuration.isOn)
        }
        .contentShape(Rectangle())
        .onTapGesture { configuration.isOn.toggle() }
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(.isButton)
        .accessibilityValue(configuration.isOn ? "켜짐" : "꺼짐")
    }
}

/// 둥근 단추 (누르는 동안 살짝 작아짐).
struct PillStyle: ButtonStyle {
    let palette: Palette
    var prominent = false

    func makeBody(configuration: Configuration) -> some View {
        PillBody(configuration: configuration, palette: palette, prominent: prominent)
    }

    private struct PillBody: View {
        let configuration: ButtonStyleConfiguration
        let palette: Palette
        let prominent: Bool
        @Environment(\.isEnabled) private var enabled

        var body: some View {
            configuration.label
                .font(.system(size: 13, weight: .semibold))
                .lineLimit(1)
                .padding(.horizontal, 14)
                .frame(height: 28)
                .foregroundStyle(prominent ? Color.white : palette.text)
                .background(Capsule().fill(prominent ? palette.accent : palette.button))
                .opacity(enabled ? (configuration.isPressed ? 0.8 : 1) : 0.45)
                .scaleEffect(configuration.isPressed ? 0.97 : 1)
                .animation(.easeOut(duration: 0.1), value: configuration.isPressed)
                .contentShape(Capsule())
        }
    }
}
