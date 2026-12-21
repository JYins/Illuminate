import Foundation
import IOKit
import IOKit.pwr_mgt

/// Manages macOS IOKit power assertions to prevent system and display idle sleep,
/// and supports putting displays into hardware sleep while keeping the system awake.
final class PowerManager {
    private var systemAssertionID: IOPMAssertionID = 0
    private var displayAssertionID: IOPMAssertionID = 0
    private var hasSystemAssertion = false
    private var hasDisplayAssertion = false

    func apply(keepAwake: Bool, allowDisplaySleep: Bool = false) {
        if keepAwake {
            ensureSystemAssertion()
            if allowDisplaySleep {
                releaseDisplayAssertion()
            } else {
                ensureDisplayAssertion()
            }
        } else {
            releaseAll()
        }
    }

    private func ensureSystemAssertion() {
        guard !hasSystemAssertion else { return }
        var id: IOPMAssertionID = 0
        let reason = "Illuminate: Keeping Mac awake during vibecoding / background tasks" as CFString
        let res = IOPMAssertionCreateWithName(
            kIOPMAssertionTypePreventUserIdleSystemSleep as CFString,
            IOPMAssertionLevel(kIOPMAssertionLevelOn),
            reason,
            &id
        )
        if res == kIOReturnSuccess {
            systemAssertionID = id
            hasSystemAssertion = true
        }
    }

    private func ensureDisplayAssertion() {
        guard !hasDisplayAssertion else { return }
        var id: IOPMAssertionID = 0
        let reason = "Illuminate: Preventing display sleep and screen lock" as CFString
        let res = IOPMAssertionCreateWithName(
            kIOPMAssertionTypePreventUserIdleDisplaySleep as CFString,
            IOPMAssertionLevel(kIOPMAssertionLevelOn),
            reason,
            &id
        )
        if res == kIOReturnSuccess {
            displayAssertionID = id
            hasDisplayAssertion = true
        }
    }

    private func releaseSystemAssertion() {
        guard hasSystemAssertion else { return }
        IOPMAssertionRelease(systemAssertionID)
        systemAssertionID = 0
        hasSystemAssertion = false
    }

    private func releaseDisplayAssertion() {
        guard hasDisplayAssertion else { return }
        IOPMAssertionRelease(displayAssertionID)
        displayAssertionID = 0
        hasDisplayAssertion = false
    }

    func releaseAll() {
        releaseDisplayAssertion()
        releaseSystemAssertion()
    }

    /// Triggers native macOS hardware display sleep while keeping system sleep assertion active.
    func sleepDisplayNow(keepSystemAwake: Bool) {
        if keepSystemAwake {
            ensureSystemAssertion()
        }
        releaseDisplayAssertion()

        // Prefer IODisplayWrangler IORequestIdle, fall back to pmset displaysleepnow
        let reg = IORegistryEntryFromPath(kIOMainPortDefault, "IOService:/IOResources/IODisplayWrangler")
        if reg != 0 {
            let kr = IORegistryEntrySetCFProperty(reg, "IORequestIdle" as CFString, kCFBooleanTrue)
            IOObjectRelease(reg)
            if kr == KERN_SUCCESS {
                return
            }
        }

        let task = Process()
        task.executableURL = URL(fileURLWithPath: "/usr/bin/pmset")
        task.arguments = ["displaysleepnow"]
        try? task.run()
    }

    deinit {
        releaseAll()
    }
}
