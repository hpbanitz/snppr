import Cocoa

/// Raue Striche: Rauschen verschiebt den Rand und reißt Löcher hinein. Verfahren und Zahlen wie editRoughen in snppr/edit.js.
/// Korn und Versatz wachsen mit der Strichstärke, aber nur bis Breite 8: Darüber würden aus Kreide Flecken.
enum Rough {
    static let titles = ["Vollstrich", "Strich leicht rau", "Strich wie Wachsstift", "Strich wie Kreide", "Textmarker"]
    private struct Entry { let note: Note, grow: CGFloat, mask: CGImage, rect: CGRect }
    private static var cache: [Entry] = []

    /// Zeichnet `shape` rau in der Farbe. `shape` malt den Strich deckend, um den übergebenen Betrag verbreitert.
    static func paint(_ c: CGContext, _ note: Note, _ color: NSColor, _ grow: CGFloat, _ shape: @escaping (Note, CGContext, NSColor, CGFloat) -> Void) {
        // Das Korn hängt am Objekt, nicht am Bild: Beim Verschieben bleibt es gleich und muss nicht neu gerechnet werden.
        let key = note.moved(-note.a.x, -note.a.y).with { $0.color = 0; $0.alpha = nil; $0.fill = nil; $0.fillAlpha = nil; $0.grid = nil; $0.bare = nil }, entry: Entry
        if let i = cache.firstIndex(where: { $0.grow == grow && $0.note == key }) { entry = cache.remove(at: i) }
        else { guard let e = make(key, grow, shape) else { shape(note, c, color, grow); return }; entry = e }
        cache.append(entry); if cache.count > 40 { cache.removeFirst() }
        let r = entry.rect.offsetBy(dx: note.a.x, dy: note.a.y)
        c.saveGState(); c.translateBy(x: r.minX, y: r.maxY); c.scaleBy(x: 1, y: -1); let q = CGRect(origin: .zero, size: r.size)
        c.interpolationQuality = .high; c.clip(to: q, mask: entry.mask); c.setFillColor(color.cgColor); c.fill(q); c.restoreGState()
    }

