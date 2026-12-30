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
        host.view.layoutSubtreeIfNeeded()
        window.setContentSize(host.view.fittingSize) // without its real size, center would put it too low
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
    struct Row: Identifiable { let id: Int; var level: Int }

    @Published private(set) var rows: [[Row]] = [[], []] // unplug at, plug in at
    @Published private(set) var levels = Levels.load()
    @Published private(set) var on = false
    @Published private(set) var detail = ""
    @Published private(set) var before: (tab: Int, list: [Int])? = nil // what Undo brings back
    @Published private(set) var fresh: Int? = nil // the row that was just added
    @Published private(set) var held: Int? = nil // the level where this Mac stops charging, if it never gets to the first unplug level
    @Published private(set) var portrait = NSImage()
    @Published var tab = 0

    static let paces = [[10, 15, 20, 30], [2, 5, 5, 10], [1, 2, 2, 5]] // relaxed, steady, pushy
    static let most = 10
    private static let next = [[90, 80, 95, 85, 70, 100, 75, 60, 65, 55], [10, 30, 5, 15, 25, 20, 40, 35, 45, 50]] // what Add tries first

    private let app: AppDelegate, begun = ProcessInfo.processInfo.systemUptime
    private weak var window: NSWindow? = nil
    private var timers: [Timer] = [], saveAt: Double? = nil, noteUntil = 0.0, shows = [0, 0, 0], count = 0
    private var mood = Mood.beam, percent = 100, shown: [UInt32] = [], drawn = 0.0, lookX = 0.0, lookY = 0.0
    private var now: Double { return ProcessInfo.processInfo.systemUptime }

    init(_ app: AppDelegate) { self.app = app; super.init(); fill(0, levels.unplugAt); fill(1, levels.plugInAt) }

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

    func turn(_ value: Bool) { before = nil; note(app.turn(value), value ? 5 : 3); refresh() }

    // Each click shows the next reminder of the tab that is open
    func preview() {
        let all = tab == 0 ? levels.unplugAt.map { (levels.unplugStage($0), $0) } : tab == 1 ? levels.plugInAt.map { (levels.plugInStage($0), $0) }
            : (4..<Stage.all.count).map { ($0, levels.unplugAt[levels.unplugAt.count - 1]) }
        let one = all[shows[tab] % all.count]
        if app.preview(one.0, one.1) { shows[tab] += 1 } // one reminder at a time
    }

    // --- Levels ---

    private func list(_ of: Int) -> [Int] { return rows[of].map { $0.level } }
    private func made(_ level: Int) -> Row { count += 1; return Row(id: count, level: level) }
    private func fill(_ of: Int, _ list: [Int]) { rows[of] = list.map { made($0) } }
    private func sort(_ of: Int) { rows[of].sort { of == 0 ? $0.level < $1.level : $0.level > $1.level } }

    private func change(_ repeatMinutes: [Int]? = nil) {
        guard let changed = Levels(list(0), repeatMinutes ?? levels.repeatMinutes, list(1)) else { return }
        levels = changed
        saveAt = now + 0.8 // once the moving stops
    }
    private func save() { saveAt = nil; app.use(levels); if before == nil { note("Got it. Saved.", 2) } }

    func pick(_ pace: Int) { change(SettingsModel.paces[pace]) }
    func useLimit() {
        guard let cap = held else { return }
        before = (0, list(0)); fill(0, [cap]); note("\(cap)% it is.", 6); change(); refresh()
    }

    // Moves one level as far as the levels beside it allow, and gives back where it ended up
    func move(_ of: Int, _ id: Int, _ wanted: Int) -> Int {
        guard let at = rows[of].firstIndex(where: { $0.id == id }) else { return wanted }
        let old = rows[of][at].level, others = list(0) + list(1)
        let low = others.filter { $0 < old }.max() ?? 0, high = others.filter { $0 > old }.min() ?? 101
        let to = max(low + 1, min(high - 1, wanted))
        if to == old { return to }
        before = nil; rows[of][at].level = to; change()
        return to
    }
    // The nearest number that is not taken. Unplug levels stay above the plug-in levels.
    private func free(_ of: Int, _ id: Int?, _ wanted: Int) -> Int? {
        let low = of == 0 ? (list(1).max() ?? 0) + 1 : 1, high = of == 0 ? 100 : (list(0).min() ?? 101) - 1
        if low > high { return nil }
        let taken = rows[of].filter { $0.id != id }.map { $0.level }
        return (low...high).filter { !taken.contains($0) }.min { abs($0 - wanted) < abs($1 - wanted) }
    }
    // A typed number may jump over the others. The list sorts itself again.
    func type(_ of: Int, _ id: Int, _ wanted: Int) {
        guard let at = rows[of].firstIndex(where: { $0.id == id }), let to = free(of, id, wanted), to != rows[of][at].level else { return }
        before = nil; rows[of][at].level = to; sort(of); change()
    }
    func add() {
        guard tab < 2, rows[tab].count < SettingsModel.most, let level = SettingsModel.next[tab].first(where: { free(tab, nil, $0) == $0 }) ?? free(tab, nil, 50) else { return }
        let row = made(level)
        before = nil; fresh = row.id; rows[tab].append(row); sort(tab); change()
    }
    func remove(_ of: Int, _ id: Int) {
        guard rows[of].count > 1, let at = rows[of].firstIndex(where: { $0.id == id }) else { return } // the last one stays
        before = (of, list(of))
        let gone = rows[of].remove(at: at)
        note("\(gone.level)% is gone.", 6); change()
    }
    func undo() {
        guard let back = before else { return }
        before = nil; noteUntil = 0; tab = back.tab; fill(back.tab, back.list); change(); refresh()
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
        if before != nil { before = nil }
        var words = "No battery in here. Awkward."
        if !on { words = "I'm resting. No reminders." } else if let b = battery { words = "\(b.percent)%, " + (b.plugged ? "plugged in" : "on battery") }
        if detail != words { detail = words }
    }

    // Zapkin looks at the mouse. He is drawn at twice his size, for sharp screens.
    @objc private func draw() {
        guard let window = window, window.isVisible, !window.isMiniaturized else { return }
        let mouse = NSEvent.mouseLocation, dx = Double(mouse.x - window.frame.minX - 54), dy = Double(window.frame.maxY - 79 - mouse.y)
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

private let pageWidth: CGFloat = 344, boxWidth: CGFloat = 84, knob: CGFloat = 32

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
            .font(.system(size: 14, weight: .semibold))
            .foregroundColor(Color.white)
            .frame(maxWidth: .infinity)
            .frame(height: 48)
            .background(RoundedRectangle(cornerRadius: 14).fill(raised))
            .overlay(RoundedRectangle(cornerRadius: 14).fill(Color.white).opacity(over ? 0.09 : 0))
            .scaleEffect(configuration.isPressed ? 0.98 : 1)
            .contentShape(Rectangle())
            .animation(.easeOut(duration: 0.18), value: over)
            .animation(.easeOut(duration: 0.12), value: configuration.isPressed)
            .onHover { over = $0 }
    }
}

