import Cocoa
import UniformTypeIdentifiers

/// Vorschaufenster mit Werkzeugleiste, Optionsleiste, Bild und Fußzeile.
final class Preview {
    static var all: [Preview] = []
    let entry: URL, canvas: Canvas, window: Window
    private let options = NSStackView(), status = Theme.label("", 12, .regular, Theme.muted), scroll = NSScrollView()
    private var tools: [Tool: Button] = [:], undo: Button!, redo: Button!, percent: Button!, fit: Button!, slider: NSSlider!, form: Button!, shown: Tool?, refresh: [() -> Void] = [], dirty = false, autosave: Timer?, syncing = false, observer: NSObjectProtocol?

    /// Formen liegen in einem Menü; der Knopf zeigt die zuletzt benutzte.
    private static let shapes: [Tool] = [.arrow, .line, .pen, .frame]
    private var shape = Tool(rawValue: Settings.string("Form") ?? "").flatMap { Preview.shapes.contains($0) ? $0 : nil } ?? .arrow
    private var menu: ColorView?, opener: Button?, strokeButton: Button?, watch: Any?

    static func show(_ s: Shot, _ entry: URL, crop: CGRect? = nil, notes: [Note] = []) { let p = Preview(s, entry, crop, notes); all.append(p); p.window.present(); p.window.makeFirstResponder(p.canvas); p.canvas.relayout(); p.sync() }
    static func open(_ entry: URL) {
        if let p = all.first(where: { $0.entry == entry }) { p.window.present(); return }
        if let (s, c, n) = History.open(entry) { show(s, entry, crop: c, notes: n) }
    }

    private init(_ s: Shot, _ entry: URL, _ crop: CGRect?, _ notes: [Note]) {
        self.entry = entry; canvas = Canvas(s, crop: crop, notes: notes)
        let v = NSScreen.underMouse.visibleFrame, w = CGFloat(s.image.width) / s.scale, h = CGFloat(s.image.height) / s.scale
        window = Window("snppr – Aufnahme \(s.image.width) × \(s.image.height)", NSSize(width: min(v.width * 0.92, max(1100, w + 70)), height: min(v.height * 0.92 - 28, max(500, h + 194))), resizable: true)
        window.minSize = NSSize(width: min(1100, v.width * 0.92), height: 420)
        window.setFrameOrigin(NSPoint(x: v.midX - window.frame.width / 2, y: v.midY - window.frame.height / 2))
        build()
        canvas.changed = { [weak self] in self?.sync() }
        canvas.edited = { [weak self] in guard let me = self else { return }; me.dirty = true; me.autosave?.invalidate(); me.autosave = Timer.scheduledTimer(withTimeInterval: 0.9, repeats: false) { _ in me.store() } }
        canvas.escape = { [weak self] in self?.closeMenu(nil) ?? false }
        canvas.copyImage = { [weak self] in self?.copy() }; canvas.save = { [weak self] in self?.save() }
        window.closed = { [weak self] in guard let me = self else { return }; me.closeMenu(nil); me.canvas.endText(true); me.store(); if let o = me.observer { NotificationCenter.default.removeObserver(o) }; Preview.all.removeAll { $0 === me } }
    }

    /// Änderungen fortlaufend in den Verlauf übernehmen.
    private func store() {
        autosave?.invalidate(); if !dirty { return }; dirty = false
        if canvas.isEdited { History.update(entry, canvas.quiet(), crop: canvas.now.crop, notes: canvas.notes) } else { History.revert(entry) }
    }

