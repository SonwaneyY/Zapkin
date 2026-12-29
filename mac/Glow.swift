// A thin ribbon of light around the charging corner, bottom left. Purple up the side, orange along the bottom, two slow breaths.
import Foundation

final class Glow {
    let size: Int
    private let seconds = 5.0
    private let scale: Double, reach: Double, calm: Bool
    private var rim: [Double] = [], grain: [Double] = [], soft: [Double] = [], fall: [Double] = []
    private var e = 0.0, t = 5.0, fade = 1.0, ending = false

    init(_ screenW: Double, _ screenH: Double, _ density: Double, _ still: Bool) {
        scale = density
        calm = still
        reach = ((screenW + screenH) / 2 * 0.26).rounded()
        size = Int((reach * scale).rounded())
        for i in 0..<size { rim.append(1 - exp(-(Double(i) + 0.5) / scale / 1.6)) }
        for _ in 0..<4096 { grain.append(Double.random(in: -0.5...0.5) / 128) } // hides color steps
        for i in 0..<2048 { let u = Double(i) / 256; soft.append(exp(-pow(u, 1.3))); fall.append(exp(-u)) }
    }

    var on: Bool { return e < seconds }
    func stop() { ending = true }
    func step(_ dt: Double) {
        e += dt
        if !calm { t += dt }
        if ending { fade -= dt / 0.9; if fade <= 0 { e = seconds } }
    }

    private func ease(_ v: Double) -> Double {
        let x: Double = clamp(v, 0, 1), inner: Double = x * 6 - 15, sum: Double = x * inner + 10
        return x * x * x * sum
    }
    private func hash(_ x: Double, _ y: Double) -> Double {
        let seed: Double = x * 12.9898 + y * 78.233, n: Double = sin(seed) * 43758.5453
        return n - n.rounded(.down)
    }
    private func noise(_ x: Double, _ y: Double) -> Double {
        let ix = x.rounded(.down), iy = y.rounded(.down), fx = ease(x - ix), fy = ease(y - iy)
        let above = mix(hash(ix, iy), hash(ix + 1, iy), fx), below = mix(hash(ix, iy + 1), hash(ix + 1, iy + 1), fx)
        return mix(above, below, fy)
    }

    func draw(_ to: UnsafeMutablePointer<UInt32>) {
        for i in 0..<(size * size) { to[i] = 0 }
        if e >= seconds { return }
        let breath: Double = (1 - cos(4 * Double.pi * e / seconds)) / 2, swell: Double = calm ? 0.8 : breath
        let rise: Double = ease(e / 1.25) * ease((seconds - e) / 1.25), moving: Double = rise * (0.5 + 0.5 * breath)
        let steady: Double = (1 - cos(2 * Double.pi * e / seconds)) / 2, power: Double = fade * (calm ? steady : moving)
        let far = reach * mix(0.6, 1, swell), limit = far * far

        // Color and drift only depend on how far along the ribbon a pixel is
        let count = 2 * size - 1
        var flow = [Double](repeating: 0, count: count), red = flow, green = flow, blue = flow
        for i in 0..<count {
            let along = Double(i - size + 1) / scale / reach
            flow[i] = noise(along * 1.8 + t * 0.22, t * 0.18)
            let drift: Double = 0.2 + t * 0.06 + 0.12 * flow[i], turn: Double = 6.2832 * (along * 0.3 + drift)
            let raw: Double = clamp((0.35 + 0.5 * cos(turn)) / 0.7, 0, 1), m: Double = raw * raw * (3 - 2 * raw)
            red[i] = mix(0.25, 1, m).squareRoot()
            green[i] = mix(0.0729, 0.3844, m).squareRoot()
            blue[i] = mix(0.8464, 0.0196, m).squareRoot()
        }

        let thick: Double = mix(0.65, 1, swell)
        let edge = rim, dust = grain, near = soft, wideFall = fall
        func look(_ table: [Double], _ u: Double) -> Double { return u >= 7.99 ? 0 : table[Int(u * 256)] }
        for row in 0..<size {
            let y: Double = (Double(size - row) - 0.5) / scale
            for col in 0..<size {
                let x = (Double(col) + 0.5) / scale, square = x * x + y * y, part = square / limit
                if part >= 1 { break }
                let at = col + row, ends = (1 - part) * (1 - part)
                let loose: Double = 0.75 + 0.5 * flow[at], taper: Double = 0.5 + 0.5 * ends, thin: Double = 1 / (thick * loose * taper)
                let a: Double = thin / 10, b: Double = thin / 32, r: Double = thin / 58
                let bend = look(wideFall, square * r * r)
                let light = 1 - edge[col] * edge[size - 1 - row]
                let bodyX: Double = 1 - look(near, x * a), bodyY: Double = 1 - look(near, y * a), bodyEnd: Double = 1 - 0.5 * bend
                let bloomX: Double = 1 - look(near, x * b), bloomY: Double = 1 - look(near, y * b), bloomEnd: Double = 1 - 0.75 * bend
                let body: Double = 1 - bodyX * bodyY * bodyEnd, bloom: Double = 1 - bloomX * bloomY * bloomEnd
                let passLight: Double = 1 - 0.85 * light, passBody: Double = 1 - 0.7 * body, passBloom: Double = 1 - 0.46 * bloom
                let clear: Double = passLight * passBody * passBloom
                let faint = (1 - clear) * ends * power
                if faint < 0.004 { continue }
                let alpha = clamp(faint + dust[(row & 63) * 64 + (col & 63)], 0, 1)
                let white = 0.42 * light + 0.06 * body, f = 255 * alpha
                let pa = UInt32(f + 0.5) << 24, pr = UInt32(mix(red[at], 1, white) * f + 0.5) << 16
                let pg = UInt32(mix(green[at], 1, white) * f + 0.5) << 8, pb = UInt32(mix(blue[at], 1, white) * f + 0.5)
                to[row * size + col] = pa | pr | pg | pb
            }
        }
    }
}
