// When to speak up and what to say. The same rules as the Windows app (windows/reminder.cs). No windows in here.
import Foundation

struct Levels: Equatable {
    let unplugAt: [Int], repeatMinutes: [Int], plugInAt: [Int] // lowest first, in order, highest first
    static let normal = Levels([100], [2, 5, 5, 10], [20])!

    // nil if the levels do not work together
    init?(_ unplug: [Int], _ again: [Int], _ plugIn: [Int]) {
        let high = Set(unplug).sorted(), low = Set(plugIn).sorted(by: >)
        guard let firstHigh = high.first, let firstLow = low.first, !again.isEmpty, firstLow < firstHigh else { return nil }
        guard (high + low).allSatisfy({ $0 >= 1 && $0 <= 100 }), again.allSatisfy({ $0 >= 1 && $0 <= 1440 }) else { return nil }
        unplugAt = high; repeatMinutes = again; plugInAt = low
    }

    // The stage for a level. The lowest plug-in level is the urgent one, unless it is the only one and not that low.
    func plugInStage(_ level: Int) -> Int { return level == plugInAt[plugInAt.count - 1] && (plugInAt.count > 1 || level <= 10) ? 1 : 0 }
    func unplugStage(_ level: Int) -> Int { return level == unplugAt[unplugAt.count - 1] ? 3 : 2 }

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
    let name: String, mood: Mood, lines: [String], thanks: [String]

    // Small, dry and a bit dramatic. Polite while you listen, theatrical when you do not, and he forgives you at once.
    // Charging is eating. He always says what to do when it matters. From index 4 on: still plugged in when full, firmer each time.
    static let all = [
        Stage(name: "Low", mood: .meh, lines: ["No pressure.", "I've had worse.", "Seen the charger?"], // comes after the time left
              thanks: ["Oh, that's the good stuff.", "Finally, dinner.", "Nice one. I was starving."]),
        Stage(name: "Very low", mood: .worried, lines: ["This is it. Time to plug me in.", "I can see the light. Plug me in.", "It's getting dark in here. Charger, please."],
              thanks: ["Great save. I owe you one.", "I knew you'd come. Mostly.", "Too close. Let's not do that again."]),
        Stage(name: "Nearly full", mood: .beam, lines: ["Almost there, buddy.", "Nearly full. Don't wander off.", "A few more sips and I'm done."],
              thanks: ["Nice timing.", "Leaving room for dessert. Smart.", "That'll do nicely."]),
        Stage(name: "Full", mood: .bliss, lines: ["I'm full. You can pull the plug.", "Fully charged. Unplug now.", "That was lovely. Unplug me, please."],
              thanks: ["Great job. We're good to go.", "Right on time. I'm impressed.", "Off we go."]),
        Stage(name: "Overdue 1", mood: .meh, lines: ["Still full over here. Just saying.", "Hello? You can unplug me now.", "You forgot about me, didn't you?"],
              thanks: ["There we go.", "No harm done.", "I'll pretend that was quick."]),
        Stage(name: "Overdue 2", mood: .worried, lines: ["I can't eat another bite. Unplug me.", "I've been full for a while. Please unplug me.", "I'm going to pop. Please unplug me."],
              thanks: ["Much better. I can breathe.", "Nice one. That was getting tight.", "I'll skip dinner tonight."]),
        Stage(name: "Overdue 3", mood: .cross, lines: ["I'm aging as we speak. Unplug me.", "This is wearing me out. Unplug me.", "We talked about this. Unplug me."],
              thanks: ["Good call. No hard feelings.", "Apology accepted.", "Fine. We're friends again."]),
        Stage(name: "Overdue 4", mood: .panic, lines: ["You're shortening my life. Unplug me now.", "Tell the charger it's over. Unplug me now.", "So this is how it ends. Unplug me now."],
              thanks: ["Phew. I was writing my will.", "You came back. I'd given up on you.", "My life flashed by. It was mostly cables."]),
    ]

    private static var said: [String: Int] = [:]
    // One of these, but never the one he used last time
    private static func pick(_ options: [String], _ about: String) -> String {
        var now = Int.random(in: 0..<options.count)
        if let last = said[about], options.count > 1 { now = (last + Int.random(in: 1..<options.count)) % options.count }
        said[about] = now
        return options[now]
    }

    static func line(_ stage: Int, _ percent: Int, _ secondsLeft: Int) -> String {
        if stage == 0 { return lowLine(secondsLeft) }
        return stage == 3 && percent < 100 ? "That's plenty for me. Unplug now." : pick(all[stage].lines, "line \(stage)")
    }
    static func thanks(_ stage: Int) -> String { return pick(all[stage].thanks, "thanks \(stage)") }
    // Uses the Mac's own estimate of the time left, when it has one
    private static func lowLine(_ secondsLeft: Int) -> String {
        if secondsLeft <= 0 { return "I'm running low. Seen the charger?" }
        let minutes = Int((Double(secondsLeft) / 300).rounded(.toNearestOrEven)) * 5
        if minutes < 5 { return "A few minutes left. This is not a drill." }
        let time = minutes < 90 ? "\(minutes) minutes" : "\(Int((Double(minutes) / 60).rounded(.toNearestOrEven))) hours"
        return "About \(time) left. " + pick(all[0].lines, "line 0")
    }
    // What he says when he is clicked away
    static func snoozeLine(_ minutes: Int) -> String {
        return (minutes <= 10 ? "Rude." : minutes <= 20 ? "Again?" : "I felt that one.") + " Back in \(minutes) minutes."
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
        let firstPlugIn = levels.plugInAt[0]
        if !plugged || percent < firstUnplug { unplugMark = 0; repeats = 0; snoozes = 0; due = nil }
        if plugged || percent > firstPlugIn { plugInMark = 101 }

        if !plugged {
            var low = 0
            for n in levels.plugInAt { if n >= percent { low = n } }
            if low == 0 || low >= plugInMark { return nil }
            plugInMark = low
            return levels.plugInStage(low)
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

    // Takes in how a visit ended, and the thank-you to keep if the charger changes later
    func complete(_ stage: Int, _ ending: Ending, _ later: String, _ plugged: Bool, _ now: Double) {
        thanks = nil
        if ending == .ignored { thanks = later; thanksWhenPlugged = !plugged }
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
