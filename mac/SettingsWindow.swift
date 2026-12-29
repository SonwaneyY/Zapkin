// The settings window. The same layout and colors as on Windows.
import AppKit
import SwiftUI

// Black and white, so Zapkin is the only color
private let back = Color(nsColor: color(0xFF0C0C0C)), raised = Color(nsColor: color(0xFF1C1C1C))
private let empty = Color(nsColor: color(0xFF3A3A3A)), muted = Color(nsColor: color(0xFFA3A3A3))

// The newest command line tools cannot read "@State" without the full Xcode. Under another name it works with both.
private typealias ViewState = SwiftUI.State
private typealias ViewFocus = SwiftUI.FocusState

@MainActor
final class SettingsWindow: NSObject, NSWindowDelegate {
    private let window: NSWindow, model: SettingsModel, closed: () -> Void

    init(_ app: AppDelegate, closed: @escaping () -> Void) {
        self.closed = closed
        model = SettingsModel(app)
        let host = NSHostingController(rootView: SettingsView(model: model))
        host.sizingOptions = [.preferredContentSize]
        window = NSWindow(contentViewController: host)
        super.init()
        window.styleMask = [.titled, .closable, .miniaturizable, .fullSizeContentView]
        window.title = AppDelegate.name
        window.titleVisibility = .hidden
        window.titlebarAppearsTransparent = true
        window.appearance = NSAppearance(named: .darkAqua)
        window.backgroundColor = color(0xFF0C0C0C)
        window.isReleasedWhenClosed = false
        window.delegate = self
        model.start(window)
        window.center()
    }

    func bringForward() {
        NSApp.activate(ignoringOtherApps: true)
        window.deminiaturize(nil)
        window.makeKeyAndOrderFront(nil)
        window.orderFrontRegardless() // macOS may refuse to activate an app without a Dock icon
        DispatchQueue.main.async { [weak self] in _ = self?.window.makeFirstResponder(nil) } // macOS would start with the first box selected
    }
    // Takes over what is still being typed, and saves a change that was made just now
    func finish() { window.makeFirstResponder(nil); model.stop() }
    func windowWillClose(_ notification: Notification) { finish(); closed() }
}

@MainActor
final class SettingsModel: NSObject, ObservableObject {
    @Published private(set) var levels = Levels.load()
    @Published private(set) var on = false
    @Published private(set) var detail = ""
    @Published private(set) var held: Int? = nil // the level where this Mac stops charging, if it never gets to the first unplug level
    @Published private(set) var portrait = NSImage()

    static let paces = [[10, 15, 20, 30], [2, 5, 5, 10], [1, 2, 2, 5]] // relaxed, steady, pushy

    private let app: AppDelegate, begun = ProcessInfo.processInfo.systemUptime
    private weak var window: NSWindow? = nil
    private var timers: [Timer] = [], saveAt: Double? = nil, noteUntil = 0.0, next = 0
    private var mood = Mood.beam, percent = 100, shown: [UInt32] = [], drawn = 0.0, lookX = 0.0, lookY = 0.0
    private var now: Double { return ProcessInfo.processInfo.systemUptime }

    init(_ app: AppDelegate) { self.app = app; super.init() }

