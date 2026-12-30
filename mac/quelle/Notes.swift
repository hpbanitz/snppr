import Cocoa

enum Tool: String, Codable, CaseIterable {
    case none, arrow, frame, text, number, marker, redact, crop
    var title: String { ["Auswählen", "Pfeil", "Rahmen", "Text", "Nummer", "Marker", "Schwärzen", "Zuschneiden"][Tool.allCases.firstIndex(of: self)!] }
    var symbol: String { ["cursorarrow", "arrow.up.right", "rectangle", "textformat", "1.circle", "highlighter", "rectangle.fill", "crop"][Tool.allCases.firstIndex(of: self)!] }
    var help: String { ["Objekt anklicken, verschieben oder ändern; Rücktaste löscht", "Pfeil ziehen; mit Umschalt gerade", "Rahmen aufziehen; mit Umschalt quadratisch", "Stelle anklicken und schreiben; Cmd+Enter übernimmt", "Fortlaufende Nummern setzen", "Stelle farbig hervorheben", "Stelle deckend schwärzen", "Ausschnitt aufziehen"][Tool.allCases.firstIndex(of: self)!] }
}

/// Ein eingesetztes Objekt samt Aussehen, Maße in Bildpunkten des Bildes.
struct Note: Codable, Equatable {
    var kind: Tool, a = CGPoint.zero, b = CGPoint.zero, text = ""
    var color = 0xD63B2F, width: CGFloat = 4, fontSize: CGFloat = 22, font = "", bold = true, dash = false, halo = false, filled = false
    /// Pfeil: 0 Pfeil, 1 beidseitig, 2 Linie. Rahmen: 0 eckig, 1 rund, 2 Ellipse. Text: 0 frei, 1 Kasten. Nummer: 0 Kreis, 1 Ring, 2 Quadrat.
    var shape = 0

    func with(_ f: (inout Note) -> Void) -> Note { var n = self; f(&n); return n }
    func moved(_ dx: CGFloat, _ dy: CGFloat) -> Note { with { $0.a.x += dx; $0.a.y += dy; $0.b.x += dx; $0.b.y += dy } }
    var rect: CGRect { CGRect(x: min(a.x, b.x), y: min(a.y, b.y), width: abs(a.x - b.x), height: abs(a.y - b.y)) }
    var hasEnds: Bool { kind == .arrow }
    var hasCorners: Bool { kind == .frame || kind == .marker || kind == .redact }
    var handles: [CGPoint] {
        if hasEnds { return [a, b] }; if !hasCorners { return [] }
        let r = rect; return [CGPoint(x: r.minX, y: r.minY), CGPoint(x: r.maxX, y: r.minY), CGPoint(x: r.maxX, y: r.maxY), CGPoint(x: r.minX, y: r.maxY)]
    }
    var ns: NSColor { NSColor(hex: color) }
    static func bright(_ c: Int) -> Bool { Double(c >> 16 & 255) * 0.299 + Double(c >> 8 & 255) * 0.587 + Double(c & 255) * 0.114 > 160 }
    private var onColor: NSColor { Note.bright(color) ? Theme.text : .white }
    private var haloColor: NSColor { Note.bright(color) ? NSColor(hex: 0x202A2C) : .white }

    func makeFont(_ zoom: CGFloat = 1) -> NSFont {
        let px = max(4, fontSize * zoom)
        if font.isEmpty { return .systemFont(ofSize: px, weight: bold ? .semibold : .regular) }
        return NSFontManager.shared.font(withFamily: font, traits: bold ? .boldFontMask : [], weight: bold ? 9 : 5, size: px) ?? .systemFont(ofSize: px, weight: bold ? .semibold : .regular)
    }
    private func attr(_ c: NSColor) -> [NSAttributedString.Key: Any] { [.font: makeFont(), .foregroundColor: c] }
    var textSize: CGSize { ((text.isEmpty ? "M" : text) as NSString).size(withAttributes: attr(.black)) }
    private var pad: CGSize { shape == 1 ? CGSize(width: fontSize * 0.45, height: fontSize * 0.22) : .zero }