    private func build() {
        let root = NSView(); window.contentView = root
        let bar = ColorView(Theme.card), opt = ColorView(Theme.back), foot = ColorView(Theme.back), l1 = ColorView(Theme.line), l2 = ColorView(Theme.line)
        scroll.hasVerticalScroller = true; scroll.hasHorizontalScroller = true; scroll.autohidesScrollers = true; scroll.drawsBackground = false; scroll.documentView = canvas; scroll.automaticallyAdjustsContentInsets = false
        scroll.postsFrameChangedNotifications = true
        observer = NotificationCenter.default.addObserver(forName: NSView.frameDidChangeNotification, object: scroll, queue: nil) { [weak self] _ in self?.canvas.relayout(); self?.sync() }
        var y = root.topAnchor
        for (v, h) in [(bar, 62), (l1, 1), (opt, 48), (l2, 1), (scroll, 0), (foot, 32)] as [(NSView, CGFloat)] {
            v.translatesAutoresizingMaskIntoConstraints = false; root.addSubview(v)
            NSLayoutConstraint.activate([v.leadingAnchor.constraint(equalTo: root.leadingAnchor), v.trailingAnchor.constraint(equalTo: root.trailingAnchor), v.topAnchor.constraint(equalTo: y)])
            if h > 0 { v.heightAnchor.constraint(equalToConstant: h).isActive = true }; y = v.bottomAnchor
        }
        y.constraint(equalTo: root.bottomAnchor).isActive = true

        let row = stack(bar, 10, 2)
        for t in Tool.allCases where !Preview.shapes.contains(t) {
            let b = Button(t.title, t.symbol, .tool, width: t == .redact ? 74 : t == .crop ? 84 : t == .none ? 72 : 62, height: 50, help: t.help) { [weak self] in guard let c = self?.canvas else { return }; c.set(c.tool == t ? .none : t) }
            tools[t] = b; row.addArrangedSubview(b); if t == .none || t == .crop { row.addArrangedSubview(gap(26)) }
            if t == .none {
                form = Button("Form", shape.symbol, .tool, width: 62, height: 50, help: "Pfeil, Linie, Freihand oder Rahmen") { [weak self] in
                    guard let me = self else { return }; if me.closeMenu(me.form) { return }
                    me.canvas.set(me.shape); me.shapeMenu()
                }
                form.menuMark = true; row.addArrangedSubview(form)
            }
        }
        row.addArrangedSubview(Button("Text kopieren", "text.viewfinder", .tool, width: 88, height: 50, help: "Schrift im Bild erkennen und als Text in die Zwischenablage legen") { [weak self] in guard let me = self else { return }; me.say("Text wird gelesen …"); Ocr.copy(me.canvas.readable()) { me.say($0) } })
        undo = Button("", "arrow.uturn.backward", .tool, width: 34, height: 36, help: "Rückgängig (Cmd+Z)") { [weak self] in self?.canvas.undo(nil) }
        redo = Button("", "arrow.uturn.forward", .tool, width: 34, height: 36, help: "Wiederholen (Cmd+Umschalt+Z)") { [weak self] in self?.canvas.redo(nil) }
        row.addArrangedSubview(undo); row.addArrangedSubview(redo)

        let end = NSStackView(); end.spacing = 6; end.translatesAutoresizingMaskIntoConstraints = false; bar.addSubview(end)
        let drag = DragView(); drag.translatesAutoresizingMaskIntoConstraints = false; drag.toolTip = "Festhalten und in Ordner, Chat oder Webformular ziehen"
        let face = Button("Ziehen", "hand.draw"); face.isEnabled = true; drag.addSubview(face)
        NSLayoutConstraint.activate([face.leadingAnchor.constraint(equalTo: drag.leadingAnchor), face.trailingAnchor.constraint(equalTo: drag.trailingAnchor), face.topAnchor.constraint(equalTo: drag.topAnchor), face.bottomAnchor.constraint(equalTo: drag.bottomAnchor)])
        let cover = DragView(); cover.translatesAutoresizingMaskIntoConstraints = false; drag.addSubview(cover)       // liegt über dem Knopf und nimmt die Maus an
        NSLayoutConstraint.activate([cover.leadingAnchor.constraint(equalTo: drag.leadingAnchor), cover.trailingAnchor.constraint(equalTo: drag.trailingAnchor), cover.topAnchor.constraint(equalTo: drag.topAnchor), cover.bottomAnchor.constraint(equalTo: drag.bottomAnchor)])
        cover.files = { [weak self] in guard let me = self else { return [] }; me.canvas.endText(true); me.store(); History.flush(); return [me.file()] }
        cover.picture = { [weak self] in self.flatMap { History.thumbnail($0.entry) } }
        cover.click = { [weak self] _ in self?.say("Maustaste gedrückt halten und das Bild in einen Ordner, Chat oder ein Webformular ziehen.") }
        end.addArrangedSubview(drag)
        end.addArrangedSubview(Button("Kopieren", "doc.on.doc", help: "In die Zwischenablage (Cmd+C)") { [weak self] in self?.copy() })
        end.addArrangedSubview(Button("Speichern", "square.and.arrow.down", .primary, help: "PNG, JPG oder PDF (Cmd+S)") { [weak self] in self?.save() })
        NSLayoutConstraint.activate([end.trailingAnchor.constraint(equalTo: bar.trailingAnchor, constant: -12), end.centerYAnchor.constraint(equalTo: bar.centerYAnchor)])

        options.spacing = 2; options.translatesAutoresizingMaskIntoConstraints = false; opt.addSubview(options)
        NSLayoutConstraint.activate([options.leadingAnchor.constraint(equalTo: opt.leadingAnchor, constant: 12), options.centerYAnchor.constraint(equalTo: opt.centerYAnchor)])
        status.translatesAutoresizingMaskIntoConstraints = false; status.lineBreakMode = .byTruncatingMiddle; status.setContentCompressionResistancePriority(.defaultLow, for: .horizontal); foot.addSubview(status)
        // Schieberegler in Zweierpotenzen: Mitte ist 100 %, links bis 12,5 %, rechts bis 400 %.
        let view = NSStackView(); view.spacing = 2; view.translatesAutoresizingMaskIntoConstraints = false; foot.addSubview(view)
        slider = NSSlider(value: 0, minValue: -3, maxValue: 2, target: nil, action: nil); slider.controlSize = .small; slider.toolTip = "Größe der Ansicht; ändert die gespeicherte Datei nicht"; slider.setAccessibilityLabel("Größe der Ansicht"); slider.widthAnchor.constraint(equalToConstant: 150).isActive = true
        action(slider) { [weak self] in guard let me = self else { return }; let v = me.slider.doubleValue; me.canvas.setZoom(abs(v) < 0.12 ? 1 : CGFloat(pow(2, v))) }       // rastet bei 100 % ein
        percent = Button("100 %", "", .tool, width: 60, height: 24, help: "Originalgröße") { [weak self] in self?.canvas.setZoom(1) }
        fit = Button("Einpassen", "", .tool, width: 80, height: 24, help: "Auf die Fenstergröße verkleinern") { [weak self] in self?.canvas.setZoom(1, fit: true) }
        for b in [Button("", "minus", .tool, width: 26, height: 24, help: "Ansicht verkleinern") { [weak self] in self?.canvas.step(1 / 1.25) }, slider, Button("", "plus", .tool, width: 26, height: 24, help: "Ansicht vergrößern") { [weak self] in self?.canvas.step(1.25) }, percent, fit] as [NSView] { view.addArrangedSubview(b) }
        NSLayoutConstraint.activate([status.leadingAnchor.constraint(equalTo: foot.leadingAnchor, constant: 14), status.centerYAnchor.constraint(equalTo: foot.centerYAnchor), view.trailingAnchor.constraint(equalTo: foot.trailingAnchor, constant: -10), view.centerYAnchor.constraint(equalTo: foot.centerYAnchor), status.trailingAnchor.constraint(lessThanOrEqualTo: view.leadingAnchor, constant: -8)])
    }
    private func stack(_ p: NSView, _ x: CGFloat, _ spacing: CGFloat) -> NSStackView {
        let s = NSStackView(); s.spacing = spacing; s.translatesAutoresizingMaskIntoConstraints = false; p.addSubview(s)
        NSLayoutConstraint.activate([s.leadingAnchor.constraint(equalTo: p.leadingAnchor, constant: x), s.centerYAnchor.constraint(equalTo: p.centerYAnchor)]); return s
    }
    private func gap(_ h: CGFloat) -> NSView {
        let g = NSView(), l = ColorView(Theme.line); for v in [g, l] { v.translatesAutoresizingMaskIntoConstraints = false }; g.addSubview(l)
        NSLayoutConstraint.activate([g.widthAnchor.constraint(equalToConstant: 11), g.heightAnchor.constraint(equalToConstant: h), l.widthAnchor.constraint(equalToConstant: 1), l.heightAnchor.constraint(equalToConstant: h), l.centerXAnchor.constraint(equalTo: g.centerXAnchor), l.centerYAnchor.constraint(equalTo: g.centerYAnchor)]); return g
    }

