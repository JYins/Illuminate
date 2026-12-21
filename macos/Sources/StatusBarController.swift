import Foundation
import AppKit
import SwiftUI

// MARK: - Hover-Aware Overlay View on NSStatusBarButton

private final class StatusHoverOverlayView: NSView {
    var onHoverEntered: (() -> Void)?
    var onHoverExited: (() -> Void)?
    var onLeftClick: (() -> Void)?
    var onRightClick: (() -> Void)?

    private var trackingArea: NSTrackingArea?

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let existing = trackingArea {
            removeTrackingArea(existing)
        }
        let area = NSTrackingArea(
            rect: .zero,
            options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect],
            owner: self,
            userInfo: nil
        )
        addTrackingArea(area)
        trackingArea = area
    }

    override func mouseEntered(with event: NSEvent) {
        onHoverEntered?()
    }

    override func mouseExited(with event: NSEvent) {
        onHoverExited?()
    }

    override func mouseDown(with event: NSEvent) {
        if event.modifierFlags.contains(.control) {
            onRightClick?()
        } else {
            onLeftClick?()
        }
    }

    override func rightMouseDown(with event: NSEvent) {
        onRightClick?()
    }
}

// MARK: - Non-Activating Floating Hover Preview Panel

private final class HoverPreviewPanel: NSPanel {
    var onEscape: (() -> Void)?

    init(contentViewController: NSViewController) {
        super.init(
            contentRect: NSRect(x: 0, y: 0, width: 344, height: 420),
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        self.contentViewController = contentViewController
        self.isOpaque = false
        self.backgroundColor = .clear
        self.hasShadow = true
        self.level = .statusBar
        self.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient, .ignoresCycle]
        self.isMovable = false
        self.hidesOnDeactivate = false
        self.becomesKeyOnlyIfNeeded = false
        self.isReleasedWhenClosed = false
    }

    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }

    override func keyDown(with event: NSEvent) {
        if event.keyCode == 53 { // Esc
            onEscape?()
        } else {
            super.keyDown(with: event)
        }
    }
}

// MARK: - Menu Bar Controller with Hover-to-Preview & Click-to-Pin

@MainActor
final class StatusBarController: NSObject {
    private let state: AppState
    private let statusItem: NSStatusItem
    private let hoverOverlay: StatusHoverOverlayView
    private var previewPanel: HoverPreviewPanel?
    private var hostingController: NSHostingController<PopoverView>?

    private var isPanelPinned = false
    private var hoverOpenWorkItem: DispatchWorkItem?
    private var hoverCloseTimer: Timer?
    private var mouseOutsideSince: Date?
    private var globalClickMonitor: Any?
    private var localClickMonitor: Any?

    init(state: AppState) {
        self.state = state
        self.statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        self.hoverOverlay = StatusHoverOverlayView(frame: .zero)
        super.init()

        configureStatusButton()
        configurePreviewPanel()
        updateStatusItemAppearance()

        state.onStatusAppearanceChanged = { [weak self] in
            self?.updateStatusItemAppearance()
        }
    }

    private func configureStatusButton() {
        guard let button = statusItem.button else { return }
        button.imagePosition = .imageLeading
        button.font = NSFont.monospacedDigitSystemFont(ofSize: 11.5, weight: .medium)

        hoverOverlay.autoresizingMask = [.width, .height]
        hoverOverlay.frame = button.bounds
        hoverOverlay.onHoverEntered = { [weak self] in
            self?.handleButtonMouseEntered()
        }
        hoverOverlay.onHoverExited = { [weak self] in
            self?.handleButtonMouseExited()
        }
        hoverOverlay.onLeftClick = { [weak self] in
            self?.handleButtonLeftClick()
        }
        hoverOverlay.onRightClick = { [weak self] in
            self?.showContextMenu()
        }
        button.addSubview(hoverOverlay)
    }

