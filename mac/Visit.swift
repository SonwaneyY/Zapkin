// Puts one visit on the screen: Zapkin under the menu bar and the glow in the charging corner.
import AppKit

// A clear panel that shows exactly the pixels it is given. It never takes the keyboard.
@MainActor
final class Layer {
    final class ClickView: NSView {
        var clicked: () -> Void = {}
        override func acceptsFirstMouse(for event: NSEvent?) -> Bool { return true }
        override func mouseDown(with event: NSEvent) { clicked() }
    }

    let panel: NSPanel, view: ClickView, width: Int, height: Int
    var pixels: [UInt32]
    private let space = CGColorSpace(name: CGColorSpace.sRGB) ?? CGColorSpaceCreateDeviceRGB()

    init(_ frame: NSRect, _ scale: CGFloat, _ title: String) {
        width = Int((frame.width * scale).rounded())
        height = Int((frame.height * scale).rounded())
        pixels = [UInt32](repeating: 0, count: width * height)
        panel = NSPanel(contentRect: frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        view = ClickView(frame: NSRect(origin: .zero, size: frame.size))
        view.layer = CALayer()
        view.wantsLayer = true
        view.layer?.contentsGravity = .resize
        view.layer?.magnificationFilter = .nearest
        panel.title = title
        panel.contentView = view
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.ignoresMouseEvents = true
        panel.animationBehavior = .none
        panel.level = .statusBar
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        panel.setFrame(frame, display: false)
    }

    func present() {
        let data = pixels.withUnsafeBytes { Data($0) }
        let order = CGBitmapInfo(rawValue: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)
        guard let provider = CGDataProvider(data: data as CFData),
              let image = CGImage(width: width, height: height, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: width * 4, space: space,
                                  bitmapInfo: order, provider: provider, decode: nil, shouldInterpolate: false, intent: .defaultIntent) else { return }
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        view.layer?.contents = image
        CATransaction.commit()
    }
}

@MainActor
final class Visit: NSObject {
    private let line: String, thanks: String?, snooze: String?, finished: (Ending) -> Void
    private let show = Show(), glow: Glow, figure: Layer, light: Layer
    private let scale: Double, x: CGFloat, top: CGFloat // where the rope comes out, in screen points
    private var bubble: Bubble? = nil, opacity = 0.0, open = false, result = Ending.ignored
    private var timer: Timer? = nil, last = 0.0, checkAt = 0.0, glowTurn = true
    private let plugged = Battery.read()?.plugged

    private static let reach: CGFloat = 210, side: CGFloat = 51, room: CGFloat = 116 // room on his left for the bubble, on his right and below the menu bar
    private static let size = 1.5, bubbleRight: CGFloat = 36, bubbleTop: CGFloat = 36 // his is points per unit

    // thanks is what he says when the charger changes, or nil for a visit that is only a thank-you.
    // snooze is what he says when clicked, or nil. anchor is his icon in the menu bar, if it shows.
    init(line: String, mood: Mood, percent: Int, thanks: String?, snooze: String?, anchor: NSRect?, finished: @escaping (Ending) -> Void) {
        self.line = line; self.thanks = thanks; self.snooze = snooze; self.finished = finished
        let middle = anchor.map { NSPoint(x: $0.midX, y: $0.midY) }
        let found = middle.flatMap { spot in NSScreen.screens.first { NSPointInRect(spot, $0.frame) } }
        let screen = found ?? NSScreen.screens.first
        let frame = screen?.frame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)
        let wanted = found == nil ? frame.maxX - 180 : middle?.x ?? frame.maxX - 180
        x = min(max(wanted, frame.minX + Visit.reach), frame.maxX - Visit.side).rounded()
        top = screen?.visibleFrame.maxY ?? frame.maxY - 24
        let density = screen?.backingScaleFactor ?? 2
        scale = Double(density)

        let calm = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        show.calm = calm
        glow = Glow(Double(frame.width), Double(frame.height), scale, calm)
        let side = CGFloat(glow.size) / density
        light = Layer(NSRect(x: frame.minX, y: frame.minY, width: side, height: side), density, "Battery glow")
        figure = Layer(NSRect(x: x - Visit.reach, y: top - Visit.room, width: Visit.reach + Visit.side, height: Visit.room), density, line)
        super.init()

