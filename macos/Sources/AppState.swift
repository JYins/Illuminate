import Foundation
import AppKit
import Combine

/// Central application coordinator managing power assertions, quota polling,
/// memory monitoring, global hotkey blackout, settings persistence, and LaunchAgent login item.
@MainActor
final class AppState: ObservableObject {
    @Published var keepAwake: Bool = true
    @Published var awakeStartDate: Date = Date()
    @Published var uptimeText: String = "00:00:00"

    @Published var codexSnap: QuotaSnapshot = QuotaSnapshot(providerTitle: "Codex", errorMessage: "正在读取 Codex 实时额度...")
    @Published var agySnap: QuotaSnapshot = QuotaSnapshot(providerTitle: "Antigravity", errorMessage: "正在读取 Antigravity 实时额度...")
    @Published var isRefreshingQuotas: Bool = false
    @Published var quotaUpdatedText: String = "正在查询..."

    @Published var memoryStats: MemoryStats = MemoryStats()
    @Published var isBoostingMemory: Bool = false
    @Published var boostResultText: String = "适合长期挂机后温和释放闲置缓存"
    @Published var boostResultPositive: Bool = false

    @Published var config: AppConfig
    @Published var hotkeyRegistered: Bool = true
    @Published var isBlackoutActive: Bool = false

    let powerManager = PowerManager()
    let screenManager = ScreenManager()

    var onStatusAppearanceChanged: (() -> Void)?
    var onOpenMainWindow: (() -> Void)?
    var onQuitRequested: (() -> Void)?

    private var uiTimer: Timer?
    private var quotaTimer: Timer?
    private var lastHotkeyTime: Date = .distantPast
    private var lastAutoBoostTime: Date = .distantPast
    private var topProcessTickCounter: Int = 0