// Only its words or its sign, until the mouse is over it
private struct Quiet: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View { QuietBody(configuration: configuration) }
}
private struct QuietBody: View {
    let configuration: ButtonStyleConfiguration
    @ViewState private var over = false
    init(configuration: ButtonStyleConfiguration) { self.configuration = configuration }
    var body: some View {
        configuration.label
            .font(.system(size: 14, weight: .semibold))
            .foregroundColor(over ? Color.white : muted)
            .background(RoundedRectangle(cornerRadius: 14).fill(Color.white).opacity(over ? 0.09 : 0))
            .scaleEffect(configuration.isPressed ? 0.98 : 1)
            .contentShape(Rectangle())
            .animation(.easeOut(duration: 0.15), value: over)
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
// A slider that glides. It is 48 high to grab, though the line is thin.
@MainActor
private struct LevelSlider: View {
    let level: Int, lowest: Int, highest: Int, width: CGFloat, about: String, move: (Int) -> Int
    @ViewState private var held: Double? = nil // between two numbers while dragging, so nothing jumps
    @ViewState private var grip: CGFloat = 0
    @ViewState private var over = false
    private static let close = Animation.interactiveSpring(response: 0.12, dampingFraction: 1) // stays right behind the mouse

    init(level: Int, lowest: Int, highest: Int, width: CGFloat, about: String, move: @escaping (Int) -> Int) {
        self.level = level; self.lowest = lowest; self.highest = highest; self.width = width; self.about = about; self.move = move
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
    let level: Int, about: String, fresh: Bool, take: (Int) -> Void
    @ViewState private var typed: String? = nil
    @ViewState private var over = false
    @ViewFocus private var typing: Bool

    init(level: Int, about: String, fresh: Bool, take: @escaping (Int) -> Void) { self.level = level; self.about = about; self.fresh = fresh; self.take = take }

    var body: some View {
        HStack(spacing: 1) {
            TextField("", text: Binding(get: { typed ?? String(level) }, set: { words in if typing { typed = String(words.filter { "0123456789".contains($0) }.prefix(3)) } })) // macOS writes once more after the end of typing
                .textFieldStyle(.plain)
                .font(.system(size: 18, weight: .semibold).monospacedDigit())
                .fixedSize()
                .focused($typing)
                .onSubmit { finish() }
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
        .onAppear { if fresh { DispatchQueue.main.async { typing = true } } } // a new one is ready to type in
        .onChange(of: typing) { now in
            if now { DispatchQueue.main.async { NSApp.sendAction(#selector(NSText.selectAll(_:)), to: nil, from: nil) } } else { finish() }
        }
    }

    private func finish() {
        if let words = typed, let number = Int(words) { take(number) }
        typed = nil
    }
}

@MainActor
private struct SettingsView: View {
    @ObservedObject var model: SettingsModel

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            header
            VStack(alignment: .leading, spacing: 0) {
                tabs
                ask
                ScrollViewReader { scroll in
                    ScrollView(.vertical) { content.padding(.horizontal, 20).frame(width: pageWidth + 40, alignment: .leading) }
                        .frame(width: pageWidth + 40, height: 168) // three rows; more than that scrolls
                        .onChange(of: model.fresh) { row in if let row = row { DispatchQueue.main.async { scroll.scrollTo(row) } } }
                }
                .padding(.horizontal, -20)
                .id(model.tab) // every tab starts at the top
                Button { model.preview() } label: { Text("Preview reminder") }.buttonStyle(Wide()).padding(.top, 20)
            }
            .padding(.top, 28)
            .disabled(!model.on)
            .allowsHitTesting(model.on)
            .opacity(model.on ? 1 : 0.32)
            .animation(.easeOut(duration: 0.2), value: model.on)
        }
        .foregroundColor(Color.white)
        .frame(width: pageWidth)
        .padding(EdgeInsets(top: 16, leading: 28, bottom: 28, trailing: 28))
        .fixedSize(horizontal: false, vertical: true)
        .background(alignment: .top) {
            ZStack(alignment: .top) {
                back.onTapGesture { NSApp.keyWindow?.makeFirstResponder(nil) } // a click beside the box is the end of typing
                HStack(spacing: 6) {
                    Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 18, height: 18)
                    Text(AppDelegate.name).font(.system(size: 13, weight: .semibold)).foregroundColor(Color.white)
                }
                .frame(height: 28)
                .allowsHitTesting(false)
                .accessibilityHidden(true)
            }
            .ignoresSafeArea()
        }
    }

    private var header: some View {
        HStack(spacing: 14) {
            Image(nsImage: model.portrait).resizable().frame(width: 56, height: 72).padding(.leading, -2).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(model.on ? "On watch" : "Off duty").font(.system(size: 22, weight: .semibold))
                HStack(spacing: 6) {
                    Note(model.detail)
                    if model.before != nil {
                        Button { model.undo() } label: { Text("Undo").font(.system(size: 14)).underline().contentShape(Rectangle().inset(by: -8)) }.buttonStyle(.plain)
                    }
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            Toggle("Reminders", isOn: Binding(get: { model.on }, set: { model.turn($0) })).labelsHidden().toggleStyle(BigSwitch())
        }
        .frame(minHeight: 72)
    }

    private var tabs: some View {
        let third = pageWidth / 3
        return ZStack(alignment: .leading) {
            RoundedRectangle(cornerRadius: 14).fill(raised)
            RoundedRectangle(cornerRadius: 10).fill(Color(nsColor: color(0xFF343434))) // slides under the chosen tab
                .frame(width: third - 8, height: 40)
                .offset(x: third * CGFloat(model.tab) + 4)
            HStack(spacing: 0) {
                ForEach(0..<3, id: \.self) { i in
                    Button { NSApp.keyWindow?.makeFirstResponder(nil); model.tab = i } label: {
                        Text(["Unplug", "Plug in", "Repeat"][i]).font(.system(size: 14, weight: .semibold))
                            .foregroundColor(model.tab == i ? Color.white : muted)
                            .frame(width: third, height: 48)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityAddTraits(model.tab == i ? .isSelected : [])
                }
            }
        }
        .frame(width: pageWidth, height: 48)
        .animation(.easeOut(duration: 0.26), value: model.tab)
    }

    private var ask: some View {
        HStack(spacing: 0) {
            Text(["Remind me to unplug at", "Remind me to plug in at", "Remind me again if I forget to unplug"][model.tab]).font(.system(size: 15, weight: .semibold))
            Spacer(minLength: 0)
            if model.tab < 2 {
                let full = model.rows[model.tab].count >= SettingsModel.most
                Button { model.add() } label: {
                    HStack(spacing: 8) { Image(systemName: "plus").font(.system(size: 12, weight: .medium)); Text("Add") }.frame(width: 78, height: 44)
                }
                .buttonStyle(Quiet()).disabled(full).opacity(full ? 0.4 : 1).padding(.trailing, -14)
            }
        }
        .frame(height: 44)
        .padding(.top, 18)
        .padding(.bottom, 4)
    }

    @ViewBuilder private var content: some View {
        if model.tab == 2 { answers } else {
            VStack(alignment: .leading, spacing: 0) {
                list(model.tab)
                if model.tab == 0, let cap = model.held { limit(cap) }
            }
        }
    }

    private func list(_ of: Int) -> some View {
        let rows = model.rows[of], all = rows.map { $0.level }, several = rows.count > 1
        // Short lines are easier to aim on: the top half for unplugging, the bottom half for plugging in, unless a saved level lies outside
        let lowest = of == 0 ? min(50, all.min() ?? 50) : 1, highest = of == 0 ? 100 : max(50, all.max() ?? 50)
        let about = of == 0 ? "Unplug reminder" : "Plug in reminder"
        return VStack(alignment: .leading, spacing: 0) {
            ForEach(rows) { row in
                HStack(spacing: 0) {
                    LevelSlider(level: row.level, lowest: lowest, highest: highest, width: pageWidth - boxWidth - 20 - (several ? 30 : 0), about: about) { to in model.move(of, row.id, max(lowest, min(highest, to))) }
                    NumberBox(level: row.level, about: about, fresh: model.fresh == row.id) { to in model.type(of, row.id, max(lowest, min(highest, to))) }.padding(.leading, 20)
                    if several {
                        Button { model.remove(of, row.id) } label: { Image(systemName: "xmark").font(.system(size: 12, weight: .medium)).frame(width: 40, height: 44) }
                            .buttonStyle(Quiet()).padding(.leading, 4).padding(.trailing, -14)
                            .accessibilityLabel("Remove \(row.level) percent")
                    }
                }
                .frame(height: 56)
                .id(row.id)
            }
        }
    }

    private func limit(_ cap: Int) -> some View {
        HStack(spacing: 14) {
            Text("Your Mac stopped at about \(cap)%, so I may never show up.").font(.system(size: 13)).foregroundColor(Color(nsColor: color(0xFFD0D0D0))).fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 0)
            Button { model.useLimit() } label: {
                Text("Use \(cap)%").font(.system(size: 14, weight: .semibold)).foregroundColor(back).frame(width: 88, height: 40)
                    .background(RoundedRectangle(cornerRadius: 12).fill(Color.white)).contentShape(Rectangle())
            }
            .buttonStyle(.plain)
        }
        .padding(EdgeInsets(top: 14, leading: 16, bottom: 14, trailing: 14))
        .background(RoundedRectangle(cornerRadius: 14).fill(raised))
        .padding(.top, 12)
    }

    private var answers: some View {
        let chosen = SettingsModel.paces.firstIndex(of: model.levels.repeatMinutes)
        return VStack(alignment: .leading, spacing: 0) {
            ForEach(0..<3, id: \.self) { i in
                Button { model.pick(i) } label: {
                    HStack(spacing: 16) {
                        Circle().strokeBorder(chosen == i ? Color.white : Color(nsColor: color(0xFF6A6A6A)), lineWidth: chosen == i ? 7 : 2).frame(width: 22, height: 22)
                        VStack(alignment: .leading, spacing: 1) {
                            Text(["Relaxed", "Steady", "Pushy"][i]).font(.system(size: 14, weight: .semibold))
                            Text(["First after 10 min, then every 15 to 30 min", "First after 2 min, then every 5 to 10 min", "First after 1 min, then every 2 to 5 min"][i]).font(.system(size: 13)).foregroundColor(muted)
                        }
                        Spacer(minLength: 0)
                    }
                    .frame(width: pageWidth, height: 56)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(chosen == i ? .isSelected : [])
            }
        }
        .animation(.easeOut(duration: 0.15), value: chosen)
    }
}
