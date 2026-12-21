import Foundation
import AppKit
import Carbon
import CoreGraphics

// MARK: - Display Brightness Helper (Dynamic DisplayServices.framework)

enum BrightnessHelper {
    private typealias GetBrightnessFn = @convention(c) (CGDirectDisplayID, UnsafeMutablePointer<Float>) -> Int32
    private typealias SetBrightnessFn = @convention(c) (CGDirectDisplayID, Float) -> Int32

    private static let handle: UnsafeMutableRawPointer? = {
        dlopen("/System/Library/PrivateFrameworks/DisplayServices.framework/DisplayServices", RTLD_LAZY)
    }()

    private static let getFn: GetBrightnessFn? = {
        guard let h = handle, let sym = dlsym(h, "DisplayServicesGetBrightness") else { return nil }
        return unsafeBitCast(sym, to: GetBrightnessFn.self)
    }()

    private static let setFn: SetBrightnessFn? = {
        guard let h = handle, let sym = dlsym(h, "DisplayServicesSetBrightness") else { return nil }
        return unsafeBitCast(sym, to: SetBrightnessFn.self)
    }()

    static func getMainDisplayBrightness() -> Float? {
        guard let fn = getFn else { return nil }
        let displayID = CGMainDisplayID()
        var value: Float = -1
        if fn(displayID, &value) == 0, value >= 0, value <= 1 {
            return value
        }
        return nil
    }

    static func setMainDisplayBrightness(_ level: Float) {
        guard let fn = setFn else { return }
        let clamped = max(0.0, min(1.0, level))
        let displayID = CGMainDisplayID()
        _ = fn(displayID, clamped)
    }
}

// MARK: - Blackout Curtain Window

final class BlackoutWindow: NSWindow {
    var onEscape: (() -> Void)?

    init(screen: NSScreen, onEscape: @escaping () -> Void) {
        self.onEscape = onEscape
        super.init(
            contentRect: screen.frame,
            styleMask: [.borderless],
            backing: .buffered,
            defer: false
        )
        self.setFrame(screen.frame, display: true)
        self.backgroundColor = .black
        self.isOpaque = true
        self.hasShadow = false
        self.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.screenSaverWindow)) + 1)
        self.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        self.ignoresMouseEvents = false
        self.isReleasedWhenClosed = false
    }

    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { true }

    override func keyDown(with event: NSEvent) {
        if event.keyCode == 53 { // Escape
            onEscape?()
        }
    }

    override func mouseDown(with event: NSEvent) {
        // Keep cursor hidden; user wakes via hotkey or Escape
    }
}

// MARK: - Global Carbon Hotkey + Multi-Monitor Blackout Manager

final class ScreenManager {
    private var hotKeyRef: EventHotKeyRef?
    private var eventHandlerRef: EventHandlerRef?
    private var onHotkeyCallback: (() -> Void)?

    private var blackoutWindows: [BlackoutWindow] = []
    private var savedBrightness: Float?
    private var cursorHidden = false
    private(set) var isBlackoutActive = false

    private static var activeInstance: ScreenManager?

    init() {
        ScreenManager.activeInstance = self
        installCarbonHandler()
    }

    deinit {
        unregisterHotkey()
        if let handler = eventHandlerRef {
            RemoveEventHandler(handler)
            eventHandlerRef = nil
        }
        exitBlackout()
    }

    private func installCarbonHandler() {
        var eventType = EventTypeSpec(
            eventClass: OSType(kEventClassKeyboard),
            eventKind: UInt32(kEventHotKeyPressed)
        )
        let callback: EventHandlerUPP = { _, _, _ in
            DispatchQueue.main.async {
                ScreenManager.activeInstance?.onHotkeyCallback?()
            }
            return noErr
        }
        InstallEventHandler(
            GetApplicationEventTarget(),
            callback,
            1,
            &eventType,
            nil,
            &eventHandlerRef
        )
    }