    func start(_ window: NSWindow) {
        self.window = window
        for (gap, action) in [(0.5, #selector(refresh)), (1.0 / 30, #selector(draw))] {
            let timer = Timer(timeInterval: gap, target: self, selector: action, userInfo: nil, repeats: true)
            RunLoop.main.add(timer, forMode: .common)
            timers.append(timer)
        }
        refresh(); draw()
    }
    func stop() {
        timers.forEach { $0.invalidate() }
        timers = []
        if saveAt != nil { save() }
    }

    private func note(_ words: String, _ seconds: Double) { detail = words; noteUntil = now + seconds }

    func turn(_ value: Bool) { note(app.turn(value), value ? 5 : 3); refresh() }

    func preview() {
        guard app.preview(next) else { return } // one reminder at a time
        next = (next + 1) % Stage.all.count
    }

    // --- Levels ---

    private func change(_ unplugAt: [Int], _ repeatMinutes: [Int], _ plugInAt: [Int]) {
        guard let changed = Levels(unplugAt, repeatMinutes, plugInAt) else { return }
        levels = changed
        saveAt = now + 0.8 // once the moving stops
    }
    private func save() { saveAt = nil; app.use(levels); note("Saved", 2) }

    func pick(_ pace: Int) { change(levels.unplugAt, SettingsModel.paces[pace], levels.plugInAt) }
    func useLimit() { if let cap = held { change([cap - 5, cap], levels.repeatMinutes, levels.plugInAt); refresh() } }

    // Moves one level as far as the levels beside it allow, and gives back where it ended up
    func move(_ unplug: Bool, _ index: Int, _ wanted: Int) -> Int {
        let list = unplug ? levels.unplugAt : levels.plugInAt
        guard index < list.count else { return wanted }
        let old = list[index], others = levels.plugInAt + levels.unplugAt
        let low = others.filter { $0 < old }.max() ?? 0, high = others.filter { $0 > old }.min() ?? 101
        let to = max(low + 1, min(high - 1, wanted))
        if to == old { return to }
        var changed = list
        changed[index] = to
        change(unplug ? changed : levels.unplugAt, levels.repeatMinutes, unplug ? levels.plugInAt : changed)
        return to
    }

    // --- What is going on ---

    @objc private func refresh() {
        if let time = saveAt, now >= time { save() }
        let battery = Battery.read(), first = levels.unplugAt[0]
        if on != app.on { on = app.on }
        percent = battery?.percent ?? percent
        mood = .beam
        if !on { mood = .meh } else if let b = battery, !b.plugged, b.percent <= levels.plugInAt[0] { mood = .worried }

        var cap: Int? = nil
        if let b = battery, b.plugged, !b.charging, b.percent >= 50, b.percent < first { cap = b.percent / 5 * 5 }
        if held != cap { held = cap }
        if now < noteUntil { return }
        var words = "No battery found"
        if let b = battery { words = "\(b.percent)%, " + (b.plugged ? "plugged in" : "on battery") }
        if detail != words { detail = words }
    }

    // Zapkin looks at the mouse. He is drawn at twice his size, for sharp screens.
    @objc private func draw() {
        guard let window = window, window.isVisible, !window.isMiniaturized else { return }
        let mouse = NSEvent.mouseLocation, dx = Double(mouse.x - window.frame.minX - 62), dy = Double(window.frame.maxY - 78 - mouse.y)
        let away = (dx * dx + dy * dy).squareRoot(), near = 1 - exp((drawn - now) * 11), wide = 112, high = 144
        drawn = now
        lookX = mix(lookX, away < 30 ? 0 : dx / away, near)
        lookY = mix(lookY, away < 30 ? 0 : dy / away, near)
        var pixels = [UInt32](repeating: 0, count: wide * high)
        let still = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion, picture: CGImage? = pixels.withUnsafeMutableBytes { buffer in
            guard let start = buffer.baseAddress, let g = Figure.canvas(start, wide, high) else { return nil }
            g.translateBy(x: CGFloat(wide) / 2, y: CGFloat(high) - 2)
            g.scaleBy(x: 4.4, y: 4.4)
            Figure.draw(g, percent, mood, lookX, lookY, Figure.idle(now - begun, mood, still))
            return g.makeImage()
        }
        guard let image = picture, pixels != shown else { return }
        shown = pixels
        portrait = NSImage(cgImage: image, size: NSSize(width: wide / 2, height: high / 2))
    }
}

// --- The view ---

private let pageWidth: CGFloat = 376, boxWidth: CGFloat = 84, knob: CGFloat = 32

// Wide button. It gets lighter under the mouse and gives a little when pressed.
private struct Wide: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View { WideBody(configuration: configuration) }
}
private struct WideBody: View {
    let configuration: ButtonStyleConfiguration
    @ViewState private var over = false
    init(configuration: ButtonStyleConfiguration) { self.configuration = configuration }
    var body: some View {
        configuration.label
            .font(.system(size: 15, weight: .semibold))
            .foregroundColor(Color.white)
            .frame(maxWidth: .infinity)
            .frame(height: 52)
            .background(RoundedRectangle(cornerRadius: 14).fill(raised))
            .overlay(RoundedRectangle(cornerRadius: 14).fill(Color.white).opacity(over ? 0.09 : 0))
            .scaleEffect(configuration.isPressed ? 0.98 : 1)
            .contentShape(Rectangle())
            .animation(.easeOut(duration: 0.18), value: over)
            .animation(.easeOut(duration: 0.12), value: configuration.isPressed)
            .onHover { over = $0 }
    }
}

private struct BigSwitch: ToggleStyle {
    func makeBody(configuration: Configuration) -> some View {
        Button { configuration.isOn.toggle() } label: {
            Capsule().fill(configuration.isOn ? Color.white : empty).frame(width: 68, height: 38)
                .overlay(Circle().fill(configuration.isOn ? back : Color.white).frame(width: 30, height: 30).padding(4), alignment: configuration.isOn ? .trailing : .leading)
                .frame(height: 48)
                .contentShape(Rectangle())
                .animation(.easeOut(duration: 0.22), value: configuration.isOn)
        }
        .buttonStyle(.plain)
    }
}

