// Zapkin and his visit. On a Mac he comes down from the menu bar on a small swing.
// This is the Mac version of design/zapkin.html.
import AppKit

enum Mood { case meh, worried, panic, cross, beam, bliss, happy, dead }
enum Phase { case hidden, enter, hold, ack, slain, exit }
enum Cue { case say, ack, slain, cut, hush, done }

func clamp(_ v: Double, _ a: Double, _ b: Double) -> Double { return min(b, max(a, v)) }
func mix(_ a: Double, _ b: Double, _ f: Double) -> Double { return a + (b - a) * f }

private func shade(_ rgb: UInt32) -> CGColor {
    return CGColor(srgbRed: CGFloat((rgb >> 16) & 255) / 255, green: CGFloat((rgb >> 8) & 255) / 255, blue: CGFloat(rgb & 255) / 255, alpha: 1)
}
private func spot(_ x: Double, _ y: Double) -> CGPoint { return CGPoint(x: x, y: y) }

// Sizes are in his own units: x is centered on 0, y = 0 is the ground and negative is up
let tallness = 31.0, eyeLine = -16.2, ropeLength = 20.0

// How he holds himself at one moment. look goes from -1 to 1, open says how far his eyes are open, swing how the ropes hang.
struct Pose {
    var y = 0.0, swing = 0.0, open = 1.0, squeeze = 1.0, lean = 0.0, slosh = 0.0, shift = 0.0
}

// One flat battery shape and two eyes
enum Figure {
    private static let wide = 23.0, high = 28.0, collar = 5.0, gap = 4.7
    private static let empty = shade(0x7A4FC0), full = shade(0xFFB431), pale = shade(0xFFF6E6), dark = shade(0x24122E)
    static let cap = shade(0xA88BE0), white = shade(0xFFFFFF), bar = shade(0x9A9AA3)

    // Pixels to draw on, with y going down
    static func canvas(_ pixels: UnsafeMutableRawPointer, _ width: Int, _ height: Int) -> CGContext? {
        let order = CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue
        guard let space = CGColorSpace(name: CGColorSpace.sRGB),
              let g = CGContext(data: pixels, width: width, height: height, bitsPerComponent: 8, bytesPerRow: width * 4, space: space, bitmapInfo: order) else { return nil }
        g.translateBy(x: 0, y: CGFloat(height))
        g.scaleBy(x: 1, y: -1)
        return g
    }

    static func box(_ x: Double, _ y: Double, _ w: Double, _ h: Double, _ r: Double) -> CGPath {
        return CGPath(roundedRect: CGRect(x: x, y: y, width: w, height: h), cornerWidth: CGFloat(r), cornerHeight: CGFloat(r), transform: nil)
    }

    // Fills a shape with one color above the charge line and another below it
    private static func split(_ g: CGContext, _ path: CGPath, _ line: Double, _ slosh: Double, _ above: CGColor, _ below: CGColor) {
        let lower = CGRect(x: -80, y: -0.7, width: 160, height: 90) // reaches a little under the upper part, so no gap shows
        let upper = CGRect(x: -80, y: -90, width: 160, height: 90)
        for (part, paint) in [(lower, below), (upper, above)] {
            var turn = CGAffineTransform(translationX: 0, y: CGFloat(line)).rotated(by: CGFloat(slosh))
            g.saveGState()
            g.addPath(CGPath(rect: part, transform: &turn))
            g.clip()
            g.setFillColor(paint)
            g.addPath(path)
            g.fillPath()
            g.restoreGState()
        }
    }

    // The canvas is already scaled to his units, with 0,0 where he stands
    static func draw(_ g: CGContext, _ level: Int, _ mood: Mood, _ lookX: Double, _ lookY: Double, _ p: Pose) {
        g.saveGState()
        g.translateBy(x: CGFloat(p.shift), y: 0)
        g.rotate(by: CGFloat(p.lean))
        g.scaleBy(x: CGFloat(1 / p.squeeze.squareRoot()), y: CGFloat(p.squeeze))
        g.setFillColor(cap)
        for x in [-8.8, 2.2] { g.addPath(box(x, -tallness, 6.6, 7, 1.2)); g.fillPath() }
        // Body and eyes share one line between empty and full, so his eyes stay easy to see at any level. Full ends at the collar.
        let line = -(high - collar) * clamp(Double(level) / 100, 0.07, 1), slosh = level >= 95 ? 0 : p.slosh
        split(g, box(-wide / 2, -high, wide, high, 5), line, slosh, empty, full)
        // The eyes slide over him toward what he looks at
        for side in [-1.0, 1.0] {
            let x = lookX * 3.2 + side * gap, y = eyeLine + lookY * 1.3
            if mood == .panic {
                g.setFillColor(pale); g.fillEllipse(in: CGRect(x: x - 3.5, y: y - 3.5, width: 7, height: 7))
                g.setFillColor(dark); g.fillEllipse(in: CGRect(x: x - 1.15, y: y - 1.15, width: 2.3, height: 2.3))
            } else {
                split(g, eye(mood, side, x, y, p.open), line, slosh, pale, dark)
            }
        }
        g.restoreGState()
    }