    private func configurePreviewPanel() {
        let view = PopoverView(
            state: state,
            onRequestClose: { [weak self] in
                self?.hidePanel(animated: true)
            },
            onOpenMainWindow: { [weak self] in
                self?.hidePanel(animated: false)
                self?.state.onOpenMainWindow?()
            }
        )
        let hc = NSHostingController(rootView: view)
        self.hostingController = hc

        let panel = HoverPreviewPanel(contentViewController: hc)
        panel.onEscape = { [weak self] in
            self?.hidePanel(animated: true)
        }
        self.previewPanel = panel
    }

    // MARK: - Status Icon Drawing

    func updateStatusItemAppearance() {
        guard let button = statusItem.button else { return }
        button.image = makeMenuBarBulbIcon(awake: state.keepAwake)
        button.title = state.menuBarCompactTitle
        hoverOverlay.frame = button.bounds
        DispatchQueue.main.async { [weak self, weak button] in
            guard let self = self, let button = button else { return }
            self.hoverOverlay.frame = button.bounds
        }

        // Native tooltip fallback when hover preview is disabled
        let cPct = (state.codexSnap.success && state.codexSnap.primaryDisplayPct >= 0)
            ? Formatters.formatPct(state.codexSnap.primaryDisplayPct) : "--"
        let aPct = (state.agySnap.success && state.agySnap.primaryDisplayPct >= 0)
            ? Formatters.formatPct(state.agySnap.primaryDisplayPct) : "--"
        let awakeTag = state.keepAwake ? "防休眠中" : "已暂停"
        button.toolTip = state.config.hoverPreviewEnabled
            ? nil
            : "Illuminate (\(awakeTag)) | Codex \(cPct) · AGY \(aPct) · RAM \(Int(state.memoryStats.usedPercent.rounded()))%"
    }

    private func makeMenuBarBulbIcon(awake: Bool) -> NSImage {
        let size = NSSize(width: 18, height: 18)
        let img = NSImage(size: size, flipped: false) { _ in
            NSGraphicsContext.current?.imageInterpolation = .high

            if awake {
                // Warm golden rays around glowing bulb
                let rayColor = NSColor(red: 251/255, green: 191/255, blue: 36/255, alpha: 0.95)
                rayColor.setStroke()
                let rayAngles: [CGFloat] = [-15, 25, 65, 90, 115, 155, 195]
                for deg in rayAngles {
                    let rad = deg * .pi / 180.0
                    let r1: CGFloat = 6.2
                    let r2: CGFloat = 8.1
                    let cx: CGFloat = 9.0
                    let cy: CGFloat = 10.2
                    let p = NSBezierPath()
                    p.lineWidth = 1.25
                    p.lineCapStyle = .round
                    p.move(to: NSPoint(x: cx + cos(rad) * r1, y: cy + sin(rad) * r1))
                    p.line(to: NSPoint(x: cx + cos(rad) * r2, y: cy + sin(rad) * r2))
                    p.stroke()
                }

                // Glowing bulb body
                let bulbRect = NSRect(x: 4.5, y: 5.7, width: 9.0, height: 9.0)
                let bulbPath = NSBezierPath(ovalIn: bulbRect)
                NSColor(red: 253/255, green: 224/255, blue: 71/255, alpha: 1.0).setFill()
                bulbPath.fill()

                // Highlight glint
                NSColor(white: 1.0, alpha: 0.65).setFill()
                NSBezierPath(ovalIn: NSRect(x: 6.4, y: 10.8, width: 2.2, height: 2.2)).fill()

                // Neck & base
                NSColor(red: 245/255, green: 158/255, blue: 11/255, alpha: 1.0).setFill()
                NSBezierPath(roundedRect: NSRect(x: 6.8, y: 4.0, width: 4.4, height: 2.3), xRadius: 0.7, yRadius: 0.7).fill()

                NSColor(red: 203/255, green: 213/255, blue: 225/255, alpha: 0.95).setFill()
                NSBezierPath(roundedRect: NSRect(x: 7.2, y: 2.0, width: 3.6, height: 1.5), xRadius: 0.7, yRadius: 0.7).fill()
            } else {
                // Muted template outline bulb when keep-awake is paused
                NSColor.labelColor.withAlphaComponent(0.65).setStroke()
                let bulb = NSBezierPath(ovalIn: NSRect(x: 4.8, y: 6.0, width: 8.4, height: 8.4))
                bulb.lineWidth = 1.4
                bulb.stroke()

                let base = NSBezierPath(roundedRect: NSRect(x: 7.0, y: 2.6, width: 4.0, height: 2.6), xRadius: 0.9, yRadius: 0.9)
                base.lineWidth = 1.2
                base.stroke()
            }
            return true
        }
        img.isTemplate = !awake
        return img
    }