    // MARK: Menüs

    /// Klappt eine Fläche unter dem Knopf auf. Sie schließt bei einem Klick daneben, mit Esc oder einem zweiten Klick auf den Knopf.
    private func openMenu(_ b: Button, _ content: NSView) {
        closeMenu(nil); guard let root = window.contentView else { return }
        let m = ColorView(Theme.card, border: Theme.line, radius: 9); m.translatesAutoresizingMaskIntoConstraints = false; content.translatesAutoresizingMaskIntoConstraints = false
        m.addSubview(content); root.addSubview(m); m.wantsLayer = true; let s = NSShadow(); s.shadowColor = NSColor(white: 0, alpha: 0.25); s.shadowBlurRadius = 12; s.shadowOffset = NSSize(width: 0, height: -4); m.shadow = s
        NSLayoutConstraint.activate([m.topAnchor.constraint(equalTo: b.bottomAnchor, constant: 5), m.leadingAnchor.constraint(equalTo: b.leadingAnchor), content.leadingAnchor.constraint(equalTo: m.leadingAnchor, constant: 8), content.trailingAnchor.constraint(equalTo: m.trailingAnchor, constant: -8), content.topAnchor.constraint(equalTo: m.topAnchor, constant: 8), content.bottomAnchor.constraint(equalTo: m.bottomAnchor, constant: -8)])
        menu = m; opener = b
        watch = NSEvent.addLocalMonitorForEvents(matching: .leftMouseDown) { [weak self] e in
            guard let me = self, let m = me.menu, let o = me.opener else { return e }
            func inside(_ v: NSView) -> Bool { e.window === me.window && v.bounds.contains(v.convert(e.locationInWindow, from: nil)) }
            if !inside(m) && !inside(o) { me.closeMenu(nil) }; return e
        }
    }
    /// Schließt das offene Menü; mit einem Knopf nur, wenn es zu ihm gehört. Meldet, ob eines offen war.
    @discardableResult private func closeMenu(_ b: Button?) -> Bool {
        guard let m = menu, b == nil || b === opener else { return false }
        m.removeFromSuperview(); menu = nil; opener = nil; menuRefresh = []; if let w = watch { NSEvent.removeMonitor(w); watch = nil }; return true
    }
    private var menuRefresh: [() -> Void] = []
    private func shapeMenu() {
        let list = NSStackView(); list.orientation = .vertical; list.spacing = 2
        for t in Preview.shapes { let b = Button(t.title, t.symbol, .tool, width: 130, height: 32, help: t.help) { [weak self] in self?.canvas.set(t); self?.closeMenu(nil) }; b.list = true; b.on = canvas.tool == t; list.addArrangedSubview(b) }
        openMenu(form, list)
    }
    /// Größe und Strichart, bleibt beim Auswählen offen.
    private func strokeMenu(_ b: Button) {
        let c = canvas, rows = NSStackView(); rows.orientation = .vertical; rows.alignment = .leading; rows.spacing = 4; var after: [() -> Void] = []
        func row(_ name: String, _ l: [Button]) { let s = NSStackView(), n = Theme.label(name, 12, .regular, Theme.muted); n.widthAnchor.constraint(equalToConstant: 62).isActive = true; s.spacing = 2; s.addArrangedSubview(n); l.forEach(s.addArrangedSubview); rows.addArrangedSubview(s) }
        row("Größe", zip(Styles.widths, Styles.sizes).map { w, n in
            let q = Button("", "", .tool, width: 44, height: 34, help: "Größe " + n) { c.restyle { $0.width = w * c.scale } }
            q.paint = { r, f in f.setStroke(); let p = NSBezierPath(); p.lineWidth = [2, 4, 7, 11, 17][Styles.widths.firstIndex(of: w)!]; p.move(to: NSPoint(x: r.midX - 11, y: r.midY)); p.line(to: NSPoint(x: r.midX + 11, y: r.midY)); p.stroke() }
            after.append { q.on = abs(c.current.width - w * c.scale) < 0.6 * c.scale }; return q
        })
        row("Strichart", Rough.titles.enumerated().map { i, n in
            let q = Button("", "", .tool, width: 44, height: 34, help: n) { c.restyle { $0.rough = i } }; q.paint = { r, _ in Preview.stroke(r, 8, i, i == 4 ? Styles.amber : Styles.deep) }
            after.append { q.on = (c.current.rough ?? 0) == i }; return q
        })
        openMenu(b, rows); menuRefresh = after; after.forEach { $0() }
    }
    private static func stroke(_ r: NSRect, _ w: CGFloat, _ rough: Int, _ color: Int) {
        scaled(r, nil) { g, q in var l = Note(kind: .line); l.color = color; l.width = (rough == 4 ? 13 : w) * 2; l.unit = 2; l.rough = rough; l.a = CGPoint(x: q.minX + q.width * 0.22, y: q.midY); l.b = CGPoint(x: q.maxX - q.width * 0.22, y: q.midY); l.paint(g) }
    }