    private static func eye(_ mood: Mood, _ side: Double, _ x: Double, _ y: Double, _ open: Double) -> CGPath {
        let path = CGMutablePath()
        var place = CGAffineTransform(translationX: CGFloat(x), y: CGFloat(y))
        func placed(_ shape: CGPath) -> CGPath { return shape.copy(using: &place) ?? shape }

        if mood == .dead {
            path.move(to: spot(-1.9, -1.9)); path.addLine(to: spot(1.9, 1.9))
            path.move(to: spot(1.9, -1.9)); path.addLine(to: spot(-1.9, 1.9))
            return placed(path.copy(strokingWithWidth: 1.9, lineCap: .round, lineJoin: .round, miterLimit: 10))
        }
        if mood == .happy || mood == .bliss {
            path.move(to: spot(-2.5, 1.1)); path.addQuadCurve(to: spot(2.5, 1.1), control: spot(0, -3.1))
            return placed(path.copy(strokingWithWidth: 2.1, lineCap: .round, lineJoin: .round, miterLimit: 10))
        }
        if mood == .worried {
            let tall = 6.2 * max(0.2, open)
            place = place.rotated(by: CGFloat(-side * 0.38))
            return placed(box(-1.75, -tall / 2, 3.5, tall, min(1.75, tall / 2)))
        }
        // Half width, top at the inner and outer side, bottom. Unimpressed and annoyed eyes are cut off flat.
        var w = 2.0, inner = -3.8, outer = -3.8, bottom = 3.4
        if mood == .meh { w = 2.1; inner = -0.9; outer = -0.9; bottom = 3.2 }
        if mood == .cross { w = 2.2; inner = 0.2; outer = -2.4; bottom = 3.1 }
        let left = side < 0 ? outer : inner, right = side < 0 ? inner : outer, bulge = w * 0.33
        if mood == .meh || mood == .cross {
            path.move(to: spot(-w, left)); path.addLine(to: spot(w, right))
        } else {
            path.move(to: spot(-w, left + w)); path.addCurve(to: spot(w, right + w), control1: spot(-w, left - bulge), control2: spot(w, right - bulge))
        }
        path.addLine(to: spot(w, bottom - w))
        path.addCurve(to: spot(-w, bottom - w), control1: spot(w, bottom + bulge), control2: spot(-w, bottom + bulge))
        path.closeSubpath()
        let middle = (min(left, right) + bottom) / 2, tall = max(0.16, open)
        place = place.translatedBy(x: 0, y: CGFloat(middle * (1 - tall))).scaledBy(x: 1, y: CGFloat(tall))
        return placed(path)
    }

    // What he does while he waits, by mood
    static func idle(_ t: Double, _ mood: Mood, _ still: Bool) -> Pose {
        var p = Pose()
        if still { return p }
        let at = t.truncatingRemainder(dividingBy: 3.4), blink = at < 0.16 ? abs(at / 0.08 - 1) : 1
        p.slosh = 0.05 * sin(t * 1.9)
        switch mood {
        case .panic: p.slosh = 0.12 * sin(t * 9); p.shift = 0.45 * sin(t * 46); p.squeeze = 1 + 0.012 * sin(t * 11)
        case .worried: p.open = blink; p.lean = 0.03 * sin(t * 2.2); p.squeeze = 0.985 + 0.012 * sin(t * 4.4)
        case .happy, .bliss: p.lean = 0.045 * sin(t * 2); p.squeeze = 1 + 0.012 * sin(t * 4)
        case .cross: p.squeeze = 0.97 + 0.012 * sin(t * 2.4)
        default: p.open = blink; p.squeeze = 1 + 0.014 * sin(t * 2.4)
        }
        return p
    }
}

// One visit: come down, talk, go back up. A click ends it with a sword.
final class Show {
    var phase = Phase.hidden
    var aimX = 0.0, aimY = 0.0 // where the mouse is, from -1 to 1
    var calm = false
    var on: (Cue) -> Void = { cue in return }
    private var mood = Mood.beam
    private var level = 100
    private var e = 0.0, time = 0.0, up = 0.0, lookX = 0.0, lookY = 0.0
    private var said = false, cut = false, gone = false
    private var from = Pose()
    private let slope = 0.6, middle = -8.5, away = ropeLength + tallness + 8

    private func span(_ t: Double, _ a: Double, _ b: Double) -> Double { return clamp((t - a) / (b - a), 0, 1) }
    private func out(_ t: Double) -> Double { return 1 - pow(1 - t, 3) }
    private func inOut(_ t: Double) -> Double {
        if t < 0.5 { return 4 * pow(t, 3) }
        return 1 - pow(2 - 2 * t, 3) / 2
    }

    var here: Bool { return phase == .enter || phase == .hold }
    private func go(_ to: Phase) { phase = to; e = 0 }