private struct Note: View {
    let words: String
    init(_ words: String) { self.words = words }
    var body: some View { Text(words).font(.system(size: 14)).foregroundColor(muted).fixedSize(horizontal: false, vertical: true) }
}
private struct Heading: View {
    let words: String
    init(_ words: String) { self.words = words }
    var body: some View { Text(words).font(.system(size: 16, weight: .semibold)) }
}

// A slider that glides. It is 48 high to grab, though the line is thin.
@MainActor
private struct LevelSlider: View {
    let level: Int, lowest: Int, highest: Int, about: String, move: (Int) -> Int
    @ViewState private var held: Double? = nil // between two numbers while dragging, so nothing jumps
    @ViewState private var grip: CGFloat = 0
    @ViewState private var over = false
    private let width = pageWidth - boxWidth - 20
    private static let close = Animation.interactiveSpring(response: 0.12, dampingFraction: 1) // stays right behind the mouse

    init(level: Int, lowest: Int, highest: Int, about: String, move: @escaping (Int) -> Int) {
        self.level = level; self.lowest = lowest; self.highest = highest; self.about = about; self.move = move
    }

    private func place(_ value: Double) -> CGFloat { return (width - knob) * CGFloat((value - Double(lowest)) / Double(highest - lowest)) }

    var body: some View {
        let x = place(held ?? Double(level)), size: CGFloat = over || held != nil ? 27 : 23
        return ZStack(alignment: .leading) {
            Capsule().fill(empty).frame(width: width, height: 6)
            Capsule().fill(Color.white).frame(width: x + knob / 2, height: 6)
            Circle().fill(back).frame(width: knob, height: knob).offset(x: x)
            Circle().fill(Color.white).frame(width: size, height: size).frame(width: knob, height: knob).offset(x: x)
        }
        .frame(width: width, height: 48)
        .contentShape(Rectangle())
        .animation(held == nil ? Animation.easeOut(duration: 0.22) : LevelSlider.close, value: level)
        .animation(.easeOut(duration: 0.18), value: over)
        .onHover { over = $0 }
        .gesture(DragGesture(minimumDistance: 0).onChanged { drag in follow(drag) }.onEnded { _ in withAnimation(.easeOut(duration: 0.15)) { held = nil } })
        .accessibilityElement()
        .accessibilityLabel(about)
        .accessibilityValue("\(level) percent")
        .accessibilityAdjustableAction { way in _ = move(way == .increment ? level + 1 : level - 1) }
    }

    private func follow(_ drag: DragGesture.Value) {
        if held == nil {
            let off = drag.startLocation.x - knob / 2 - place(Double(level))
            grip = abs(off) <= knob / 2 + 4 ? off : 0 // hold him where he was grabbed; anywhere else on the line he comes to the mouse
            NSApp.keyWindow?.makeFirstResponder(nil)
        }
        let part = Double((drag.location.x - grip - knob / 2) / (width - knob)), span = Double(highest - lowest)
        let to = min(Double(highest), max(Double(lowest), Double(lowest) + part * span))
        let whole = Int(to.rounded()), fits = move(whole)
        withAnimation(LevelSlider.close) { held = fits == whole ? to : Double(fits) }
    }
}

// A box to type the number in
@MainActor
private struct NumberBox: View {
    let level: Int, about: String, move: (Int) -> Int
    @ViewState private var typed: String? = nil
    @ViewState private var over = false
    @ViewFocus private var typing: Bool

    init(level: Int, about: String, move: @escaping (Int) -> Int) { self.level = level; self.about = about; self.move = move }

