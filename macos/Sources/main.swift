import Foundation
import AppKit
import SwiftUI

// MARK: - Single-Instance & CLI Diagnostics

private let illuminateReopenNotification = Notification.Name("com.jyins.illuminate.reopenMainWindow")

private func runCheckQuotasCLI() {
    let codex = QuotaService.fetchCodexQuota()
    let agy = QuotaService.fetchAntigravityQuota()
    let mem = MemoryManager.readMemoryStats(includeTopProcesses: true)

    let report = """
    Codex: Success=\(codex.success) Title=\(codex.providerTitle) Weekly=\(Formatters.formatPct(codex.weeklyRemainingPct)) 5h=\(Formatters.formatPct(codex.fiveHourRemainingPct)) Reset=\(Formatters.formatResetCountdown(codex.weeklyResetDate)) Binary=\(codex.resolvedBinaryPath ?? "none") Err=\(codex.errorMessage ?? "")
    Antigravity: Success=\(agy.success) Title=\(agy.providerTitle) Weekly=\(Formatters.formatPct(agy.weeklyRemainingPct)) 5h=\(Formatters.formatPct(agy.fiveHourRemainingPct)) 3PWeekly=\(Formatters.formatPct(agy.secondaryWeeklyRemainingPct)) Reset=\(Formatters.formatResetCountdown(agy.weeklyResetDate)) Binary=\(agy.resolvedBinaryPath ?? "none") Err=\(agy.errorMessage ?? "")
    Memory: Used=\(String(format: "%.2f", mem.usedGB))/\(String(format: "%.0f", mem.totalGB))GB (\(Int(mem.usedPercent.rounded()))%) Swap=\(String(format: "%.2f", mem.swapUsedGB))GB Pressure=\(mem.pressureLevel.label) Top=\(mem.topProcesses.prefix(3).map { "\($0.name):\($0.formattedSize)" }.joined(separator: ", "))
    """
    print(report)
}

// MARK: - AppDelegate

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    private var appState: AppState!
    private var statusBarController: StatusBarController!
    private var mainWindow: NSWindow?

    func applicationDidFinishLaunching(_ notification: Notification) {
        // Enforce single instance by bundle identifier
        if let bundleID = Bundle.main.bundleIdentifier {
            let others = NSRunningApplication.runningApplications(withBundleIdentifier: bundleID)
                .filter { $0.processIdentifier != ProcessInfo.processInfo.processIdentifier }
            if !others.isEmpty {
                DistributedNotificationCenter.default().post(name: illuminateReopenNotification, object: nil)
                NSApp.terminate(nil)
                return
            }
        }

        // Keep app tucked cleanly in the menu bar (no Dock clutter)
        NSApp.setActivationPolicy(.accessory)

        appState = AppState()
        statusBarController = StatusBarController(state: appState)

        appState.onOpenMainWindow = { [weak self] in
            self?.showMainWindow()
        }
        appState.onQuitRequested = { [weak self] in
            self?.quitApplication()
        }

        // Listen for second-launch activation requests
        DistributedNotificationCenter.default().addObserver(
            forName: illuminateReopenNotification,
            object: nil,
            queue: .main
        ) { [weak self] _ in
            Task { @MainActor in
                self?.showMainWindow()
            }
        }

        // Launch cleanly into the menu bar; pass --show-window if user wants dashboard immediately
        if CommandLine.arguments.contains("--show-window") {
            showMainWindow()
        }
    }

    func showMainWindow() {
        if mainWindow == nil {
            let rootView = MainWindowView(
                state: appState,
                onHideToMenuBar: { [weak self] in
                    self?.mainWindow?.orderOut(nil)
                },
                onQuit: { [weak self] in
                    self?.quitApplication()
                }
            )
            let hc = NSHostingController(rootView: rootView)
            let win = NSWindow(
                contentRect: NSRect(x: 0, y: 0, width: 446, height: 740),
                styleMask: [.titled, .closable, .miniaturizable],
                backing: .buffered,
                defer: false
            )
            win.title = "Illuminate"
            win.titlebarAppearsTransparent = true
            win.backgroundColor = Theme.nsBgDeep
            win.isReleasedWhenClosed = false
            win.contentViewController = hc
            win.delegate = self
            win.center()
            mainWindow = win
        }

        NSApp.activate(ignoringOtherApps: true)
        mainWindow?.makeKeyAndOrderFront(nil)
    }

    func windowShouldClose(_ sender: NSWindow) -> Bool {
        // Clicking the red close button tucks Illuminate cleanly into the menu bar
        sender.orderOut(nil)
        return false
    }

    func quitApplication() {
        appState.cleanupForExit()
        NSApp.terminate(nil)
    }

    func applicationWillTerminate(_ notification: Notification) {
        appState?.cleanupForExit()
    }
}

// MARK: - Main Entry

if CommandLine.arguments.contains("--check-quotas") {
    runCheckQuotasCLI()
    exit(0)
}

MainActor.assumeIsolated {
    let app = NSApplication.shared
    let delegate = AppDelegate()
    app.delegate = delegate
    app.run()
}
