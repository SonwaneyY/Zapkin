// The speech bubble, dark or light like the rest of the Mac. The pointer is on the right, toward him.
import AppKit

@MainActor
final class Bubble {
    private static let line = 18.0, maxText = 192.0, side = 12.0, above = 8.0, below = 9.0
    let width: Double, height: Double // in points
    private let lines: [String]
    private static let font = NSFont.systemFont(ofSize: 13, weight: .semibold)

    private static func measure(_ s: String) -> Double { return Double((s as NSString).size(withAttributes: [.font: font]).width) }
    private static func wrap(_ text: String, _ limit: Double) -> [String] {
        var rows: [String] = [], row = ""
        for part in text.split(separator: " ") {
            let word = String(part), longer = row.isEmpty ? word : row + " " + word
            if !row.isEmpty && measure(longer) > limit { rows.append(row); row = word } else { row = longer }
        }
        rows.append(row)
        return rows
    }

    init(_ text: String) {
        // Lines of about the same length: the narrowest width that does not add a line
        let count = Bubble.wrap(text, Bubble.maxText).count
        var limit = Bubble.maxText
        while limit > 40 && Bubble.wrap(text, limit - 2).count == count { limit -= 2 }
        lines = Bubble.wrap(text, limit)
        let widest = lines.map { Bubble.measure($0) }.max() ?? 0
        width = widest.rounded(.up) + 2 * Bubble.side
        height = Bubble.above + Bubble.below + Bubble.line * Double(lines.count)
    }

    // right and top place the bubble. The canvas is scaled to points, with y going down.
    func draw(_ g: CGContext, _ right: Double, _ top: Double, _ alpha: Double) {
        let light = NSApp.effectiveAppearance.bestMatch(from: [.aqua, .darkAqua]) != .darkAqua
        let left = right - width, tip = top + 17
        let shape = CGMutablePath()
        shape.addPath(Figure.box(left, top, width, height, 12))
        let point = CGMutablePath()
        point.move(to: CGPoint(x: right - 1, y: tip - 6))
        point.addLine(to: CGPoint(x: right, y: tip - 6))
        point.addLine(to: CGPoint(x: right + 6, y: tip))
        point.addLine(to: CGPoint(x: right, y: tip + 6))
        point.addLine(to: CGPoint(x: right - 1, y: tip + 6))
        point.closeSubpath()
        shape.addPath(point)

        g.saveGState()
        g.setAlpha(CGFloat(alpha))
        g.beginTransparencyLayer(auxiliaryInfo: nil)
        g.setStrokeColor(NSColor(srgbRed: light ? 0 : 1, green: light ? 0 : 1, blue: light ? 0 : 1, alpha: 0.18).cgColor)
        g.setLineWidth(2)
        g.setLineJoin(.round)
        g.addPath(shape)
        g.strokePath()
        g.setFillColor(light ? CGColor(srgbRed: 1, green: 1, blue: 1, alpha: 1) : color(0xFF1F1F22).cgColor)
        g.addPath(shape)
        g.fillPath()
        let ink = light ? color(0xFF18181B) : NSColor.white, words: [NSAttributedString.Key: Any] = [.font: Bubble.font, .foregroundColor: ink]
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(cgContext: g, flipped: true)
        for (n, text) in lines.enumerated() {
            let high = Double((text as NSString).size(withAttributes: words).height)
            let y = top + Bubble.above + (Double(n) + 0.5) * Bubble.line - high / 2
            (text as NSString).draw(at: NSPoint(x: left + Bubble.side, y: y), withAttributes: words)
        }
        NSGraphicsContext.restoreGraphicsState()
        g.endTransparencyLayer()
        g.restoreGState()
    }
}
