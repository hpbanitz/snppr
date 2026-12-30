import Cocoa

/// Symbole im Raster 24 x 24, Zeichnungen wörtlich aus snppr/edit.js der Browsererweiterung (bitte gemeinsam gleich halten).
/// F ist die gewählte Farbe, G die Zeichnung darauf.
enum Symbols {
    private static let source: [(String, String, String)] = [
        ("check", "Häkchen", #"<circle cx="12" cy="12" r="11" fill="F"/><path d="M7 12.6l3.4 3.4L17.2 8.6" fill="none" stroke="G" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/>"#),
        ("cross", "Falsch", #"<circle cx="12" cy="12" r="11" fill="F"/><path d="M8 8l8 8M16 8l-8 8" fill="none" stroke="G" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/>"#),
        ("exclaim", "Ausrufezeichen", #"<circle cx="12" cy="12" r="11" fill="F"/><path d="M12 6v7.2" fill="none" stroke="G" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/><circle cx="12" cy="17.4" r="1.7" fill="G"/>"#),
        ("question", "Fragezeichen", #"<circle cx="12" cy="12" r="11" fill="F"/><path d="M8.8 9.2a3.2 3.2 0 1 1 4.7 2.8c-1 .6-1.5 1-1.5 2" fill="none" stroke="G" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/><circle cx="12" cy="18" r="1.7" fill="G"/>"#),
        ("info", "Info", #"<circle cx="12" cy="12" r="11" fill="F"/><path d="M12 11.2V17.6" fill="none" stroke="G" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/><circle cx="12" cy="7" r="1.7" fill="G"/>"#),
        ("warning", "Warnung", #"<path d="M12 3 22 20.5H2z" fill="F" stroke="F" stroke-width="2.4" stroke-linejoin="round"/><path d="M12 9v5" fill="none" stroke="G" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/><circle cx="12" cy="18" r="1.7" fill="G"/>"#),
        ("smile", "Lächeln", #"<circle cx="12" cy="12" r="11" fill="F"/><circle cx="8.2" cy="9.3" r="1.6" fill="G"/><circle cx="15.8" cy="9.3" r="1.6" fill="G"/><path d="M7.2 14c2 3.6 7.6 3.6 9.6 0" fill="none" stroke="G" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/>"#),
        ("sad", "Traurig", #"<circle cx="12" cy="12" r="11" fill="F"/><circle cx="8.2" cy="9.3" r="1.6" fill="G"/><circle cx="15.8" cy="9.3" r="1.6" fill="G"/><path d="M7.6 17c2-3 6.8-3 8.8 0" fill="none" stroke="G" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/>"#),
        ("star", "Stern", #"<path d="M12 1.8l3.1 6.5 7.1.9-5.2 4.9 1.3 7.1L12 17.8l-6.3 3.4L7 14.1 1.8 9.2l7.1-.9z" fill="F" stroke="F" stroke-linejoin="round"/>"#),
        ("heart", "Herz", #"<path d="M12 21.5C5 16.6 1.5 13 1.5 8.6A5.6 5.6 0 0 1 12 5.9a5.6 5.6 0 0 1 10.5 2.7c0 4.4-3.5 8-10.5 12.9z" fill="F"/>"#),
        ("bolt", "Blitz", #"<path d="M14 1.5 4 13.8h6.6L9.4 22.5 20 9.6h-7z" fill="F" stroke="F" stroke-linejoin="round"/>"#),
        ("flag", "Fahne", #"<path d="M5 2v20.5" fill="none" stroke="F" stroke-width="2.4" stroke-linecap="round"/><path d="M6 3h14.5l-3.6 5 3.6 5H6z" fill="F" stroke="F" stroke-linejoin="round"/>"#),
        ("bulb", "Idee", #"<path d="M12 1.5a7.3 7.3 0 0 0-4.2 13.3c.7.5 1 1.2 1 2h6.4c0-.8.3-1.5 1-2A7.3 7.3 0 0 0 12 1.5z" fill="F"/><path d="M9.3 19.2h5.4M10.5 22h3" fill="none" stroke="F" stroke-width="1.8" stroke-linecap="round"/>"#),
        ("lock", "Schloss", #"<path d="M7.5 11V7.5a4.5 4.5 0 0 1 9 0V11" fill="none" stroke="F" stroke-width="2.6"/><rect x="3.8" y="10.4" width="16.4" height="12" rx="2.4" fill="F"/><path d="M12 15v3" fill="none" stroke="G" stroke-width="2.6" stroke-linecap="round"/>"#),
        ("zoom", "Lupe", #"<circle cx="10" cy="10" r="7" fill="none" stroke="F" stroke-width="2.8"/><path d="M15.4 15.4 21.5 21.5" stroke="F" stroke-width="3.6" stroke-linecap="round"/>"#),
        ("pointer", "Mauszeiger", #"<path d="M5 1.8v18.4l4.6-4.3 2.9 6.6 3.3-1.4-2.9-6.5h6.3z" fill="F" stroke="G" stroke-width="1.2" stroke-linejoin="round"/>"#),
    ]
    struct Part { var path: CGPath, fill: String?, stroke: String?, width: CGFloat, round: Bool }
    static let all: [(name: String, title: String, parts: [Part])] = source.map { ($0.0, $0.1, Reader($0.2).parts) }
    private static let table = Dictionary(uniqueKeysWithValues: all.map { ($0.name, $0.parts) })

    static func paint(_ c: CGContext, _ name: String, _ r: CGRect, _ f: NSColor, _ g: NSColor) {
        c.saveGState(); defer { c.restoreGState() }
        c.translateBy(x: r.minX, y: r.minY); c.scaleBy(x: r.width / 24, y: r.height / 24)
        func color(_ s: String?) -> CGColor? { s == "F" ? f.cgColor : s == "G" ? g.cgColor : nil }
        for p in table[name] ?? [] {
            if let k = color(p.fill) { c.addPath(p.path); c.setFillColor(k); c.fillPath() }
            if let k = color(p.stroke) { c.addPath(p.path); c.setStrokeColor(k); c.setLineWidth(p.width); c.setLineCap(p.round ? .round : .butt); c.setLineJoin(p.round ? .round : .miter); c.strokePath() }
        }
    }

    /// Liest die paar SVG-Elemente, die in den Symbolen vorkommen.
    private final class Reader: NSObject, XMLParserDelegate {
        var parts: [Part] = []
        init(_ s: String) { super.init(); let p = XMLParser(data: Data("<svg>\(s)</svg>".utf8)); p.delegate = self; p.parse() }
        func parser(_ parser: XMLParser, didStartElement e: String, namespaceURI: String?, qualifiedName: String?, attributes a: [String: String]) {
            func v(_ k: String) -> CGFloat { CGFloat(Double(a[k] ?? "") ?? 0) }
            let path: CGPath
            switch e {
            case "circle": path = CGPath(ellipseIn: CGRect(x: v("cx") - v("r"), y: v("cy") - v("r"), width: 2 * v("r"), height: 2 * v("r")), transform: nil)
            case "rect": path = CGPath(roundedRect: CGRect(x: v("x"), y: v("y"), width: v("width"), height: v("height")), cornerWidth: v("rx"), cornerHeight: v("rx"), transform: nil)
            case "path": path = Symbols.path(a["d"] ?? "")
            default: return
            }
            let line = a["stroke"].flatMap { $0 == "none" ? nil : $0 }
            parts.append(Part(path: path, fill: a["fill"], stroke: line, width: a["stroke-width"] == nil ? 1 : v("stroke-width"), round: a["stroke-linejoin"] == "round" || a["stroke-linecap"] == "round"))
        }
    }

    static func path(_ d: String) -> CGPath {
        let p = CGMutablePath(), s = Array(d.utf8); var i = 0, cmd: Character = "M", at = CGPoint.zero, begin = CGPoint.zero, last: CGPoint?
        func skip() { while i < s.count, s[i] == 32 || s[i] == 44 { i += 1 } }
        func number() -> CGFloat {
            skip(); let a = i; var dot = false; if i < s.count, s[i] == 45 { i += 1 }
            while i < s.count, s[i] >= 48 && s[i] <= 57 || s[i] == 46 && !dot { if s[i] == 46 { dot = true }; i += 1 }
            if i == a { i += 1; return 0 }; return CGFloat(Double(String(decoding: s[a..<i], as: UTF8.self)) ?? 0)
        }
        func flag() -> Bool { skip(); defer { i += 1 }; return i < s.count && s[i] == 49 }        // Flaggen dürfen ohne Trennung stehen
        while true {
            skip(); if i >= s.count { break }
            if s[i] >= 65 { cmd = Character(UnicodeScalar(s[i])); i += 1 }
            let rel = cmd.isLowercase, o = rel ? at : .zero
            func point() -> CGPoint { let x = number(), y = number(); return CGPoint(x: o.x + x, y: o.y + y) }
            switch cmd.uppercased() {
            case "M": at = point(); begin = at; p.move(to: at); cmd = rel ? "l" : "L"
            case "L": at = point(); p.addLine(to: at)
            case "H": at.x = o.x + number(); p.addLine(to: at)
            case "V": at.y = o.y + number(); p.addLine(to: at)
            case "C": let a = point(), b = point(); at = point(); p.addCurve(to: at, control1: a, control2: b); last = b; continue
            case "S": let a = last.map { CGPoint(x: 2 * at.x - $0.x, y: 2 * at.y - $0.y) } ?? at, b = point(); at = point(); p.addCurve(to: at, control1: a, control2: b); last = b; continue
            case "Q": let a = point(); at = point(); p.addQuadCurve(to: at, control: a)
            case "A":       // nur Kreisbögen
                var r = number(); _ = number(); _ = number(); let large = flag(), sweep = flag(), to = point(), dx = to.x - at.x, dy = to.y - at.y, len = hypot(dx, dy)
                if len > 0 {
                    r = max(r, len / 2); let h = (r * r - len * len / 4).squareRoot() * (large == sweep ? -1 : 1)
                    let m = CGPoint(x: (at.x + to.x) / 2 - dy / len * h, y: (at.y + to.y) / 2 + dx / len * h)
                    p.addArc(center: m, radius: r, startAngle: atan2(at.y - m.y, at.x - m.x), endAngle: atan2(to.y - m.y, to.x - m.x), clockwise: !sweep)
                }
                at = to
            case "Z": p.closeSubpath(); at = begin
            default: return p
            }
            last = nil
        }
        return p
    }
}
