import Cocoa

enum Tool: String, Codable, CaseIterable {
    case none, arrow, line, pen, frame, text, number, symbol, marker, redact, crop
    var title: String { ["Auswählen", "Pfeil", "Linie", "Freihand", "Rahmen", "Text", "Nummer", "Symbol", "Marker", "Schwärzen", "Zuschneiden"][Tool.allCases.firstIndex(of: self)!] }
    var symbol: String { ["cursorarrow", "arrow.up.right", "line.diagonal", "scribble", "rectangle", "textformat", "1.circle", "star", "highlighter", "rectangle.fill", "crop"][Tool.allCases.firstIndex(of: self)!] }
    var help: String { ["Objekt anklicken, verschieben oder ändern; Rücktaste löscht", "Pfeil ziehen; mit Umschalt waagerecht, senkrecht oder schräg", "Gerade Linie ziehen; mit Umschalt waagerecht, senkrecht oder schräg", "Freihändig zeichnen", "Rahmen aufziehen; mit Umschalt quadratisch", "Stelle anklicken und schreiben; Cmd+Enter übernimmt", "Nummern oder Buchstaben setzen, zählt von selbst weiter; Doppelklick ändert", "Symbol setzen: anklicken oder aufziehen", "Stelle farbig hervorheben", "Stelle deckend schwärzen", "Ausschnitt aufziehen"][Tool.allCases.firstIndex(of: self)!] }
}

/// Ein eingesetztes Objekt samt Aussehen, Maße in Bildpunkten des Bildes.
struct Note: Codable, Equatable {
    var kind: Tool, a = CGPoint.zero, b = CGPoint.zero, text = ""
    var color = 0xD63B2F, width: CGFloat = 4, fontSize: CGFloat = 22, font = "", bold = true, dash = false, halo = false, filled = false
    /// Pfeil: 0 Pfeil, 1 beidseitig, 2 Linie. Rahmen: 0 eckig, 1 rund, 2 Ellipse. Text: 0 frei, 1 Kasten. Nummer: 0 Kreis, 1 Ring, 2 Quadrat.
    var shape = 0
    // Seit 1.4.0; wahlfrei, damit ältere Aufnahmen lesbar bleiben.
    /// Strich: 0 Vollstrich, 1 leicht rau, 2 Wachsstift, 3 Kreide, 4 Textmarker.
    var rough: Int?
    /// Bildpunkte je Punkt des Bildschirms, an dem das Objekt entstand.
    var unit: CGFloat?
    /// Freihand: alle Punkte. Symbol: sein Name. Nummer: Zählweise "1", "A" oder "a".
    var pts: [CGPoint]?, symbol: String?, count: String?