        show.on = { [weak self] cue in self?.hear(cue) }
        figure.view.clicked = { [weak self] in self?.show.slash() }
        last = ProcessInfo.processInfo.systemUptime
        show.play(percent, mood)
        light.panel.orderFrontRegardless()
        figure.panel.orderFrontRegardless()
        let ticking = Timer(timeInterval: 1.0 / 60, target: self, selector: #selector(tick), userInfo: nil, repeats: true)
        RunLoop.main.add(ticking, forMode: .common)
        timer = ticking
    }

    func stop() { finish(.stopped) }

    private func finish(_ how: Ending) {
        guard let ticking = timer else { return }
        ticking.invalidate()
        timer = nil
        figure.panel.close()
        light.panel.close()
        finished(how)
    }

    private func speak(_ text: String) {
        bubble = Bubble(text); opacity = 0; open = true
        NSAccessibility.post(element: figure.panel, notification: .announcementRequested,
                             userInfo: [.announcement: text, .priority: NSAccessibilityPriorityLevel.high.rawValue])
    }

    private func hear(_ cue: Cue) {
        switch cue {
        case .say: speak(line)
        case .ack: speak(thanks ?? line); glow.stop(); result = .done
        case .slain: open = false; glow.stop(); result = .dismissed
        case .cut: if let text = snooze { speak(text) }
        case .hush: open = false
        case .done: break
        }
    }

    @objc private func tick() {
        let now = ProcessInfo.processInfo.systemUptime, dt = min(0.25, now - last)
        last = now
        if now >= checkAt {
            checkAt = now + 0.2
            if thanks != nil, let before = plugged, let battery = Battery.read(), battery.plugged != before { show.acknowledge() }
        }

        // He looks at the mouse, and only he and his bubble take clicks
        let mouse = NSEvent.mouseLocation
        let dx = Double(mouse.x - x), dy = Double(top - 52 - mouse.y), away = (dx * dx + dy * dy).squareRoot()
        show.aimX = away < 22 ? 0 : dx / away
        show.aimY = away < 22 ? 0 : dy / away
        let body = NSRect(x: x - 30, y: top - 84, width: 60, height: 60)
        var over = NSPointInRect(mouse, body)
        if open, let words = bubble {
            let wide = CGFloat(words.width), high = CGFloat(words.height)
            let paper = NSRect(x: x - Visit.bubbleRight - wide, y: top - Visit.bubbleTop - high, width: wide, height: high)
            if NSPointInRect(mouse, paper) { over = true }
        }
        let pass = !(over && show.here)
        if figure.panel.ignoresMouseEvents != pass { figure.panel.ignoresMouseEvents = pass }

        show.step(dt)
        glow.step(dt)
        opacity = min(1, max(0, opacity + (open ? dt / 0.18 : -dt / 0.12)))
        drawFigure()
        if glowTurn || !glow.on { // slow light needs half the frames
            light.pixels.withUnsafeMutableBufferPointer { buffer in if let start = buffer.baseAddress { glow.draw(start) } }
            light.present()
        }
        glowTurn.toggle()
        if show.phase == .hidden && !glow.on { finish(result) }
    }

    private func drawFigure() {
        let wide = figure.width, high = figure.height
        figure.pixels.withUnsafeMutableBytes { buffer in
            guard let start = buffer.baseAddress, let g = Figure.canvas(start, wide, high) else { return }
            g.clear(CGRect(x: 0, y: 0, width: wide, height: high))
            g.scaleBy(x: CGFloat(scale), y: CGFloat(scale)) // points from here on
            g.saveGState()
            g.translateBy(x: Visit.reach, y: CGFloat((ropeLength + tallness) * Visit.size))
            g.scaleBy(x: CGFloat(Visit.size), y: CGFloat(Visit.size))
            show.paint(g)
            g.restoreGState()
            if let words = bubble, opacity > 0 { words.draw(g, Double(Visit.reach - Visit.bubbleRight), Double(Visit.bubbleTop), opacity) }
        }
        figure.present()
    }
}
