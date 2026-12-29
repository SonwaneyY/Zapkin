// When to speak up and what to say. The same rules as the Windows app (windows/reminder.cs). No windows in here.
import Foundation

struct Levels: Equatable {
    let unplugAt: [Int], repeatMinutes: [Int], plugInAt: [Int] // lowest first, in order, highest first
    static let normal = Levels([95, 100], [2, 5, 5, 10], [20, 10])!

    // nil if the levels do not work together
    init?(_ unplug: [Int], _ again: [Int], _ plugIn: [Int]) {
        let high = Set(unplug).sorted(), low = Set(plugIn).sorted(by: >)
        guard let firstHigh = high.first, let firstLow = low.first, !again.isEmpty, firstLow < firstHigh else { return nil }
        guard (high + low).allSatisfy({ $0 >= 1 && $0 <= 100 }), again.allSatisfy({ $0 >= 1 && $0 <= 1440 }) else { return nil }
        unplugAt = high; repeatMinutes = again; plugInAt = low
    }

    // The saved levels, or the normal ones if there are none or they make no sense
    static func load() -> Levels {
        let saved = UserDefaults.standard
        guard let unplug = saved.array(forKey: "UnplugAt") as? [Int], let again = saved.array(forKey: "RepeatMinutes") as? [Int],
              let plugIn = saved.array(forKey: "PlugInAt") as? [Int] else { return normal }
        return Levels(unplug, again, plugIn) ?? normal
    }
    func save() {
        let saved = UserDefaults.standard
        saved.set(unplugAt, forKey: "UnplugAt"); saved.set(repeatMinutes, forKey: "RepeatMinutes"); saved.set(plugInAt, forKey: "PlugInAt")
    }
}

struct Stage {
    let name: String, mood: Mood, line: String, thanks: String

    // From index 4 on: still plugged in when full, firmer each time
    static let all = [
        Stage(name: "Low", mood: .meh, line: "", thanks: "Nice one. Thanks, buddy."),
        Stage(name: "Very low", mood: .worried, line: "This is it. Time to plug me in.", thanks: "Great save. I owe you one."),
        Stage(name: "Nearly full", mood: .beam, line: "Almost there, buddy.", thanks: "Nice timing, buddy."),
        Stage(name: "Full", mood: .bliss, line: "Fully charged. Unplug now.", thanks: "Great job. We're good to go."),
        Stage(name: "Overdue 1", mood: .meh, line: "I'm full, buddy. You can unplug me.", thanks: "There we go. Thanks, buddy."),
        Stage(name: "Overdue 2", mood: .worried, line: "I've been full for a while. Please unplug me.", thanks: "Much better. Nice one."),
        Stage(name: "Overdue 3", mood: .cross, line: "This is wearing me out. Unplug me.", thanks: "Good call. No hard feelings."),
        Stage(name: "Overdue 4", mood: .panic, line: "You're shortening my life. Unplug me now.", thanks: "Phew. Thanks for coming back, buddy."),
    ]

    static func line(_ stage: Int, _ percent: Int, _ secondsLeft: Int) -> String {
        if stage == 0 { return lowLine(secondsLeft) }
        return stage == 3 && percent < 100 ? "That's enough charge. Unplug now." : all[stage].line
    }
    // Uses the Mac's own estimate of the time left, when it has one
    static func lowLine(_ secondsLeft: Int) -> String {
        if secondsLeft <= 0 { return "I'm running low. Time to find the charger." }
        let minutes = Int((Double(secondsLeft) / 300).rounded(.toNearestOrEven)) * 5
        if minutes < 5 { return "Only a few minutes left on this charge." }
        if minutes < 90 { return "About \(minutes) minutes left on this charge." }
        return "About \(Int((Double(minutes) / 60).rounded(.toNearestOrEven))) hours left on this charge."
    }
}

// How a visit ended: nobody reacted, he was clicked, the charger changed, or the app stopped it
enum Ending { case ignored, dismissed, done, stopped }

// Keeps track of what was already said. Each level comes once per charge or discharge. Times are in seconds.
final class Reminder {
    private var unplugMark = 0, repeats = 0, snoozes = 0, plugInMark = 101
    private var due: Double? = nil
    private var thanks: String? = nil
    private var thanksWhenPlugged = false

    // The stage that is due now, or nil
    func step(_ percent: Int, _ plugged: Bool, _ now: Double, _ levels: Levels) -> Int? {
        let firstUnplug = levels.unplugAt[0], full = levels.unplugAt[levels.unplugAt.count - 1]
        let firstPlugIn = levels.plugInAt[0], lowest = levels.plugInAt[levels.plugInAt.count - 1]
        if !plugged || percent < firstUnplug { unplugMark = 0; repeats = 0; snoozes = 0; due = nil }
        if plugged || percent > firstPlugIn { plugInMark = 101 }

        if !plugged {
            var low = 0
            for n in levels.plugInAt { if n >= percent { low = n } }
            if low == 0 || low >= plugInMark { return nil }
            plugInMark = low
            return low == lowest ? 1 : 0
        }
        var mark = 0
        for n in levels.unplugAt { if n <= percent { mark = n } }
        if mark > unplugMark {
            unplugMark = mark
            if mark != full { return 2 }
            due = now + Double(levels.repeatMinutes[0] * 60)
            return 3
        }
        guard let time = due else { return nil }
        if now < time { return nil }
        repeats += 1 // the last gap and the last message keep repeating
        due = now + Double(levels.repeatMinutes[min(repeats, levels.repeatMinutes.count - 1)] * 60)
        return min(3 + repeats, 7)
    }

    // How long a click would snooze: 10 minutes, then 20, 30... Before full there is no snooze, only the next level.
    func snoozeMinutes(_ stage: Int) -> Int { return stage >= 3 ? 10 * (snoozes + 1) : 0 }

    // Takes in how a visit ended
    func complete(_ stage: Int, _ ending: Ending, _ plugged: Bool, _ now: Double) {
        thanks = nil
        if ending == .ignored { thanks = Stage.all[stage].thanks; thanksWhenPlugged = !plugged }
        if ending == .dismissed && stage >= 3 { due = now + Double(snoozeMinutes(stage) * 60); snoozes += 1 }
    }

    // The thank-you that is due when the charger changes after a visit has ended, or nil
    func takeThanks(_ plugged: Bool) -> String? {
        if thanks == nil || plugged != thanksWhenPlugged { return nil }
        let text = thanks
        thanks = nil
        return text
    }
    var thanksWaiting: Bool { return thanks != nil }
}
