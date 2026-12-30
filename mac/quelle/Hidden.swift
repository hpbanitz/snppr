import Cocoa

/// Verwischen und Verpixeln: Mittelwerte eines groben Rasters, danach weich oder als Kästchen vergrößert.
/// Ins Bild kommen nur diese Mittelwerte, nie das Original. Verfahren wie editBlur in snppr/edit.js.
enum Hidden {
    static let blur = -1, pixel = -2
    private struct Entry { let source: CGImage, fill: Int, grid: Int, rect: CGRect, image: CGImage }
    private static var cache: [Entry] = []
    static func forget() { cache = [] }

    /// Füllt den bereits gesetzten Ausschnitt; `area` ist das umgebende Rechteck der Fläche.
    static func paint(_ c: CGContext, _ img: CGImage?, _ fill: Int, _ grid: CGFloat, _ area: CGRect) {
        // Die graue Fläche verdeckt das Original auch dann, wenn die Mittelwerte einmal nicht zu rechnen wären.
        c.setFillColor(NSColor(hex: 0x8A8F94).cgColor); c.fill(area.insetBy(dx: -1, dy: -1))
        guard let img = img else { sample(c, fill, area); return }
        guard let e = entry(img, fill, max(2, Int(grid.rounded())), area) else { return }
        c.interpolationQuality = fill == pixel ? .none : .high; ImageOut.put(e.image, e.rect, c)
    }

    private static func entry(_ img: CGImage, _ fill: Int, _ n: Int, _ area: CGRect) -> Entry? {
        // Das Raster liegt fest am Bild, damit es beim Verschieben nicht mitwandert.
        func range(_ a: CGFloat, _ b: CGFloat, _ end: Int) -> (Int, Int) { (max(0, Int((a / CGFloat(n)).rounded(.down)) - 1) * n, min(end, (Int((b / CGFloat(n)).rounded(.up)) + 1) * n)) }
        let (x, x2) = range(area.minX, area.maxX, img.width), (y, y2) = range(area.minY, area.maxY, img.height); if x2 <= x || y2 <= y { return nil }
        let r = CGRect(x: x, y: y, width: x2 - x, height: y2 - y)
        if let i = cache.firstIndex(where: { $0.source === img && $0.fill == fill && $0.grid == n && $0.rect == r }) { return cache[i] }
        guard var k = img.cropping(to: r) else { return nil }
        let cols = (x2 - x + n - 1) / n, rows = (y2 - y + n - 1) / n
        func scaled(_ from: CGImage, _ w: Int, _ h: Int) -> CGImage? { ImageOut.draw(w, h, opaque: true) { $0.interpolationQuality = .high; ImageOut.put(from, CGRect(x: 0, y: 0, width: w, height: h), $0) } }
        // In Schritten verkleinern, damit wirklich gemittelt und nicht nur einzelne Bildpunkte übernommen werden.
        var step = 1; while step * 2 < n { step *= 2 }
        while step >= 1 { guard let q = scaled(k, cols * step, rows * step) else { return nil }; k = q; step /= 2 }
        if fill == blur { guard let q = scaled(k, cols * 4, rows * 4) else { return nil }; k = q }
        let e = Entry(source: img, fill: fill, grid: n, rect: r, image: k); cache.append(e); if cache.count > 30 { cache.removeFirst() }; return e
    }

    /// Muster für Knöpfe und Vorschauen ohne Bild.
    static func sample(_ c: CGContext, _ fill: Int, _ r: CGRect) {
        let dark = NSColor(hex: 0x5B646D), light = NSColor(hex: 0xDFE4E8)
        if fill == blur { NSGraphicsContext.saveGraphicsState(); NSGraphicsContext.current = NSGraphicsContext(cgContext: c, flipped: true); NSGradient(colors: [dark, light, dark])?.draw(in: r, angle: 0); NSGraphicsContext.restoreGraphicsState(); return }
        let s: CGFloat = 4; c.setFillColor(light.cgColor); c.fill(r); c.setFillColor(dark.cgColor)
        for i in 0..<Int((r.width / s).rounded(.up)) { for j in 0..<Int((r.height / s).rounded(.up)) where (i + j) % 2 == 0 { c.fill(CGRect(x: r.minX + CGFloat(i) * s, y: r.minY + CGFloat(j) * s, width: s, height: s).intersection(r)) } }
    }
}