    func with(_ f: (inout Note) -> Void) -> Note { var n = self; f(&n); return n }
    func moved(_ dx: CGFloat, _ dy: CGFloat) -> Note { with { $0.a.x += dx; $0.a.y += dy; $0.b.x += dx; $0.b.y += dy; $0.pts = $0.pts?.map { CGPoint(x: $0.x + dx, y: $0.y + dy) } } }
    var rect: CGRect { CGRect(x: min(a.x, b.x), y: min(a.y, b.y), width: abs(a.x - b.x), height: abs(a.y - b.y)) }
    /// Umgebendes Rechteck ohne Strich, bei Freihand über alle Punkte.
    var extent: CGRect {
        guard let p = pts, let f = p.first else { return rect }
        var l = f.x, t = f.y, r = f.x, b = f.y; for q in p { l = min(l, q.x); r = max(r, q.x); t = min(t, q.y); b = max(b, q.y) }
        return CGRect(x: l, y: t, width: r - l, height: b - t)
    }
    var hasEnds: Bool { kind == .arrow || kind == .line }
    var hasCorners: Bool { kind == .frame || kind == .marker || kind == .redact || kind == .symbol }
    /// Objekte mit wählbarem Strich.
    static let stroked: Set<Tool> = [.arrow, .line, .pen, .frame]
    var handles: [CGPoint] {
        if hasEnds { return [a, b] }; if !hasCorners { return [] }
        let r = rect; return [CGPoint(x: r.minX, y: r.minY), CGPoint(x: r.maxX, y: r.minY), CGPoint(x: r.maxX, y: r.maxY), CGPoint(x: r.minX, y: r.maxY)]
    }
    var ns: NSColor { NSColor(hex: color) }
    static func bright(_ c: Int) -> Bool { Double(c >> 16 & 255) * 0.299 + Double(c >> 8 & 255) * 0.587 + Double(c & 255) * 0.114 > 165 }
    private var onColor: NSColor { Note.bright(color) ? NSColor(hex: Styles.deep) : .white }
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
        case .pen: return extent.insetBy(dx: -width / 2, dy: -width / 2)
        default: return rect
        }
    }
    func hit(_ p: CGPoint, _ slack: CGFloat) -> Bool {
        func near(_ a: CGPoint, _ b: CGPoint, _ far: CGFloat) -> Bool {
            let dx = b.x - a.x, dy = b.y - a.y, l = dx * dx + dy * dy, t = l == 0 ? 0 : max(0, min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / l))
            return hypot(p.x - a.x - t * dx, p.y - a.y - t * dy) <= far
        }
        if hasEnds { return near(a, b, max(width * (kind == .arrow ? 1.6 : 0.7), slack)) }
        if let l = pts, kind == .pen { return zip(l, l.dropFirst()).contains { near($0, $1, max(width * 0.7, slack)) } }
        let m = slack / 2 + (kind == .frame ? width / 2 : 0); return bounds.insetBy(dx: -m, dy: -m).contains(p)
    }

    func paint(_ c: CGContext) {
        c.saveGState(); defer { c.restoreGState() }
        let h = max(2, width * 0.7)
        switch kind {
        case .arrow, .line, .pen, .frame:
            if kind == .frame && filled { c.addPath(framePath); c.setFillColor(ns.withAlphaComponent(0.24).cgColor); c.fillPath() }
            if rough == 4 {     // Deckkraft gilt für das ganze Objekt, sonst wären Überlappungen dunkler
                c.setBlendMode(.multiply); c.setAlpha(0.5); c.beginTransparencyLayer(auxiliaryInfo: nil); c.setBlendMode(.normal); c.setAlpha(1); outline(c, ns, 0); c.endTransparencyLayer(); return
            }
            for (col, grow) in halo ? [(haloColor, h), (ns, 0)] : [(ns, 0)] {
                if (rough ?? 0) > 0 { Rough.paint(c, self, col, grow) { $0.outline($1, $2, $3) } } else { outline(c, col, grow) }
            }
        case .symbol: Symbols.paint(c, symbol ?? "check", rect, ns, onColor)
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
    private var framePath: CGPath {
        var r = rect; r.size.width = max(1, r.width); r.size.height = max(1, r.height)
        let q = min(width * 2.6, min(r.width, r.height) / 2.01)
        return shape == 2 ? CGPath(ellipseIn: r, transform: nil) : shape == 1 ? CGPath(roundedRect: r, cornerWidth: q, cornerHeight: q, transform: nil) : CGPath(rect: r, transform: nil)
    }
    /// Der Strich eines Objekts in einer Farbe, um `grow` nach beiden Seiten verbreitert.
    private func outline(_ c: CGContext, _ col: NSColor, _ grow: CGFloat) {
        if kind == .arrow { arrow(c, col, grow); return }
        if kind == .frame { c.addPath(framePath) }
        else if let p = pts, p.count > 1, kind == .pen {       // weiche Kurve durch die Mitten zwischen den Punkten
            c.move(to: p[0]); for i in 1..<p.count - 1 { c.addQuadCurve(to: CGPoint(x: (p[i].x + p[i + 1].x) / 2, y: (p[i].y + p[i + 1].y) / 2), control: p[i]) }; c.addLine(to: p[p.count - 1])
        } else { c.move(to: a); c.addLine(to: b) }
        pen(c, col, width + 2 * grow); c.strokePath(); c.setLineDash(phase: 0, lengths: [])
    }
    private func pen(_ c: CGContext, _ col: NSColor, _ w: CGFloat) {
        c.setStrokeColor(col.cgColor); c.setLineWidth(w); c.setLineJoin(.round); c.setLineCap(rough == 4 && (kind == .line || kind == .pen) ? .butt : .round)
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
    func styled(_ s: Note) -> Note { with { $0.color = s.color; $0.width = s.width; $0.fontSize = s.fontSize; $0.font = s.font; $0.bold = s.bold; $0.dash = s.dash; $0.halo = s.halo; $0.filled = s.filled; $0.shape = s.shape; $0.rough = s.rough; $0.unit = s.unit ?? $0.unit } }
    func sameStyle(_ s: Note) -> Bool { color == s.color && abs(width - s.width) < 0.1 && abs(fontSize - s.fontSize) < 0.1 && font == s.font && bold == s.bold && dash == s.dash && halo == s.halo && filled == s.filled && shape == s.shape && (rough ?? 0) == (s.rough ?? 0) }
    /// Symbol mit neuer Kantenlänge um eine Mitte.
    func sized(_ side: CGFloat, around m: CGPoint) -> Note { with { $0.fontSize = side; $0.a = CGPoint(x: m.x - side / 2, y: m.y - side / 2); $0.b = CGPoint(x: m.x + side / 2, y: m.y + side / 2) } }
    func scaled(_ k: CGFloat) -> Note { with { $0.width *= k; $0.fontSize *= k; $0.unit = ($0.unit ?? 1) * k } }
}

/// Vorgefertigte Varianten je Werkzeug und das zuletzt benutzte Aussehen (in Punkten gemerkt, damit es auf jedem Bildschirm gleich groß wirkt).
enum Styles {
    /// Fünf Größen für Strich und Symbol, wie in der Browsererweiterung.
    static let widths: [CGFloat] = [3, 5, 8, 16, 28], symbols: [CGFloat] = [32, 52, 84, 130, 200], sizes = ["klein", "mittel", "groß", "breit", "sehr breit"]
    /// Farben und Namen wie in der Browsererweiterung.
    static let coral = 0xE24A33, amber = 0xFFB52E, grass = 0x5C9E4A, petrol = 0x0B7F86, lagoon = 0x9FD3D2, deep = 0x04363B, cream = 0xFFF3DC
    static let palette = [coral, amber, grass, petrol, lagoon, deep, cream], names = ["Koralle", "Bernstein", "Seegras", "Petrol", "Lagune", "Tiefsee", "Creme"]

    static func presets(_ t: Tool, _ k: CGFloat) -> [Note] {
        func n(_ c: Int, _ w: CGFloat, _ f: (inout Note) -> Void = { _ in }) -> Note { var q = Note(kind: t); q.color = c; q.width = w; f(&q); return q.scaled(k) }
        switch t {
        case .arrow: return [n(coral, 5), n(coral, 8) { $0.halo = true }, n(petrol, 5) { $0.shape = 1 }, n(coral, 3) { $0.dash = true }, n(deep, 3), n(coral, 8) { $0.rough = 3 }]
        case .line: return [n(coral, 5), n(coral, 8) { $0.halo = true }, n(petrol, 5) { $0.dash = true }, n(deep, 3), n(coral, 8) { $0.rough = 3 }, n(amber, 28) { $0.rough = 4 }]
        case .pen: return [n(coral, 5), n(coral, 8) { $0.halo = true }, n(petrol, 5) { $0.rough = 1 }, n(deep, 3), n(coral, 8) { $0.rough = 3 }, n(amber, 28) { $0.rough = 4 }]
        case .frame: return [n(coral, 5) { $0.shape = 1 }, n(coral, 5) { $0.shape = 2 }, n(amber, 5) { $0.shape = 1; $0.filled = true }, n(petrol, 3) { $0.dash = true }, n(coral, 5) { $0.shape = 1; $0.halo = true }, n(coral, 8) { $0.shape = 2; $0.rough = 3 }]
        case .text: return [n(coral, 4), n(coral, 4) { $0.shape = 1 }, n(amber, 4) { $0.shape = 1 }, n(petrol, 4) { $0.shape = 1 }, n(coral, 4) { $0.halo = true; $0.fontSize = 30 }, n(deep, 4) { $0.bold = false; $0.fontSize = 18 }]
        case .number: return [n(coral, 4), n(petrol, 4), n(amber, 4), n(coral, 4) { $0.shape = 1 }, n(lagoon, 4) { $0.shape = 2 }, n(deep, 4) { $0.shape = 2 }]
        case .symbol: return [n(coral, 4) { $0.symbol = "check"; $0.fontSize = 52 }]
        case .marker: return [n(amber, 4), n(lagoon, 4), n(grass, 4), n(coral, 4)]
        default: return [n(0, 4)]
        }
    }
    static func current(_ t: Tool, _ k: CGFloat) -> Note {
        if let d = Settings.data("Stil2." + t.rawValue), let n = try? JSONDecoder().decode(Note.self, from: d), n.kind == t { return n.scaled(k) }
        return presets(t, k)[0]
    }
    static func remember(_ n: Note, _ k: CGFloat) {
        if n.kind == .redact || n.kind == .crop { return }
        Settings.set("Stil2." + n.kind.rawValue, try? JSONEncoder().encode(n.scaled(1 / k).with { $0.text = ""; $0.a = .zero; $0.b = .zero; $0.pts = nil }))
    }

    /// Nächste Nummer: eins weiter als die höchste, die in derselben Zählweise schon im Bild steht. Nach Z kommt AA.
    static func next(_ notes: [Note], _ count: String) -> String {
        let used = notes.filter { $0.kind == .number }.map { $0.text }
        guard count != "1", let base = count.unicodeScalars.first?.value else { return "\((used.filter { !$0.isEmpty && $0.allSatisfy { $0.isASCII && $0.isNumber } }.compactMap { Int($0) }.max() ?? 0) + 1)" }
        let values = used.map { Array($0.unicodeScalars) }.filter { (1...2).contains($0.count) && $0.allSatisfy { $0.value >= base && $0.value < base + 26 } }.map { $0.reduce(0) { $0 * 26 + Int($1.value - base) + 1 } }
        var n = (values.max() ?? 0) + 1, out = ""; while n > 0 { out = String(UnicodeScalar(UInt8(base) + UInt8((n - 1) % 26))) + out; n = (n - 1) / 26 }
        return out
    }
}