    var bounds: CGRect {
        switch kind {
        case .text: let s = textSize; return CGRect(x: a.x, y: a.y, width: s.width + 2 * pad.width, height: s.height + 2 * pad.height)
        case .number: let d = fontSize * (text.count > 2 ? 2 : 1.6); return CGRect(x: a.x - d / 2, y: a.y - d / 2, width: d, height: d)
        default: return rect
        }
    }
    func hit(_ p: CGPoint, _ slack: CGFloat) -> Bool {
        if kind == .arrow {
            let dx = b.x - a.x, dy = b.y - a.y, l = dx * dx + dy * dy, t = l == 0 ? 0 : max(0, min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / l))
            return hypot(p.x - a.x - t * dx, p.y - a.y - t * dy) <= max(width * 1.6, slack)
        }
        let m = slack / 2 + (kind == .frame ? width / 2 : 0); return bounds.insetBy(dx: -m, dy: -m).contains(p)
    }

    func paint(_ c: CGContext) {
        c.saveGState(); defer { c.restoreGState() }
        let h = max(2, width * 0.7)
        switch kind {
        case .arrow: if halo { arrow(c, haloColor, h) }; arrow(c, ns, 0)
        case .frame:
            var r = rect; r.size.width = max(1, r.width); r.size.height = max(1, r.height)
            let q = min(width * 2.6, min(r.width, r.height) / 2.01)
            let path = shape == 2 ? CGPath(ellipseIn: r, transform: nil) : shape == 1 ? CGPath(roundedRect: r, cornerWidth: q, cornerHeight: q, transform: nil) : CGPath(rect: r, transform: nil)
            if filled { c.addPath(path); c.setFillColor(ns.withAlphaComponent(0.24).cgColor); c.fillPath() }
            if halo { c.addPath(path); pen(c, haloColor, width + 2 * h); c.strokePath() }
            c.addPath(path); pen(c, ns, width); c.strokePath()
        case .marker: c.setBlendMode(.multiply); c.setFillColor(ns.withAlphaComponent(0.5).cgColor); c.fill(rect)
        case .redact: c.setShouldAntialias(false); c.setFillColor(.black); c.fill(rect.integral)
        case .text:
            let r = bounds
            if shape == 1 { c.addPath(CGPath(roundedRect: r, cornerWidth: fontSize * 0.25, cornerHeight: fontSize * 0.25, transform: nil)); c.setFillColor(ns.cgColor); c.fillPath() }
            let at = CGPoint(x: a.x + pad.width, y: a.y + pad.height)
            if halo && shape == 0 {
                var o = attr(haloColor); o[.strokeColor] = haloColor; o[.strokeWidth] = 22; c.setLineJoin(.round); (text as NSString).draw(at: at, withAttributes: o)
            }
            (text as NSString).draw(at: at, withAttributes: attr(shape == 1 ? onColor : ns))
        case .number:
            let r = bounds, q = r.width * 0.2, path = shape == 2 ? CGPath(roundedRect: r, cornerWidth: q, cornerHeight: q, transform: nil) : CGPath(ellipseIn: r, transform: nil)
            c.addPath(path); c.setFillColor((shape == 1 ? .white : ns).cgColor); c.fillPath()
            if shape == 1 { let w = r.width * 0.1; c.setStrokeColor(ns.cgColor); c.setLineWidth(w); c.strokeEllipse(in: r.insetBy(dx: w / 2, dy: w / 2)) }
            let f = makeFont(), s = (text as NSString).size(withAttributes: attr(.black)), col = shape == 1 ? ns : onColor
            // Ziffern nach ihrer Versalhöhe mittig setzen
            (text as NSString).draw(at: CGPoint(x: r.midX - s.width / 2, y: r.midY + f.capHeight / 2 - f.ascender), withAttributes: attr(col))
        case .none, .crop: break
        }
    }
    private func pen(_ c: CGContext, _ col: NSColor, _ w: CGFloat) {
        c.setStrokeColor(col.cgColor); c.setLineWidth(w); c.setLineJoin(.round); c.setLineCap(.round)
        if dash { c.setLineDash(phase: 0, lengths: [width * 2.6, width * 2.2]) }
    }
    private func arrow(_ c: CGContext, _ col: NSColor, _ grow: CGFloat) {
        let len = hypot(b.x - a.x, b.y - a.y); if len < 2 { return }
        let dx = (b.x - a.x) / len, dy = (b.y - a.y) / len, head = shape == 2 ? 0 : min(len * (shape == 1 ? 0.45 : 0.7), width * 3.6 + 6)
        let e = CGPoint(x: b.x - dx * head * 0.8, y: b.y - dy * head * 0.8), s = shape == 1 ? CGPoint(x: a.x + dx * head * 0.8, y: a.y + dy * head * 0.8) : a
        pen(c, col, width + 2 * grow); c.move(to: s); c.addLine(to: e); c.strokePath(); c.setLineDash(phase: 0, lengths: [])
        func tip(_ t: CGPoint, _ dx: CGFloat, _ dy: CGFloat) {
            let h = head * 0.52
            c.addLines(between: [t, CGPoint(x: t.x - dx * head - dy * h, y: t.y - dy * head + dx * h), CGPoint(x: t.x - dx * head * 0.8, y: t.y - dy * head * 0.8), CGPoint(x: t.x - dx * head + dy * h, y: t.y - dy * head - dx * h)])
            c.closePath(); c.setFillColor(col.cgColor); c.setLineWidth(1.5 + 2 * grow); c.drawPath(using: .fillStroke)
        }
        if head > 0 { tip(b, dx, dy) }; if shape == 1 { tip(a, -dx, -dy) }
    }

    /// Dieselbe Form an derselben Stelle, aber mit dem Aussehen einer Vorlage.
    func styled(_ s: Note) -> Note { with { $0.color = s.color; $0.width = s.width; $0.fontSize = s.fontSize; $0.font = s.font; $0.bold = s.bold; $0.dash = s.dash; $0.halo = s.halo; $0.filled = s.filled; $0.shape = s.shape } }
    func sameStyle(_ s: Note) -> Bool { color == s.color && abs(width - s.width) < 0.1 && abs(fontSize - s.fontSize) < 0.1 && font == s.font && bold == s.bold && dash == s.dash && halo == s.halo && filled == s.filled && shape == s.shape }
    func scaled(_ k: CGFloat) -> Note { with { $0.width *= k; $0.fontSize *= k } }
}

