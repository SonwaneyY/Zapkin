// The app: lives in the menu bar and shows Zapkin when it is time to plug in or unplug.
import AppKit
import CoreServices
import IOKit.ps
import ServiceManagement

struct Battery {
    let percent: Int, plugged: Bool, charging: Bool, secondsLeft: Int

    // The battery right now, or nil if there is none
    static func read() -> Battery? {
        guard let info = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(),
              let sources = IOPSCopyPowerSourcesList(info)?.takeRetainedValue() as? [CFTypeRef] else { return nil }
        for source in sources {
            guard let facts = IOPSGetPowerSourceDescription(info, source)?.takeUnretainedValue() as? [String: Any],
                  let kind = facts[kIOPSTypeKey] as? String, kind == kIOPSInternalBatteryType,
                  let now = facts[kIOPSCurrentCapacityKey] as? Int, let full = facts[kIOPSMaxCapacityKey] as? Int, full > 0 else { continue }
            let minutes = facts[kIOPSTimeToEmptyKey] as? Int ?? -1 // below 1 means the Mac has no estimate yet
            return Battery(percent: Int((Double(now) * 100 / Double(full)).rounded()),
                           plugged: (facts[kIOPSPowerSourceStateKey] as? String) == kIOPSACPowerValue,
                           charging: facts[kIOPSIsChargingKey] as? Bool ?? false, secondsLeft: minutes * 60)
        }
        return nil
    }
}

