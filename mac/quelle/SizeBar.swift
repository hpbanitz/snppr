import Cocoa

/// Zuletzt aufgenommener Bereich: Lage in Punkten auf seinem Bildschirm, Größe in Bildpunkten der fertigen Datei.
struct LastArea {
    var screen: String, x: Double, y: Double, w: Int, h: Int
    static var saved: LastArea? {
        get { let p = (Settings.string("LetzterBereich") ?? "").split(separator: ";").map(String.init); guard p.count == 5, let x = Double(p[1]), let y = Double(p[2]), let w = Int(p[3]), let h = Int(p[4]) else { return nil }; return LastArea(screen: p[0], x: x, y: y, w: w, h: h) }
        set { Settings.set("LetzterBereich", newValue.map { "\($0.screen);\($0.x);\($0.y);\($0.w);\($0.h)" }); App.shared.keysChanged() }
    }
    var size: String { "\(w) × \(h)" }
    /// Gleiche Stelle, gleiche Größe in Bildpunkten; nil, wenn der Bildschirm dafür zu klein ist.
    func rect(_ room: CGSize, _ k: CGFloat) -> CGRect? {
        if LastArea.problem(w, h, room, k) != nil { return nil }; let s = CGSize(width: CGFloat(w) / k, height: CGFloat(h) / k)
        return CGRect(x: (max(0, min(x, room.width - s.width)) * k).rounded() / k, y: (max(0, min(y, room.height - s.height)) * k).rounded() / k, width: s.width, height: s.height)
    }
    static func problem(_ w: Int, _ h: Int, _ room: CGSize, _ k: CGFloat) -> String? {
        let a = Int((room.width * k).rounded()), b = Int((room.height * k).rounded())
        if w > a { return "Passt nicht: Der Bildschirm ist nur \(a) Bildpunkte breit." }; if h > b { return "Passt nicht: Der Bildschirm ist nur \(b) Bildpunkte hoch." }
        return w < 4 || h < 4 ? "Mindestens 10 × 10 Bildpunkte." : nil
    }
}

/// Leiste in der Auswahl: feste Größe aus der Liste oder getippt, tauschen, frei, letzten Bereich wiederholen.
final class SizeBar: ColorView {
    private unowned let v: OverlayView; var open = false { didSet { if open != oldValue { build() } } }
    init(_ v: OverlayView) { self.v = v; super.init(NSColor(hex: 0x1D2B2D, alpha: 0.96), radius: 10) }
    required init?(coder: NSCoder) { fatalError() }
    override func mouseDown(with e: NSEvent) {}       // Klicks neben die Knöpfe beginnen keine Auswahl
    override func mouseDragged(with e: NSEvent) {}
    override func mouseUp(with e: NSEvent) {}
    private func label(_ s: String, _ c: NSColor, _ w: CGFloat? = nil, _ weight: NSFont.Weight = .regular, size: CGFloat = 13) -> NSTextField {
        let l = Theme.label(s, size, weight, c); if let w = w { l.translatesAutoresizingMaskIntoConstraints = false; l.widthAnchor.constraint(equalToConstant: w).isActive = true }; return l
    }
    func build() {
        subviews.forEach { $0.removeFromSuperview() }; v.preview(false)
        let c = v.choice, bad = v.complaint, col = NSStackView(); col.orientation = .vertical; col.alignment = .leading; col.spacing = 4; col.translatesAutoresizingMaskIntoConstraints = false
        let pick = Button(open ? "Größe ▴" : "Größe ▾", "", .dark, height: 28, help: "Standardgrößen") { [weak self] in guard let s = self else { return }; s.open.toggle(); s.v.refresh() }
        let field = ColorView(.clear, border: bad.isEmpty ? NSColor(white: 1, alpha: 0.35) : NSColor(hex: 0xFF8A80), radius: 6), t = label(c.typed.isEmpty ? "z. B. 1200x630 tippen" : c.typed.replacingOccurrences(of: "×", with: " × "), c.typed.isEmpty ? NSColor(white: 0.73, alpha: 1) : .white)
        field.translatesAutoresizingMaskIntoConstraints = false; t.translatesAutoresizingMaskIntoConstraints = false; field.addSubview(t)
        NSLayoutConstraint.activate([field.widthAnchor.constraint(equalToConstant: 164), field.heightAnchor.constraint(equalToConstant: 26), t.leadingAnchor.constraint(equalTo: field.leadingAnchor, constant: 8), t.centerYAnchor.constraint(equalTo: field.centerYAnchor)])
        let row = NSStackView(views: [pick, field, Button("⇄", "", .dark, height: 28, help: "Breite und Höhe tauschen") { [weak self] in self?.v.turn() }, Button("Frei", "", .dark, height: 28, help: "Keine feste Größe") { [weak self] in self?.open = false; self?.v.free() }]); row.spacing = 5
        if let l = LastArea.saved {
            let b = Button("↻ " + l.size, "", .dark, height: 28, help: "Letzten Bereich wiederholen (W)") { [weak self] in self?.v.again() }; b.hover = { [weak self] in self?.v.preview($0) }; row.addArrangedSubview(b)
        }
        col.addArrangedSubview(row); if !bad.isEmpty { col.addArrangedSubview(label("  " + bad, NSColor(hex: 0xFFB4AB))) }
        if open {
            for ratio in ["4:3", "3:2", "16:10", "16:9", "21:9"] {
                let l = Format.all.filter { $0.ratio == ratio }.map { c.tall ? $0.flipped : $0 }
                for i in stride(from: 0, to: l.count, by: 6) {
                    let r = NSStackView(views: [label(i == 0 ? "  " + l[0].ratio : "", .white, 48, .semibold)]); r.spacing = 3
                    for f in l[i..<min(i + 6, l.count)] {
                        let w = Int(f.w), h = Int(f.h), b = Button(f.text, "", .dark, width: 106, height: 24) { [weak self] in self?.open = false; self?.v.size("\(w)×\(h)", keep: true) }
                        if let p = v.problem(w, h) { b.isEnabled = false; b.toolTip = p } else if let t = c.wanted, t.w == w && t.h == h { b.on = true }
                        r.addArrangedSubview(b)
                    }
                    col.addArrangedSubview(r)
                }
            }
            col.addArrangedSubview(label("  Bildpunkte der fertigen Datei. Blass: größer als dieser Bildschirm.", NSColor(white: 0.73, alpha: 1), size: 12))
        }
        addSubview(col); NSLayoutConstraint.activate([col.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 6), col.topAnchor.constraint(equalTo: topAnchor, constant: 6)])
        col.layoutSubtreeIfNeeded(); let z = col.fittingSize; setFrameSize(NSSize(width: ceil(z.width) + 12, height: ceil(z.height) + 12))
    }
}