    private static func make(_ n: Note, _ grow: CGFloat, _ shape: (Note, CGContext, NSColor, CGFloat) -> Void) -> Entry? {
        let level = min(3, max(1, n.rough ?? 0)), pen = Double(max(0.5, min(n.width, 8 * (n.unit ?? 1)))), shift = pen * [0, 0.35, 0.4, 0.5][level]
        let r = n.extent.insetBy(dx: -(n.width * 3 + 2 * grow + 10), dy: -(n.width * 3 + 2 * grow + 10)).integral, w = Int(r.width), h = Int(r.height)
        if w < 1 || h < 1 || w * h > 60_000_000 { return nil }
        let gray = CGColorSpaceCreateDeviceGray()
        func layer(_ grow: CGFloat) -> CGContext? {
            guard let c = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w, space: gray, bitmapInfo: CGImageAlphaInfo.none.rawValue) else { return nil }
            c.translateBy(x: 0, y: CGFloat(h)); c.scaleBy(x: 1, y: -1); c.translateBy(x: -r.minX, y: -r.minY); shape(n, c, .white, grow); return c
        }
        // Nur wo der verbreiterte Strich liegt, kann etwas ankommen; der Rest bleibt leer.
        guard let a = layer(grow), let b = layer(grow + CGFloat(shift) + 2), let o = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w, space: gray, bitmapInfo: CGImageAlphaInfo.none.rawValue),
              let src = a.data?.assumingMemoryBound(to: UInt8.self), let near = b.data?.assumingMemoryBound(to: UInt8.self), let out = o.data?.assumingMemoryBound(to: UInt8.self) else { return nil }
        let edge = Noise.shared3, grain = Noise.shared8, f = [0, 0.7, 1, 1.3][level] / pen, g = 2.6 / pen, bias = [0, 0, 3.1, 4.2][level], x0 = Double(r.minX), y0 = Double(r.minY)
        DispatchQueue.concurrentPerform(iterations: h) { y in
            for x in 0..<w where near[y * w + x] > 0 {
                let px = Double(x) + x0, py = Double(y) + y0
                let dx = max(-1, min(1, 2 * edge.sum(0, px * f, py * f))) * shift, dy = max(-1, min(1, 2 * edge.sum(1, px * f, py * f))) * shift
                let sx = Double(x) + dx, sy = Double(y) + dy, ix = Int(sx.rounded(.down)), iy = Int(sy.rounded(.down)); if ix < 0 || iy < 0 || ix + 1 >= w || iy + 1 >= h { continue }
                let tx = sx - Double(ix), ty = sy - Double(iy), k = iy * w + ix
                var v = (Double(src[k]) * (1 - tx) + Double(src[k + 1]) * tx) * (1 - ty) + (Double(src[k + w]) * (1 - tx) + Double(src[k + w + 1]) * tx) * ty
                if v > 0 && level > 1 { v *= max(0, min(1, 9 * (grain.sum(0, px * g, py * g) + 1) / 2 - bias)) }
                out[y * w + x] = UInt8(max(0, min(255, v.rounded())))
            }
        }
        return o.makeImage().map { Entry(note: n, grow: grow, mask: $0, rect: r) }
    }

    /// Rauschen wie feTurbulence (fractalNoise, zwei Stufen) nach dem Rechenweg der SVG-Norm.
    private final class Noise {
        static let shared3 = Noise(3), shared8 = Noise(8)
        private let lattice: UnsafeMutablePointer<Int>, grad: UnsafeMutablePointer<Double>
        private init(_ seed: Int) {
            let n = 256, size = 2 * n + 2; lattice = .allocate(capacity: size); grad = .allocate(capacity: 4 * size * 2); var s = seed
            func random() -> Int { s = 16807 * (s % 127773) - 2836 * (s / 127773); if s <= 0 { s += 2147483647 }; return s }
            for k in 0..<4 { for i in 0..<n {
                lattice[i] = i; let x = Double(random() % (2 * n) - n) / Double(n), y = Double(random() % (2 * n) - n) / Double(n), l = max(1e-9, hypot(x, y)), at = (k * size + i) * 2
                grad[at] = x / l; grad[at + 1] = y / l
            } }
            for i in stride(from: n - 1, to: 0, by: -1) { let j = random() % n, t = lattice[i]; lattice[i] = lattice[j]; lattice[j] = t }
            for i in 0..<n + 2 { lattice[n + i] = lattice[i]; for k in 0..<4 { for q in 0..<2 { grad[(k * size + n + i) * 2 + q] = grad[(k * size + i) * 2 + q] } } }
        }
        @inline(__always) func sum(_ k: Int, _ x: Double, _ y: Double) -> Double { one(k, x, y) + one(k, 2 * x, 2 * y) / 2 }
        @inline(__always) private func one(_ k: Int, _ x: Double, _ y: Double) -> Double {
            let tx = x + 4096, ty = y + 4096, fx = tx.rounded(.down), fy = ty.rounded(.down), bx0 = Int(fx) & 255, by0 = Int(fy) & 255, bx1 = (bx0 + 1) & 255, by1 = (by0 + 1) & 255
            let rx0 = tx - fx, ry0 = ty - fy, rx1 = rx0 - 1, ry1 = ry0 - 1, i = lattice[bx0], j = lattice[bx1], base = k * 514
            @inline(__always) func g(_ b: Int, _ u: Double, _ v: Double) -> Double { let a = (base + b) * 2; return u * grad[a] + v * grad[a + 1] }
            let sx = rx0 * rx0 * (3 - 2 * rx0), sy = ry0 * ry0 * (3 - 2 * ry0)
            let u = g(lattice[i + by0], rx0, ry0), v = g(lattice[j + by0], rx1, ry0), a = u + sx * (v - u)
            let p = g(lattice[i + by1], rx0, ry1), q = g(lattice[j + by1], rx1, ry1), b = p + sx * (q - p)
            return a + sy * (b - a)
        }
    }
}