    @discardableResult
    func registerHotkey(config: AppConfig, handler: @escaping () -> Void) -> Bool {
        unregisterHotkey()
        onHotkeyCallback = handler

        guard let keyCode = ScreenManager.keyCode(for: config.hkKey) else {
            return false
        }

        var modifiers: UInt32 = 0
        if config.hkCtrl { modifiers |= UInt32(controlKey) }
        if config.hkOption { modifiers |= UInt32(optionKey) }
        if config.hkShift { modifiers |= UInt32(shiftKey) }
        if config.hkCommand { modifiers |= UInt32(cmdKey) }
        if modifiers == 0 { modifiers = UInt32(controlKey) }

        let hotKeyID = EventHotKeyID(signature: OSType(0x494C4C4D), id: 1) // 'ILLM'
        let status = RegisterEventHotKey(
            keyCode,
            modifiers,
            hotKeyID,
            GetApplicationEventTarget(),
            0,
            &hotKeyRef
        )
        return status == noErr
    }

    func unregisterHotkey() {
        if let ref = hotKeyRef {
            UnregisterEventHotKey(ref)
            hotKeyRef = nil
        }
    }

    func enterBlackout(onEscape: @escaping () -> Void) {
        guard !isBlackoutActive else { return }
        isBlackoutActive = true

        // Save and dim built-in display brightness
        if let current = BrightnessHelper.getMainDisplayBrightness() {
            savedBrightness = current
            BrightnessHelper.setMainDisplayBrightness(0.0)
        }

        // Cover every connected screen with pure-black curtain
        for screen in NSScreen.screens {
            let win = BlackoutWindow(screen: screen, onEscape: onEscape)
            blackoutWindows.append(win)
            win.orderFrontRegardless()
        }
        if let first = blackoutWindows.first {
            NSApp.activate(ignoringOtherApps: true)
            first.makeKeyAndOrderFront(nil)
        }

        if !cursorHidden {
            NSCursor.hide()
            cursorHidden = true
        }
    }

    func exitBlackout() {
        guard isBlackoutActive else { return }
        isBlackoutActive = false

        for win in blackoutWindows {
            win.orderOut(nil)
            win.close()
        }
        blackoutWindows.removeAll()

        if cursorHidden {
            NSCursor.unhide()
            cursorHidden = false
        }

        restoreBrightnessIfNeeded()
    }

    func restoreBrightnessIfNeeded() {
        if let target = savedBrightness {
            savedBrightness = nil
            BrightnessHelper.setMainDisplayBrightness(target)
        }
    }

    // MARK: - Available Keys & Virtual KeyCode Mapping

    static let availableKeys: [String] = {
        var keys: [String] = []
        for scalar in UnicodeScalar("A").value...UnicodeScalar("Z").value {
            if let u = UnicodeScalar(scalar) { keys.append(String(u)) }
        }
        for i in 1...12 { keys.append("F\(i)") }
        for i in 0...9 { keys.append("\(i)") }
        return keys
    }()

    static func keyCode(for name: String) -> UInt32? {
        let map: [String: Int] = [
            "A": kVK_ANSI_A, "B": kVK_ANSI_B, "C": kVK_ANSI_C, "D": kVK_ANSI_D,
            "E": kVK_ANSI_E, "F": kVK_ANSI_F, "G": kVK_ANSI_G, "H": kVK_ANSI_H,
            "I": kVK_ANSI_I, "J": kVK_ANSI_J, "K": kVK_ANSI_K, "L": kVK_ANSI_L,
            "M": kVK_ANSI_M, "N": kVK_ANSI_N, "O": kVK_ANSI_O, "P": kVK_ANSI_P,
            "Q": kVK_ANSI_Q, "R": kVK_ANSI_R, "S": kVK_ANSI_S, "T": kVK_ANSI_T,
            "U": kVK_ANSI_U, "V": kVK_ANSI_V, "W": kVK_ANSI_W, "X": kVK_ANSI_X,
            "Y": kVK_ANSI_Y, "Z": kVK_ANSI_Z,
            "0": kVK_ANSI_0, "1": kVK_ANSI_1, "2": kVK_ANSI_2, "3": kVK_ANSI_3,
            "4": kVK_ANSI_4, "5": kVK_ANSI_5, "6": kVK_ANSI_6, "7": kVK_ANSI_7,
            "8": kVK_ANSI_8, "9": kVK_ANSI_9,
            "F1": kVK_F1, "F2": kVK_F2, "F3": kVK_F3, "F4": kVK_F4,
            "F5": kVK_F5, "F6": kVK_F6, "F7": kVK_F7, "F8": kVK_F8,
            "F9": kVK_F9, "F10": kVK_F10, "F11": kVK_F11, "F12": kVK_F12
        ]
        guard let code = map[name.uppercased()] else { return nil }
        return UInt32(code)
    }
}