    // MARK: - Hover & Click State Machine

    private func handleButtonMouseEntered() {
        guard state.config.hoverPreviewEnabled else { return }
        mouseOutsideSince = nil

        // If already visible, just keep it open
        if let panel = previewPanel, panel.isVisible {
            return
        }

        hoverOpenWorkItem?.cancel()
        let work = DispatchWorkItem { [weak self] in
            guard let self = self else { return }
            guard self.state.config.hoverPreviewEnabled else { return }
            if self.isMouseOverStatusButton() {
                self.showPanel(pinned: false)
            }
        }
        hoverOpenWorkItem = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.11, execute: work)
    }

    private func handleButtonMouseExited() {
        hoverOpenWorkItem?.cancel()
        hoverOpenWorkItem = nil
        // Actual close is handled smoothly by the hover watch timer so moving down into the panel never flickers
    }

    private func handleButtonLeftClick() {
        hoverOpenWorkItem?.cancel()
        hoverOpenWorkItem = nil

        if let panel = previewPanel, panel.isVisible && isPanelPinned {
            hidePanel(animated: true)
        } else {
            showPanel(pinned: true)
        }
    }

    func showPanel(pinned: Bool) {
        guard let panel = previewPanel, let button = statusItem.button, let buttonWin = button.window else { return }
        isPanelPinned = pinned
        mouseOutsideSince = nil

        // Compute ideal content size from SwiftUI hosting controller
        if let hc = hostingController {
            hc.view.layoutSubtreeIfNeeded()
            let fitting = hc.sizeThatFits(in: NSSize(width: 344, height: 640))
            let panelSize = NSSize(width: 344, height: max(320, min(600, fitting.height)))
            panel.setContentSize(panelSize)
        }

        // Anchor directly below the status bar icon, clamped to current screen bounds
        let buttonRectInWindow = button.convert(button.bounds, to: nil)
        let buttonScreenRect = buttonWin.convertToScreen(buttonRectInWindow)
        let screenFrame = buttonWin.screen?.visibleFrame ?? NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)

        let panelW = panel.frame.width
        let panelH = panel.frame.height
        var originX = buttonScreenRect.midX - panelW / 2.0
        originX = max(screenFrame.minX + 8, min(originX, screenFrame.maxX - panelW - 8))
        let originY = buttonScreenRect.minY - panelH - 6.0

        let wasVisible = panel.isVisible
        panel.setFrameOrigin(NSPoint(x: round(originX), y: round(originY)))

        if !wasVisible {
            panel.alphaValue = 0.0
            panel.orderFrontRegardless()
            NSAnimationContext.runAnimationGroup { ctx in
                ctx.duration = 0.14
                ctx.timingFunction = CAMediaTimingFunction(name: .easeOut)
                panel.animator().alphaValue = 1.0
            }
        } else {
            panel.orderFrontRegardless()
        }

        if pinned {
            stopHoverWatchTimer()
            installOutsideClickMonitors()
        } else {
            removeOutsideClickMonitors()
            startHoverWatchTimer()
        }
    }

    func hidePanel(animated: Bool) {
        hoverOpenWorkItem?.cancel()
        hoverOpenWorkItem = nil
        stopHoverWatchTimer()
        removeOutsideClickMonitors()
        isPanelPinned = false
        mouseOutsideSince = nil

        guard let panel = previewPanel, panel.isVisible else { return }
        if animated {
            NSAnimationContext.runAnimationGroup({ ctx in
                ctx.duration = 0.12
                panel.animator().alphaValue = 0.0
            }, completionHandler: {
                Task { @MainActor in
                    if panel.alphaValue <= 0.05 {
                        panel.orderOut(nil)
                        panel.alphaValue = 1.0
                    }
                }
            })
        } else {
            panel.orderOut(nil)
            panel.alphaValue = 1.0
        }
    }

    // MARK: - Smooth Hover Bridge & Auto-Dismiss

    private func startHoverWatchTimer() {
        stopHoverWatchTimer()
        let timer = Timer.scheduledTimer(withTimeInterval: 0.10, repeats: true) { [weak self] _ in
            Task { @MainActor in
                self?.checkHoverBounds()
            }
        }
        RunLoop.main.add(timer, forMode: .common)
        hoverCloseTimer = timer
    }

    private func stopHoverWatchTimer() {
        hoverCloseTimer?.invalidate()
        hoverCloseTimer = nil
    }

    private func checkHoverBounds() {
        guard !isPanelPinned, let panel = previewPanel, panel.isVisible else {
            stopHoverWatchTimer()
            return
        }

        let mouse = NSEvent.mouseLocation
        let inButton = isPointInStatusButton(mouse, padding: 6)
        let inPanel = panel.frame.insetBy(dx: -8, dy: -8).contains(mouse)
        let inBridge = isPointInBridge(mouse, panelFrame: panel.frame)

        if inButton || inPanel || inBridge {
            mouseOutsideSince = nil
        } else {
            if let since = mouseOutsideSince {
                if Date().timeIntervalSince(since) >= 0.28 {
                    hidePanel(animated: true)
                }
            } else {
                mouseOutsideSince = Date()
            }
        }
    }

    private func statusButtonScreenRect() -> NSRect? {
        guard let button = statusItem.button, let win = button.window else { return nil }
        return win.convertToScreen(button.convert(button.bounds, to: nil))
    }

    private func isMouseOverStatusButton() -> Bool {
        return isPointInStatusButton(NSEvent.mouseLocation, padding: 2)
    }

    private func isPointInStatusButton(_ point: NSPoint, padding: CGFloat) -> Bool {
        guard let rect = statusButtonScreenRect() else { return false }
        return rect.insetBy(dx: -padding, dy: -padding).contains(point)
    }

    private func isPointInBridge(_ point: NSPoint, panelFrame: NSRect) -> Bool {
        guard let btnRect = statusButtonScreenRect() else { return false }
        let bridgeMinX = min(btnRect.minX, panelFrame.minX)
        let bridgeMaxX = max(btnRect.maxX, panelFrame.maxX)
        let bridgeMinY = panelFrame.maxY - 2
        let bridgeMaxY = btnRect.minY + 4
        guard bridgeMaxY >= bridgeMinY else { return false }
        let bridge = NSRect(x: bridgeMinX, y: bridgeMinY, width: bridgeMaxX - bridgeMinX, height: bridgeMaxY - bridgeMinY)
        return bridge.contains(point)
    }

    // MARK: - Click-Outside Dismissal (When Pinned)

    private func installOutsideClickMonitors() {
        removeOutsideClickMonitors()
        globalClickMonitor = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in
            Task { @MainActor in
                guard let self = self, let panel = self.previewPanel, panel.isVisible else { return }
                let mouse = NSEvent.mouseLocation
                if !panel.frame.contains(mouse) && !self.isPointInStatusButton(mouse, padding: 2) {
                    self.hidePanel(animated: true)
                }
            }
        }
        localClickMonitor = NSEvent.addLocalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] event in
            guard let self = self, let panel = self.previewPanel, panel.isVisible else { return event }
            let mouse = NSEvent.mouseLocation
            if !panel.frame.contains(mouse) && !self.isPointInStatusButton(mouse, padding: 2) {
                self.hidePanel(animated: true)
            }
            return event
        }
    }

    private func removeOutsideClickMonitors() {
        if let m = globalClickMonitor {
            NSEvent.removeMonitor(m)
            globalClickMonitor = nil
        }
        if let m = localClickMonitor {
            NSEvent.removeMonitor(m)
            localClickMonitor = nil
        }
    }

    // MARK: - Native Right-Click Context Menu

    private func showContextMenu() {
        hidePanel(animated: false)
        let menu = NSMenu()

        let openItem = NSMenuItem(title: "打开主界面", action: #selector(menuOpenMain), keyEquivalent: "")
        openItem.target = self
        menu.addItem(openItem)

        menu.addItem(.separator())

        let cPct = (state.codexSnap.success && state.codexSnap.primaryDisplayPct >= 0)
            ? Formatters.formatPct(state.codexSnap.primaryDisplayPct) : "--"
        let aPct = (state.agySnap.success && state.agySnap.primaryDisplayPct >= 0)
            ? Formatters.formatPct(state.agySnap.primaryDisplayPct) : "--"
        let quotaInfo = NSMenuItem(title: "周剩余：Codex \(cPct) | AGY \(aPct)", action: nil, keyEquivalent: "")
        quotaInfo.isEnabled = false
        menu.addItem(quotaInfo)

        let refreshItem = NSMenuItem(title: "刷新 AI 周额度", action: #selector(menuRefreshQuotas), keyEquivalent: "r")
        refreshItem.target = self
        menu.addItem(refreshItem)

        menu.addItem(.separator())

        let awakeItem = NSMenuItem(
            title: state.keepAwake ? "防休眠：已开启" : "防休眠：已暂停",
            action: #selector(menuToggleAwake),
            keyEquivalent: ""
        )
        awakeItem.state = state.keepAwake ? .on : .off
        awakeItem.target = self
        menu.addItem(awakeItem)

        let blackoutItem = NSMenuItem(
            title: "立即息屏 (\(state.config.hotkeyDisplayName))",
            action: #selector(menuBlackout),
            keyEquivalent: ""
        )
        blackoutItem.target = self
        menu.addItem(blackoutItem)

        let boostItem = NSMenuItem(title: "一键温和清内存", action: #selector(menuBoostRam), keyEquivalent: "")
        boostItem.target = self
        menu.addItem(boostItem)

        let deepPurgeItem = NSMenuItem(title: "深度清理磁盘缓存 (purge)...", action: #selector(menuDeepPurge), keyEquivalent: "")
        deepPurgeItem.target = self
        menu.addItem(deepPurgeItem)

        menu.addItem(.separator())

        let quitItem = NSMenuItem(title: "彻底退出 (恢复自动休眠)", action: #selector(menuQuit), keyEquivalent: "q")
        quitItem.target = self
        menu.addItem(quitItem)

        statusItem.menu = menu
        statusItem.button?.performClick(nil)
        statusItem.menu = nil
    }

    @objc private func menuOpenMain() { state.onOpenMainWindow?() }
    @objc private func menuRefreshQuotas() { state.refreshQuotas() }
    @objc private func menuToggleAwake() { state.toggleKeepAwake() }
    @objc private func menuBlackout() { state.triggerScreenOffNow() }
    @objc private func menuBoostRam() { state.triggerMemoryBoost(deepPurge: false) }
    @objc private func menuDeepPurge() { state.triggerMemoryBoost(deepPurge: true) }
    @objc private func menuQuit() { state.onQuitRequested?() }
}