    var body: some View {
        HStack(spacing: 1) {
            TextField("", text: Binding(get: { typed ?? String(level) }, set: { words in if typing { typed = String(words.filter { "0123456789".contains($0) }.prefix(3)) } })) // macOS writes once more after the end of typing
                .textFieldStyle(.plain)
                .font(.system(size: 18, weight: .semibold).monospacedDigit())
                .fixedSize()
                .focused($typing)
                .onSubmit { take() }
                .accessibilityLabel(about)
            Text("%").font(.system(size: 15)).foregroundColor(muted)
        }
        .frame(width: boxWidth, height: 48)
        .background(RoundedRectangle(cornerRadius: 14).fill(raised))
        .background(RoundedRectangle(cornerRadius: 14).stroke(Color.white, lineWidth: typing ? 4 : 0))
        .overlay(RoundedRectangle(cornerRadius: 14).fill(Color.white).opacity(over ? 0.09 : 0).allowsHitTesting(false))
        .contentShape(Rectangle())
        .animation(.easeOut(duration: 0.15), value: over)
        .onHover { over = $0 }
        .onTapGesture { typing = true }
        .onChange(of: typing) { now in
            if now { DispatchQueue.main.async { NSApp.sendAction(#selector(NSText.selectAll(_:)), to: nil, from: nil) } } else { take() }
        }
    }

    private func take() {
        if let words = typed, let number = Int(words) { _ = move(number) }
        typed = nil
    }
}

@MainActor
private struct SettingsView: View {
    @ObservedObject var model: SettingsModel

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            header
            Heading("Unplug at").padding(.top, 32).padding(.bottom, 4)
            rows(true)
            if let cap = model.held { limit(cap) }
            Heading("Plug in at").padding(.top, 24).padding(.bottom, 4)
            rows(false)
            pace
            Button { model.preview() } label: { Text("Show a reminder") }.buttonStyle(Wide()).padding(.top, 28)
        }
        .foregroundColor(Color.white)
        .frame(width: pageWidth)
        .padding(EdgeInsets(top: 12, leading: 32, bottom: 32, trailing: 32))
        .fixedSize(horizontal: false, vertical: true)
        .background(back.ignoresSafeArea().onTapGesture { NSApp.keyWindow?.makeFirstResponder(nil) }) // a click beside the box is the end of typing
    }

    private var header: some View {
        HStack(spacing: 14) {
            Image(nsImage: model.portrait).resizable().frame(width: 56, height: 72).padding(.leading, -2).padding(.trailing, 4).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(model.on ? "On watch" : "Off duty").font(.system(size: 26, weight: .semibold))
                Note(model.detail)
            }
            Spacer(minLength: 0)
            Toggle("Reminders", isOn: Binding(get: { model.on }, set: { model.turn($0) })).labelsHidden().toggleStyle(BigSwitch())
        }
    }

    private func rows(_ unplug: Bool) -> some View {
        let list = unplug ? model.levels.unplugAt : model.levels.plugInAt
        // Short lines are easier to aim on: the top half for unplugging, the bottom half for plugging in, unless a saved level lies outside
        let lowest = unplug ? min(50, list.min() ?? 50) : 1, highest = unplug ? 100 : max(50, list.max() ?? 50)
        return VStack(spacing: 8) {
            ForEach(list.indices, id: \.self) { i in
                let about = (unplug ? "Unplug" : "Plug in") + ", reminder \(i + 1)"
                HStack(spacing: 20) {
                    LevelSlider(level: list[i], lowest: lowest, highest: highest, about: about) { to in model.move(unplug, i, max(lowest, min(highest, to))) }
                    NumberBox(level: list[i], about: about) { to in model.move(unplug, i, max(lowest, min(highest, to))) }
                }
            }
        }
        .padding(.vertical, 4)
    }

    private func limit(_ cap: Int) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Note("Your Mac stopped at about \(cap)%, so he may never come up.")
            Button { model.useLimit() } label: { Text("Use \(cap - 5)% and \(cap)%") }.buttonStyle(Wide())
        }
        .padding(.top, 12)
    }

    private var pace: some View {
        let minutes = model.levels.repeatMinutes, spoken = minutes.map { String($0) }.joined(separator: ", ")
        let chosen = SettingsModel.paces.firstIndex(of: minutes), third = pageWidth / 3, full = model.levels.unplugAt.last ?? 100
        return VStack(alignment: .leading, spacing: 0) {
            Heading("If I stay plugged in at \(full)%").padding(.top, 28).padding(.bottom, 12)
            ZStack(alignment: .leading) {
                RoundedRectangle(cornerRadius: 14).fill(raised)
                RoundedRectangle(cornerRadius: 11).fill(Color.white) // slides under the chosen pace
                    .frame(width: third - 8, height: 44)
                    .offset(x: third * CGFloat(chosen ?? 0) + 4)
                    .opacity(chosen == nil ? 0 : 1)
                HStack(spacing: 0) {
                    ForEach(0..<3, id: \.self) { i in
                        Button { model.pick(i) } label: {
                            Text(["Relaxed", "Steady", "Pushy"][i]).font(.system(size: 15, weight: .semibold))
                                .foregroundColor(chosen == i ? back : muted)
                                .frame(width: third, height: 52)
                                .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                        .accessibilityAddTraits(chosen == i ? .isSelected : [])
                    }
                }
            }
            .frame(width: pageWidth, height: 52)
            .animation(.easeOut(duration: 0.26), value: chosen)
            Note("Again after \(spoken) minutes, then every \(minutes[minutes.count - 1]).").padding(.top, 10)
        }
    }
}