@main
struct Main {
    @MainActor static let delegate = AppDelegate()
    @MainActor static func main() {
        let app = NSApplication.shared
        app.delegate = delegate
        app.setActivationPolicy(.accessory) // no Dock icon
        app.run()
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    static let name = Bundle.main.object(forInfoDictionaryKey: "CFBundleName") as? String ?? "Zapkin"

    private var icon: NSStatusItem? = nil, window: SettingsWindow? = nil, visit: Visit? = nil, timer: Timer? = nil
    private var awake: NSObjectProtocol? = nil
    private var levels = Levels.load(), reminder = Reminder()

    func applicationDidFinishLaunching(_ notification: Notification) {
        let place = Bundle.main.bundlePath
        if place.hasPrefix("/Volumes/") || place.contains("/AppTranslocation/") {
            let alert = NSAlert()
            alert.messageText = "Move \(AppDelegate.name) to Applications first"
            alert.informativeText = "I can't work from in here. Drag me into the Applications folder, then open me from there."
            NSApp.activate(ignoringOtherApps: true)
            alert.runModal()
            NSApp.terminate(nil)
            return
        }
        makeMenu()
        if UserDefaults.standard.object(forKey: "On") == nil { _ = setOn(true) } // first start
        let event = NSAppleEventManager.shared().currentAppleEvent
        let atLogin = event?.eventID == AEEventID(kAEOpenApplication)
            && event?.paramDescriptor(forKeyword: AEKeyword(keyAEPropData))?.enumCodeValue == OSType(keyAELaunchedAsLogInItem)
        if atLogin && !on { NSApp.terminate(nil); return }
        if on { start() }
        if !atLogin { openWindow() }
    }

    func applicationWillTerminate(_ notification: Notification) { window?.finish() }

    // Opening the app again while it runs shows the settings
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool { openWindow(); return false }

    // Cmd+W and Cmd+Q work in the settings window, even though the app has no menu bar of its own
    private func makeMenu() {
        let main = NSMenu(), holder = NSMenuItem(), menu = NSMenu()
        menu.addItem(withTitle: "Close Window", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        menu.addItem(withTitle: "Quit \(AppDelegate.name)", action: #selector(quit), keyEquivalent: "q").target = self
        holder.submenu = menu
        main.addItem(holder)
        NSApp.mainMenu = main
    }

    private func start() {
        reminder = Reminder(); levels = Levels.load()
        if icon == nil {
            let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength), menu = NSMenu()
            menu.addItem(withTitle: "Manage", action: #selector(openWindow), keyEquivalent: "").target = self
            menu.addItem(withTitle: "Quit", action: #selector(quit), keyEquivalent: "").target = self
            item.button?.image = AppDelegate.face()
            item.button?.setAccessibilityLabel(AppDelegate.name)
            item.menu = menu
            icon = item
        }
        // Without this, macOS slows down apps that show no window, and reminders would come late. The Mac can still go to sleep.
        if awake == nil { awake = ProcessInfo.processInfo.beginActivity(options: .userInitiatedAllowingIdleSystemSleep, reason: "Watching the battery") }
        check(after: 1)
    }
    private func pause() {
        timer?.invalidate(); timer = nil
        visit?.stop()
        if let token = awake { ProcessInfo.processInfo.endActivity(token); awake = nil }
        if let item = icon { NSStatusBar.system.removeStatusItem(item); icon = nil }
    }
    @objc private func quit() { NSApp.terminate(nil) } // starts again at the next sign-in

    // His face for the menu bar
    private static func face() -> NSImage {
        return NSImage(size: NSSize(width: 18, height: 18), flipped: true) { _ in
            guard let g = NSGraphicsContext.current?.cgContext else { return false }
            g.translateBy(x: 9, y: 17.5)
            g.scaleBy(x: 0.55, y: 0.55)
            Figure.draw(g, 100, .beam, 0, 0, Pose())
            return true
        }
    }

    // --- For the settings window ---

    // On means: starts when you sign in, and reminds while it runs
    var on: Bool { return UserDefaults.standard.bool(forKey: "On") }

    // Returns what to tell the user
    func setOn(_ value: Bool) -> String {
        UserDefaults.standard.set(value, forKey: "On")
        let login = SMAppService.mainApp
        if !value { try? login.unregister(); return "I'm resting. No reminders." }
        try? login.register()
        return login.status == .enabled ? "I'll start when you sign in" : "To start when you sign in, I need a yes in System Settings > General > Login Items"
    }
    func turn(_ value: Bool) -> String {
        let note = setOn(value)
        if value { start() } else { pause() }
        return note
    }
    func use(_ latest: Levels) { latest.save(); levels = latest; reminder = Reminder() }
    func preview(_ stage: Int, _ percent: Int) -> Bool {
        if visit != nil { return false }
        let left = Battery.read()?.secondsLeft ?? -1 // no estimate while plugged in, so the preview uses 40 minutes
        come(stage, percent, left > 0 ? left : 2400, stage >= 3 ? 10 : 0, Stage.thanks(stage)) { _ in }
        return true
    }

    @objc private func openWindow() {
        if window == nil {
            window = SettingsWindow(self) { [weak self] in
                guard let self = self else { return }
                self.window = nil
                if !self.on { NSApp.terminate(nil) } // nothing left to do
            }
        }
        window?.bringForward()
    }

    // --- Reminders ---

    private func check(after seconds: Double) {
        timer?.invalidate()
        guard on else { timer = nil; return }
        let next = Timer(timeInterval: seconds, target: self, selector: #selector(look), userInfo: nil, repeats: false)
        next.tolerance = seconds / 10 // lets the Mac group it with other work
        RunLoop.main.add(next, forMode: .common)
        timer = next
    }

    // Nobody sees a reminder on the lock screen, with the screen off or behind another user, so they wait
    private var watched: Bool {
        guard let session = CGSessionCopyCurrentDictionary() as? [String: Any] else { return false }
        if session["CGSSessionScreenIsLocked"] as? Bool == true { return false }
        if session["kCGSSessionOnConsoleKey"] as? Bool == false { return false }
        return CGDisplayIsAsleep(CGMainDisplayID()) == 0
    }

    @objc private func look() {
        // Look more often while a thank-you is waiting, so it comes right after the charger changes
        defer { if visit == nil { check(after: reminder.thanksWaiting ? 2 : 15) } }
        guard visit == nil, watched, let battery = Battery.read() else { return }
        if let thanks = reminder.takeThanks(battery.plugged) {
            come(thanks, .happy, battery.percent, nil, nil) { _ in }
            return
        }
        let asked = reminder
        guard let stage = asked.step(battery.percent, battery.plugged, Date().timeIntervalSinceReferenceDate, levels) else { return }
        let thanks = Stage.thanks(stage)
        come(stage, battery.percent, battery.secondsLeft, asked.snoozeMinutes(stage), thanks) { ending in
            asked.complete(stage, ending, thanks, battery.plugged, Date().timeIntervalSinceReferenceDate)
        }
    }

    private func come(_ stage: Int, _ percent: Int, _ secondsLeft: Int, _ snooze: Int, _ thanks: String, _ finished: @escaping (Ending) -> Void) {
        come(Stage.line(stage, percent, secondsLeft), Stage.all[stage].mood, percent, thanks,
             snooze > 0 ? Stage.snoozeLine(snooze) : nil, finished)
    }
    private func come(_ line: String, _ mood: Mood, _ percent: Int, _ thanks: String?, _ snooze: String?, _ finished: @escaping (Ending) -> Void) {
        NSSound(named: "Pop")?.play()
        visit = Visit(line: line, mood: mood, percent: percent, thanks: thanks, snooze: snooze, anchor: icon?.button?.window?.frame) { [weak self] ending in
            self?.visit = nil
            finished(ending)
            self?.check(after: 2)
        }
    }
}

func color(_ argb: UInt32) -> NSColor {
    return NSColor(srgbRed: CGFloat((argb >> 16) & 255) / 255, green: CGFloat((argb >> 8) & 255) / 255, blue: CGFloat(argb & 255) / 255, alpha: 1)
}