/// Vorgefertigte Varianten je Werkzeug und das zuletzt benutzte Aussehen (in Punkten gemerkt, damit es auf jedem Bildschirm gleich groß wirkt).
enum Styles {
    static let red = 0xD63B2F, amber = 0xFFB52E, petrol = 0x0B7F86, blue = 0x2B5FD9, green = 0x3FB950, pink = 0xF05CA8, yellow = 0xFFDD00, dark = 0x1D2B2D, white = 0xFFFFFF
    static let palette = [red, amber, green, petrol, blue, dark, white]

    static func presets(_ t: Tool, _ k: CGFloat) -> [Note] {
        func n(_ c: Int, _ w: CGFloat, _ f: (inout Note) -> Void = { _ in }) -> Note { var q = Note(kind: t); q.color = c; q.width = w; f(&q); return q.scaled(k) }
        switch t {
        case .arrow: return [n(red, 4), n(red, 7) { $0.halo = true }, n(petrol, 4) { $0.shape = 1 }, n(red, 3) { $0.dash = true }, n(dark, 2), n(amber, 3) { $0.shape = 2 }]
        case .frame: return [n(red, 4) { $0.shape = 1 }, n(red, 4) { $0.shape = 2 }, n(amber, 4) { $0.shape = 1; $0.filled = true }, n(petrol, 3) { $0.dash = true }, n(red, 4) { $0.shape = 1; $0.halo = true }, n(dark, 2)]
        case .text: return [n(red, 4), n(red, 4) { $0.shape = 1 }, n(amber, 4) { $0.shape = 1 }, n(petrol, 4) { $0.shape = 1 }, n(red, 4) { $0.halo = true; $0.fontSize = 30 }, n(dark, 4) { $0.bold = false; $0.fontSize = 18 }]
        case .number: return [n(red, 4), n(petrol, 4), n(amber, 4), n(red, 4) { $0.shape = 1 }, n(blue, 4) { $0.shape = 2 }, n(dark, 4) { $0.shape = 2 }]
        case .marker: return [n(yellow, 4), n(green, 4), n(pink, 4), n(blue, 4)]
        default: return [n(0, 4)]
        }
    }
    static func current(_ t: Tool, _ k: CGFloat) -> Note {
        if let d = Settings.data("Stil." + t.rawValue), let n = try? JSONDecoder().decode(Note.self, from: d), n.kind == t { return n.scaled(k) }
        return presets(t, k)[0]
    }
    static func remember(_ n: Note, _ k: CGFloat) {
        if n.kind == .redact || n.kind == .crop { return }
        Settings.set("Stil." + n.kind.rawValue, try? JSONEncoder().encode(n.scaled(1 / k).with { $0.text = ""; $0.a = .zero; $0.b = .zero }))
    }
}