    // MARK: Optionsleiste

    private func buildOptions(_ t: Tool) {
        closeMenu(nil); shown = t; refresh = []; options.arrangedSubviews.forEach { $0.removeFromSuperview() }; let c = canvas
        if t == .none || t == .crop || t == .redact {
            options.addArrangedSubview(Theme.label(t == .crop ? "Den Teil aufziehen, der bleiben soll." : t == .redact ? "Bereich aufziehen. Im gespeicherten Bild ist er endgültig schwarz." : "Werkzeug wählen oder ein eingesetztes Objekt anklicken, um es zu ändern. Doppelklick auf einen Text bearbeitet ihn.", 13, .regular, Theme.muted)); return
        }
        func add(_ w: CGFloat, _ name: String, look: Button.Look = .tool, _ paint: ((NSRect, NSColor) -> Void)?, _ run: @escaping () -> Void) -> Button {
            let b = Button(paint == nil ? name : "", "", look, width: w, height: 36, help: name, run: run); b.paint = paint; options.addArrangedSubview(b); return b
        }
        if t == .symbol {
            for q in Symbols.all {
                let b = add(32, q.title, { r, _ in Preview.scaled(r, 22) { Symbols.paint($0, q.name, $1, NSColor(hex: c.current.color == Styles.cream ? Styles.deep : c.current.color), Note.bright(c.current.color) && c.current.color != Styles.cream ? NSColor(hex: Styles.deep) : .white) } }) { c.restyle { $0.symbol = q.name } }
                refresh.append { b.on = c.current.symbol == q.name; b.needsDisplay = true }
            }
        } else {
            for p in Styles.presets(t, c.scale) {
                let b = add(40, "Variante", { r, _ in Preview.sample(r, p.scaled(1 / c.scale)) }) { c.restyle { $0 = $0.styled(p) } }
                refresh.append { b.on = c.current.sameStyle(p) }
            }
        }
        options.addArrangedSubview(gap(26))
        for (i, col) in Styles.palette.enumerated() { let b = add(26, "Farbe " + Styles.names[i], look: .plain, { r, _ in Preview.swatch(r, col, c.current.color == col) }) { c.restyle { $0.color = col } }; refresh.append { b.needsDisplay = true } }
        let own = add(30, "Eigene Farbe", look: .plain, { r, _ in
            if !Styles.palette.contains(c.current.color) { Preview.swatch(r, c.current.color, true); return }
            Theme.muted.setStroke(); let p = NSBezierPath(); p.lineWidth = 1.6; p.move(to: NSPoint(x: r.midX - 5, y: r.midY)); p.line(to: NSPoint(x: r.midX + 5, y: r.midY)); p.move(to: NSPoint(x: r.midX, y: r.midY - 5)); p.line(to: NSPoint(x: r.midX, y: r.midY + 5)); p.stroke()
        }) { [weak self] in self?.pickColor() }
        refresh.append { own.needsDisplay = true }
        if t == .marker { return }
        options.addArrangedSubview(gap(26))
        if t == .symbol {
            for (i, v) in Styles.symbols.enumerated() {
                let d = [8, 11, 14, 17, 20][i] as CGFloat, b = add(32, "Größe " + Styles.sizes[i], { r, f in f.setStroke(); let p = NSBezierPath(roundedRect: NSRect(x: r.midX - d / 2, y: r.midY - d / 2, width: d, height: d), xRadius: 2, yRadius: 2); p.lineWidth = 1.6; p.stroke() }) { c.restyle { let q = $0.rect; $0 = $0.sized(v * c.scale, around: CGPoint(x: q.midX, y: q.midY)) } }
                refresh.append { b.on = abs((c.selected?.rect.width ?? c.current.fontSize) - v * c.scale) < c.scale }
            }
        } else if Note.stroked.contains(t) {
            let b = Button("Strich", "", .tool, width: 98, height: 36, help: "Größe und Strichart wählen") { [weak self] in guard let me = self, let b = me.strokeButton else { return }; if !me.closeMenu(b) { me.strokeMenu(b) } }; strokeButton = b
            b.menuMark = true; b.side = { r in Preview.stroke(r, min(8, c.current.width / c.scale), c.current.rough ?? 0, Styles.deep) }
            options.addArrangedSubview(b); refresh.append { b.needsDisplay = true }; options.addArrangedSubview(gap(26))
            func flag(_ n: String, _ w: CGFloat, _ k: WritableKeyPath<Note, Bool>) { let b = add(w, n, nil) { c.restyle { $0[keyPath: k].toggle() } }; refresh.append { b.on = c.current[keyPath: k] } }
            flag("Gestrichelt", 82, \.dash); flag("Kontur", 58, \.halo); if t == .frame { flag("Gefüllt", 58, \.filled) }
        } else {
            if t == .number {
                for (k, n) in [("1", "1 2 3"), ("A", "A B C"), ("a", "a b c")] { let b = add(50, n, nil) { c.restyle { $0.count = k } }; b.toolTip = ["1": "Zahlen", "A": "Große Buchstaben", "a": "Kleine Buchstaben"][k]; refresh.append { b.on = (c.current.count ?? "1") == k } }
                options.addArrangedSubview(gap(26))
            }
            let sys = "Systemschrift", font = NSPopUpButton(); font.addItems(withTitles: [sys] + NSFontManager.shared.availableFontFamilies.filter { !$0.hasPrefix(".") }); font.setAccessibilityLabel("Schriftart"); font.widthAnchor.constraint(equalToConstant: 160).isActive = true
            action(font) { c.restyle { $0.font = font.titleOfSelectedItem == sys ? "" : font.titleOfSelectedItem ?? "" } }; options.addArrangedSubview(font)
            refresh.append { font.selectItem(withTitle: c.current.font.isEmpty ? sys : c.current.font) }
            let size = NSPopUpButton(); size.setAccessibilityLabel("Schriftgröße"); let list = [10, 12, 14, 18, 22, 26, 30, 36, 48, 64, 96]; size.addItems(withTitles: list.map(String.init)); action(size) { if let v = size.titleOfSelectedItem.flatMap(Double.init) { c.restyle { $0.fontSize = CGFloat(v) * c.scale } } }; options.addArrangedSubview(size)
            refresh.append { let v = "\(Int((c.current.fontSize / c.scale).rounded()))"; if size.itemTitles.contains(v) { size.selectItem(withTitle: v) } else { size.select(nil) } }
            let bold = add(34, "Fett", { r, f in let s = "F" as NSString, a: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 15, weight: .heavy), .foregroundColor: f], z = s.size(withAttributes: a); s.draw(at: NSPoint(x: r.midX - z.width / 2, y: r.midY - z.height / 2), withAttributes: a) }) { c.restyle { $0.bold.toggle() } }
            refresh.append { bold.on = c.current.bold }
        }
    }
    private final class Act: NSObject { let f: () -> Void; init(_ f: @escaping () -> Void) { self.f = f }; @objc func go() { f() } }
    private static var key = 0
    private func action(_ c: NSControl, _ f: @escaping () -> Void) { let a = Act { [weak self] in if self?.syncing == false { f() } }; objc_setAssociatedObject(c, &Preview.key, a, .OBJC_ASSOCIATION_RETAIN); c.target = a; c.action = #selector(Act.go) }

    private var colorAct: Act?
    private func pickColor() {
        let p = NSColorPanel.shared; p.setTarget(nil); p.color = canvas.current.ns; p.showsAlpha = false
        colorAct = Act { [weak self] in if let c = p.color.usingColorSpace(.sRGB) { self?.canvas.restyle { $0.color = Int((c.redComponent * 255).rounded()) << 16 | Int((c.greenComponent * 255).rounded()) << 8 | Int((c.blueComponent * 255).rounded()) } } }
        p.isContinuous = false; p.setTarget(colorAct); p.setAction(#selector(Act.go)); p.makeKeyAndOrderFront(nil)
    }
    private static func swatch(_ r: NSRect, _ c: Int, _ on: Bool) {
        let m = NSRect(x: r.midX - 8, y: r.midY - 8, width: 16, height: 16); NSColor(hex: c).setFill(); NSBezierPath(ovalIn: m).fill()
        if c == Styles.cream { NSColor(hex: 0xB8C0C0).setStroke(); NSBezierPath(ovalIn: m).stroke() }
        if on { let p = NSBezierPath(ovalIn: m.insetBy(dx: -3, dy: -3)); p.lineWidth = 1.8; Theme.petrol.setStroke(); p.stroke() }
    }
    /// Zeichnet in doppelter Größe und verkleinert, damit raue Striche auch auf Retina fein bleiben. Mit `side` in ein Quadrat in der Mitte.
    private static func scaled(_ r: NSRect, _ side: CGFloat?, _ f: (CGContext, CGRect) -> Void) {
        guard let c = NSGraphicsContext.current?.cgContext else { return }
        let q = side.map { NSRect(x: r.midX - $0 / 2, y: r.midY - $0 / 2, width: $0, height: $0) } ?? r
        c.saveGState(); c.scaleBy(x: 0.5, y: 0.5); f(c, CGRect(x: q.minX * 2, y: q.minY * 2, width: q.width * 2, height: q.height * 2)); c.restoreGState()
    }
    /// Kleine Vorschau einer Variante.
    private static func sample(_ r: NSRect, _ s: Note) {
        guard let c = NSGraphicsContext.current?.cgContext else { return }
        func at(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: r.minX + r.width * x, y: r.minY + r.height * y) }
        var n = s; n.width = min(s.width, 4); n.fontSize = s.kind == .number ? 14 : min(17, s.fontSize * 0.62)
        switch s.kind {
        case .arrow, .line: n.a = at(0.2, 0.74); n.b = at(0.8, 0.26)
        case .pen: n.pts = [(0.16, 0.7), (0.28, 0.3), (0.42, 0.32), (0.44, 0.66), (0.58, 0.7), (0.7, 0.36), (0.84, 0.4)].map { at($0.0, $0.1) }; n.a = n.pts![0]; n.b = n.pts!.last!
        case .frame: n.a = at(0.2, 0.24); n.b = at(0.8, 0.76); n.width = min(n.width, 2.6)
        case .marker: n.a = at(0.16, 0.28); n.b = at(0.84, 0.72)
        case .number: n.text = "1"; n.a = at(0.5, 0.5); n.b = n.a
        default: n.text = "Abc"; let b = n.bounds; n.a = CGPoint(x: r.midX - b.width / 2, y: r.midY - b.height / 2); n.b = n.a
        }
        if n.halo { NSColor(hex: 0xB9C9C9).setFill(); NSBezierPath(roundedRect: r.insetBy(dx: 3, dy: 4), xRadius: 4, yRadius: 4).fill() }
        if s.kind == .marker { let a: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 12), .foregroundColor: Theme.text], z = ("Abc" as NSString).size(withAttributes: a); ("Abc" as NSString).draw(at: NSPoint(x: r.midX - z.width / 2, y: r.midY - z.height / 2), withAttributes: a) }
        if (n.rough ?? 0) > 0 {      // doppelt gerechnet, sonst wäre das Korn auf Retina grob
            c.saveGState(); c.scaleBy(x: 0.5, y: 0.5); n.scaled(2).with { $0.a.x *= 2; $0.a.y *= 2; $0.b.x *= 2; $0.b.y *= 2; $0.pts = $0.pts?.map { CGPoint(x: $0.x * 2, y: $0.y * 2) } }.paint(c); c.restoreGState()
        } else { n.paint(c) }
    }

    private func sync() {
        if syncing || undo == nil { return }; syncing = true; defer { syncing = false }
        if canvas.context != shown { buildOptions(canvas.context) }
        refresh.forEach { $0() }; menuRefresh.forEach { $0() }; for (t, b) in tools { b.on = t == canvas.tool }
        if Preview.shapes.contains(canvas.tool) { if shape != canvas.tool { shape = canvas.tool; Settings.set("Form", shape.rawValue) } }; form.symbolName = shape.symbol; form.on = Preview.shapes.contains(canvas.tool)
        undo.isEnabled = canvas.canUndo; redo.isEnabled = canvas.canRedo
        window.title = "snppr – Aufnahme \(canvas.img.width) × \(canvas.img.height)"; say(nil)
        let f = canvas.factor; slider.doubleValue = Double(log2(f)); percent.title = "\(Int((f * 100).rounded())) %"; percent.setAccessibilityLabel(percent.title); percent.needsDisplay = true
        percent.on = abs(f - 1) < 0.001; fit.on = canvas.fitted
    }
    private func say(_ t: String?) { status.stringValue = t ?? "\(canvas.img.width) × \(canvas.img.height) Bildpunkte" }

    private func copy() { Clip.image(canvas.render()); say("In die Zwischenablage kopiert.") }
    /// Datei zum Ziehen; ist die Aufnahme aus dem Verlauf schon entfernt, eine Kopie.
    private func file() -> URL {
        if FileManager.default.fileExists(atPath: entry.path) { return entry }
        let f = FileManager.default.temporaryDirectory.appendingPathComponent(entry.lastPathComponent); try? ImageOut.write(canvas.render(), f, .png); return f
    }
    private func save() {
        canvas.endText(true); let p = NSSavePanel(), pop = NSPopUpButton(), box = NSStackView(); var format = ImageOut.Format(rawValue: Settings.string("Format").flatMap(Int.init) ?? 0) ?? .png
        pop.addItems(withTitles: ImageOut.Format.allCases.map { $0.title }); pop.selectItem(at: format.rawValue); box.addArrangedSubview(Theme.label("Format:")); box.addArrangedSubview(pop); box.edgeInsets = NSEdgeInsets(top: 12, left: 20, bottom: 12, right: 20)
        box.frame.size = box.fittingSize; p.accessoryView = box; p.isExtensionHidden = false; p.allowedContentTypes = [format.type]; p.message = "Aufnahme speichern"
        action(pop) { format = ImageOut.Format(rawValue: pop.indexOfSelectedItem) ?? .png; p.allowedContentTypes = [format.type] }
        try? FileManager.default.createDirectory(at: Settings.imageFolder, withIntermediateDirectories: true); p.directoryURL = Settings.imageFolder; p.nameFieldStringValue = entry.deletingPathExtension().lastPathComponent + "." + format.ext
        p.beginSheetModal(for: window) { [weak self] r in
            guard let me = self, r == .OK, let u = p.url else { return }
            do { try ImageOut.write(me.canvas.render(), u, format); Settings.set("Format", "\(format.rawValue)"); Settings.imageFolder = u.deletingLastPathComponent(); me.say("Gespeichert: " + u.path) }
            catch { _ = alert("Speichern hat nicht geklappt", error.localizedDescription) }
        }
    }
}