    func play(_ charged: Int, _ feeling: Mood) {
        level = charged; mood = feeling; said = false; cut = false; gone = false; lookX = 0; lookY = 0; up = 0
        go(.enter); step(0.0001)
    }
    func acknowledge() {
        if !here { return }
        mood = .happy; go(.ack); on(.ack)
    }
    func slash() {
        if !here { return }
        from = pose(); go(.slain); on(.slain)
    }

    private func pose() -> Pose {
        if phase == .slain { // if caught on the way in, he still ends up in place
            var p = Pose()
            if !calm { p.y = mix(from.y, 0, out(span(e, 0.12, 0.42))); p.swing = from.swing }
            return p
        }
        var p = Figure.idle(time, mood, calm)
        if calm { return p }
        p.swing = 0.014 * sin(time * 1.7)
        if phase == .enter {
            p.y = -away * (1 - inOut(span(e, 0, 1)))
            p.swing += 0.05 * exp(-2 * e) * sin(6 * e)
        }
        if phase == .ack && e < 1 {
            let s = abs(sin(e * 6.283)), fade = 1 - e
            p.y = -4.5 * s * fade
            p.squeeze = 1 + 0.1 * (s - 0.5) * fade
        }
        if phase == .exit {
            p.open = 1 - span(e, 0, 0.12)
            p.lean = 0
            p.y = -away * inOut(span(e, 0.05, 0.85))
        }
        return p
    }

    func step(_ dt: Double) {
        if phase == .hidden { return }
        e += dt; time += dt; up += dt
        if phase == .enter && !said && e >= 1.1 { said = true; on(.say) }
        if phase == .enter && e >= 1.4 { go(.hold) }
        if (phase == .hold && up >= 5) || (phase == .ack && e >= 1.6) { go(.exit); on(.hush) }
        if phase == .slain && !cut && e >= 0.2 { cut = true; on(.cut) }
        if phase == .slain && e >= 2.2 { gone = true; go(.exit); on(.hush) } // the ropes still have to go up
        if phase == .exit && e >= 0.9 { go(.hidden); on(.done); return }
        let near = 1 - exp(-dt * 11)
        lookX = mix(lookX, aimX, near)
        lookY = mix(lookY, aimY, near)
    }

    // The canvas is scaled to his units, with 0,0 where he stands when he is all the way down
    func paint(_ g: CGContext) {
        if phase == .hidden { return }
        let p = pose(), top = -ropeLength - tallness
        g.saveGState()
        g.translateBy(x: 0, y: CGFloat(top))
        g.rotate(by: CGFloat(p.swing))
        g.translateBy(x: 0, y: CGFloat(p.y - top))
        g.setFillColor(Figure.bar)
        for x in [-15.0, 15.0] { g.fill(CGRect(x: x - 0.45, y: top - 60, width: 0.9, height: 61 - top)) }
        g.addPath(Figure.box(-17.5, 0, 35, 2.6, 1.3))
        g.fillPath()
        if phase == .slain { slain(g) } else if !gone { Figure.draw(g, level, mood, lookX, lookY, p) }
        g.restoreGState()
    }

    // One stroke, a beat where nothing seems to have happened, then the top half slides off and both halves fade
    private func slain(_ g: CGContext) {
        let early = e < 0.12, face = early ? mood : Mood.dead, x = early ? lookX : 0, y = early ? lookY : 0
        let slide = calm ? 0 : 9 * pow(span(e, 0.45, 1.15), 2), left = 1 - inOut(span(e, 1.05, 1.6))
        func height(_ x: Double) -> Double { return middle - slope * x }
        let halves = slide > 0 ? [1.0, -1.0] : [0.0]
        for half in halves where left > 0 {
            g.saveGState()
            if half < 0 { g.translateBy(x: CGFloat(-slide), y: CGFloat(slide * slope)) }
            if half != 0 {
                g.addLines(between: [spot(-40, height(-40)), spot(40, height(40)), spot(40, half * 90), spot(-40, half * 90)])
                g.closePath()
                g.clip()
            }
            g.setAlpha(CGFloat(left))
            g.beginTransparencyLayer(auxiliaryInfo: nil) // each half fades as one piece
            Figure.draw(g, level, face, x, y, Pose())
            g.endTransparencyLayer()
            g.restoreGState()
        }
        // The blade: a thin crescent that is gone almost before you see it
        let head = span(e, 0, 0.1), tail = span(e, 0.07, 0.24)
        if calm || tail >= 1 || head <= tail { return }
        for (width, paint) in [(2.1, Figure.cap), (1.3, Figure.white)] {
            var edge: [CGPoint] = []
            for i in 0..<50 {
                let n = Double(i < 25 ? i : 49 - i) / 24, u = mix(tail, head, n), across = 32 - 64 * u
                let arc: Double = 5 * sin(Double.pi * u), thick: Double = (i < 25 ? -width : width) * sin(Double.pi * n)
                edge.append(spot(across, height(across) - arc + 2 + thick))
            }
            g.setFillColor(paint)
            g.addLines(between: edge)
            g.fillPath()
        }
    }
}
