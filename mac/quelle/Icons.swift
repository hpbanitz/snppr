import Cocoa

/// Zeichnungen der Werkzeugleiste im Raster 24 x 24, wie in snppr/result.html der Browsererweiterung.
/// Je Teil: Pfad und Strichstärke, 0 füllt.
enum Icons {
    private static let source: [String: [(String, CGFloat)]] = [
        "select": [("M6 3v16l4.2-4 2.6 6 2.7-1.2-2.6-5.8H19z", 0)],
        "arrow": [("M4 20 20 4M10.5 4H20v9.5", 2)], "line": [("M4 20 20 4", 2)],
        "pen": [("M3.5 16c3-9 6.5-11 7.5-8.5S7 17 10 17.5s4.5-7 6.5-6.5-1 5 4 4.5", 2)],
        "frame": [("M5 5H19a2 2 0 0 1 2 2V17a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2z", 2)],
        "stroke": [("M3.5 5h17", 1.5), ("M4 11h16", 3), ("M5.2 18.5h13.6", 5.5)],
        "fill": [("M9.8 1.6 16.8 8.6 10.8 14.6a1.5 1.5 0 0 1-2.1 0L3.8 9.7a1.5 1.5 0 0 1 0-2.1zM4 8.6h12.5", 2), ("M20 9.5c1.2 1.7 1.8 2.7 1.8 3.6a1.8 1.8 0 0 1-3.6 0c0-.9.6-1.9 1.8-3.6z", 0)],
        "text": [("M5 8V5h14v3M12 5v14M9 19h6", 2.4)],
        "crop": [("M7 2v15h15M2 7h15v15", 2)],
        "undo": [("M8 5 4 9l4 4M4 9h10a5 5 0 0 1 0 10h-3", 2)], "redo": [("m16 5 4 4-4 4M20 9H10a5 5 0 0 0 0 10h3", 2)],
        "delete": [("M5 7h14M10 7V4.5h4V7M7 7l1 12.5h8L17 7", 2)],
    ]
    private static let paths = source.mapValues { $0.map { (Symbols.path($0.0), $0.1) } }

    static func draw(_ name: String, _ r: NSRect, _ color: NSColor) {
        guard let c = NSGraphicsContext.current?.cgContext else { return }
        c.saveGState(); defer { c.restoreGState() }
        c.translateBy(x: r.minX, y: r.minY); c.scaleBy(x: r.width / 24, y: r.height / 24); c.setLineCap(.round); c.setLineJoin(.round)
        for (p, w) in paths[name] ?? [] {
            c.addPath(p); if w == 0 { c.setFillColor(color.cgColor); c.fillPath() } else { c.setStrokeColor(color.cgColor); c.setLineWidth(w); c.strokePath() }
        }
    }
}

/// Schieberegler, der das Ende eines Zugs meldet.
final class Slider: NSSlider {
    var ended: (() -> Void)?
    override func mouseDown(with event: NSEvent) { super.mouseDown(with: event); ended?() }
    override func keyDown(with event: NSEvent) { super.keyDown(with: event); ended?() }
}