    init() {
        var loaded = AppConfig.load()
        loaded.launchAtLogin = Self.isLaunchAgentInstalled()
        self.config = loaded

        applyKeepAwake()
        applyHotkey()
        refreshMemory(includeTopProcesses: true)
        refreshQuotas()
        startTimers()

        // Ensure brightness & power assertions are restored cleanly if system logs out or sleeps
        NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.willPowerOffNotification,
            object: nil,
            queue: .main
        ) { [weak self] _ in
            Task { @MainActor in
                self?.cleanupForExit()
            }
        }
    }

    private func startTimers() {
        uiTimer = Timer.scheduledTimer(withTimeInterval: 1.5, repeats: true) { [weak self] _ in
            Task { @MainActor in
                self?.onUITick()
            }
        }
        if let t = uiTimer {
            RunLoop.main.add(t, forMode: .common)
        }

        // Auto-refresh Codex & Antigravity quotas every 5 minutes
        quotaTimer = Timer.scheduledTimer(withTimeInterval: 300.0, repeats: true) { [weak self] _ in
            Task { @MainActor in
                self?.refreshQuotas()
            }
        }
        if let t = quotaTimer {
            RunLoop.main.add(t, forMode: .common)
        }
    }

    private func onUITick() {
        if keepAwake {
            uptimeText = Formatters.formatUptime(since: awakeStartDate)
        }
        topProcessTickCounter += 1
        let shouldPollTop = (topProcessTickCounter % 3 == 0) // every ~4.5s for low CPU overhead
        refreshMemory(includeTopProcesses: shouldPollTop)
    }

    // MARK: - Keep Awake

    func toggleKeepAwake() {
        keepAwake.toggle()
        if keepAwake {
            awakeStartDate = Date()
            uptimeText = "00:00:00"
        }
        applyKeepAwake()
    }

    func setKeepAwake(_ enabled: Bool) {
        guard keepAwake != enabled else { return }
        keepAwake = enabled
        if keepAwake {
            awakeStartDate = Date()
            uptimeText = "00:00:00"
        }
        applyKeepAwake()
    }

    private func applyKeepAwake() {
        powerManager.apply(keepAwake: keepAwake, allowDisplaySleep: false)
        onStatusAppearanceChanged?()
    }

    // MARK: - Screen Blackout & Global Hotkey

    func updateConfig(_ mutate: (inout AppConfig) -> Void) {
        var next = config
        mutate(&next)
        if !next.hkCtrl && !next.hkOption && !next.hkShift && !next.hkCommand {
            next.hkCtrl = true
        }
        let hotkeyChanged = (next.hkCtrl != config.hkCtrl ||
                             next.hkOption != config.hkOption ||
                             next.hkShift != config.hkShift ||
                             next.hkCommand != config.hkCommand ||
                             next.hkKey != config.hkKey)
        let loginChanged = (next.launchAtLogin != config.launchAtLogin)

        config = next
        config.save()

        if hotkeyChanged {
            applyHotkey()
        }
        if loginChanged {
            Self.setLaunchAgent(enabled: config.launchAtLogin)
        }
        onStatusAppearanceChanged?()
    }

    func applyHotkey() {
        hotkeyRegistered = screenManager.registerHotkey(config: config) { [weak self] in
            Task { @MainActor in
                self?.handleHotkeyPressed()
            }
        }
    }

    func handleHotkeyPressed() {
        let now = Date()
        if now.timeIntervalSince(lastHotkeyTime) < 0.35 { return }
        lastHotkeyTime = now

        if screenManager.isBlackoutActive {
            exitBlackout()
            return
        }

        if !config.useHardwarePowerOff {
            enterBlackout()
        } else {
            // Brief delay so released modifier keys don't immediately wake the display
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.35) { [weak self] in
                guard let self = self else { return }
                self.powerManager.sleepDisplayNow(keepSystemAwake: self.keepAwake)
            }
        }
    }

    func triggerScreenOffNow() {
        if !config.useHardwarePowerOff {
            enterBlackout()
        } else {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.35) { [weak self] in
                guard let self = self else { return }
                self.powerManager.sleepDisplayNow(keepSystemAwake: self.keepAwake)
            }
        }
    }

    func enterBlackout() {
        screenManager.enterBlackout { [weak self] in
            Task { @MainActor in
                self?.exitBlackout()
            }
        }
        isBlackoutActive = screenManager.isBlackoutActive
    }

    func exitBlackout() {
        screenManager.exitBlackout()
        isBlackoutActive = screenManager.isBlackoutActive
    }

    // MARK: - AI Quotas (Codex & Antigravity)

    func refreshQuotas() {
        guard !isRefreshingQuotas else { return }
        isRefreshingQuotas = true
        quotaUpdatedText = "正在同步..."

        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let group = DispatchGroup()
            var codexResult = QuotaSnapshot(providerTitle: "Codex")
            var agyResult = QuotaSnapshot(providerTitle: "Antigravity")

            group.enter()
            DispatchQueue.global(qos: .userInitiated).async {
                codexResult = QuotaService.fetchCodexQuota()
                group.leave()
            }

            group.enter()
            DispatchQueue.global(qos: .userInitiated).async {
                agyResult = QuotaService.fetchAntigravityQuota()
                group.leave()
            }

            _ = group.wait(timeout: .now() + 16.0)

            DispatchQueue.main.async {
                guard let self = self else { return }
                self.codexSnap = codexResult
                self.agySnap = agyResult
                self.isRefreshingQuotas = false
                let df = DateFormatter()
                df.dateFormat = "HH:mm"
                self.quotaUpdatedText = "更新于 \(df.string(from: Date()))"
                self.onStatusAppearanceChanged?()
            }
        }
    }

    // MARK: - Memory Monitoring & Boost

    func refreshMemory(includeTopProcesses: Bool) {
        let prevTop = memoryStats.topProcesses
        DispatchQueue.global(qos: .utility).async { [weak self] in
            var next = MemoryManager.readMemoryStats(includeTopProcesses: includeTopProcesses)
            if !includeTopProcesses {
                next.topProcesses = prevTop
            }
            DispatchQueue.main.async {
                guard let self = self else { return }
                self.memoryStats = next
                self.onStatusAppearanceChanged?()

                if self.config.autoBoost &&
                    next.usedPercent >= 85.0 &&
                    !self.isBoostingMemory &&
                    Date().timeIntervalSince(self.lastAutoBoostTime) >= 600.0 {
                    self.lastAutoBoostTime = Date()
                    self.triggerMemoryBoost(deepPurge: false)
                }
            }
        }
    }

    func triggerMemoryBoost(deepPurge: Bool = false) {
        guard !isBoostingMemory else { return }
        isBoostingMemory = true
        boostResultPositive = false
        boostResultText = deepPurge ? "正在执行深度缓存释放 (purge)..." : "正在温和整理闲置内存..."

        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let res = deepPurge ? MemoryManager.performDeepPurge() : MemoryManager.performGentleBoost()
            let updatedStats = MemoryManager.readMemoryStats(includeTopProcesses: true)
            DispatchQueue.main.async {
                guard let self = self else { return }
                self.isBoostingMemory = false
                self.memoryStats = updatedStats
                self.boostResultText = res.message
                self.boostResultPositive = true
                self.onStatusAppearanceChanged?()
            }
        }
    }

    // MARK: - Menu Bar Summary Text

    var menuBarCompactTitle: String {
        switch config.menuBarMode {
        case .iconOnly:
            return ""
        case .iconAndQuota:
            let cOk = codexSnap.success && codexSnap.primaryDisplayPct >= 0
            let aOk = agySnap.success && agySnap.primaryDisplayPct >= 0
            if cOk && aOk {
                return " \(Formatters.formatCompactPct(codexSnap.primaryDisplayPct))·\(Formatters.formatCompactPct(agySnap.primaryDisplayPct))"
            } else if cOk {
                return " \(Formatters.formatCompactPct(codexSnap.primaryDisplayPct))"
            } else if aOk {
                return " \(Formatters.formatCompactPct(agySnap.primaryDisplayPct))"
            }
            return ""
        case .iconQuotaRam:
            let cOk = codexSnap.success && codexSnap.primaryDisplayPct >= 0
            let aOk = agySnap.success && agySnap.primaryDisplayPct >= 0
            var parts: [String] = []
            if cOk { parts.append("C\(Int(codexSnap.primaryDisplayPct.rounded()))") }
            if aOk { parts.append("A\(Int(agySnap.primaryDisplayPct.rounded()))") }
            parts.append("\(Int(memoryStats.usedPercent.rounded()))%")
            return " " + parts.joined(separator: "·")
        }
    }

    // MARK: - Launch at Login (User LaunchAgent)

    private static var launchAgentURL: URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/LaunchAgents/com.jyins.illuminate.plist")
    }

    static func isLaunchAgentInstalled() -> Bool {
        FileManager.default.fileExists(atPath: launchAgentURL.path)
    }

    static func setLaunchAgent(enabled: Bool) {
        let fm = FileManager.default
        let url = launchAgentURL
        if !enabled {
            try? fm.removeItem(at: url)
            return
        }

        guard let execPath = Bundle.main.executablePath else { return }
        let dir = url.deletingLastPathComponent()
        try? fm.createDirectory(at: dir, withIntermediateDirectories: true)

        let plist: [String: Any] = [
            "Label": "com.jyins.illuminate",
            "ProgramArguments": [execPath],
            "RunAtLoad": true,
            "KeepAlive": false
        ]
        if let data = try? PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0) {
            try? data.write(to: url, options: .atomic)
        }
    }

    // MARK: - Cleanup

    func cleanupForExit() {
        uiTimer?.invalidate()
        quotaTimer?.invalidate()
        screenManager.exitBlackout()
        screenManager.unregisterHotkey()
        powerManager.releaseAll()
    }
}
