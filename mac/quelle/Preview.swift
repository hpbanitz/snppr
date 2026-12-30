import Cocoa
import UniformTypeIdentifiers

/// Vorschaufenster mit Werkzeugleiste, Optionsleiste, Bild und Fußzeile.
final class Preview {
    static var all: [Preview] = []
    let entry: URL, canvas: Canvas, window: Window
    private let options = NSStackView(), status = Theme.label("", 12, .regular, Theme.muted), scroll = NSScrollView()
    private var tools: [Tool: Button] = [:], undo: Button!, redo: Button!, zoom: Button!, shown: Tool?, refresh: [() -> Void] = [], dirty = false, autosave: Timer?, syncing = false, observer: NSObjectProtocol?

    static func show(_ s: Shot, _ entry: URL, crop: CGRect? = nil, notes: [Note] = []) { let p = Preview(s, entry, crop, notes); all.append(p); p.window.present(); p.window.makeFirstResponder(p.canvas); p.canvas.relayout(); p.sync() }
    static func open(_ entry: URL) {
        if let p = all.first(where: { $0.entry == entry }) { p.window.present(); return }
        if let (s, c, n) = History.open(entry) { show(s, entry, crop: c, notes: n) }
    }

    private init(_ s: Shot, _ entry: URL, _ crop: CGRect?, _ notes: [Note]) {
        self.entry = entry; canvas = Canvas(s, crop: crop, notes: notes)
        let v = NSScreen.underMouse.visibleFrame, w = CGFloat(s.image.width) / s.scale, h = CGFloat(s.image.height) / s.scale
        window = Window("snppr – Aufnahme \(s.image.width) × \(s.image.height)", NSSize(width: min(v.width * 0.92, max(1100, w + 70)), height: min(v.height * 0.92 - 28, max(500, h + 190))), resizable: true)
        window.minSize = NSSize(width: min(1100, v.width * 0.92), height: 420)
        window.setFrameOrigin(NSPoint(x: v.midX - window.frame.width / 2, y: v.midY - window.frame.height / 2))
        build()
        canvas.changed = { [weak self] in self?.sync() }
        canvas.edited = { [weak self] in guard let me = self else { return }; me.dirty = true; me.autosave?.invalidate(); me.autosave = Timer.scheduledTimer(withTimeInterval: 0.9, repeats: false) { _ in me.store() } }
        canvas.copyImage = { [weak self] in self?.copy() }; canvas.save = { [weak self] in self?.save() }
        window.closed = { [weak self] in guard let me = self else { return }; me.canvas.endText(true); me.store(); if let o = me.observer { NotificationCenter.default.removeObserver(o) }; Preview.all.removeAll { $0 === me } }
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
        for (v, h) in [(bar, 62), (l1, 1), (opt, 48), (l2, 1), (scroll, 0), (foot, 28)] as [(NSView, CGFloat)] {
            v.translatesAutoresizingMaskIntoConstraints = false; root.addSubview(v)
            NSLayoutConstraint.activate([v.leadingAnchor.constraint(equalTo: root.leadingAnchor), v.trailingAnchor.constraint(equalTo: root.trailingAnchor), v.topAnchor.constraint(equalTo: y)])
            if h > 0 { v.heightAnchor.constraint(equalToConstant: h).isActive = true }; y = v.bottomAnchor
        }
        y.constraint(equalTo: root.bottomAnchor).isActive = true

        let row = stack(bar, 10, 2)
        for t in Tool.allCases {
            let b = Button(t.title, t.symbol, .tool, width: t == .redact ? 74 : t == .crop ? 84 : t == .none ? 72 : 62, height: 50, help: t.help) { [weak self] in guard let c = self?.canvas else { return }; c.set(c.tool == t ? .none : t) }
            tools[t] = b; row.addArrangedSubview(b); if t == .none || t == .crop { row.addArrangedSubview(gap(26)) }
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
        zoom = Button("100 %  ·  Einpassen", "", .link, width: 190, height: 24) { [weak self] in guard let c = self?.canvas else { return }; c.setZoom(1 / c.scale, fit: !c.fitted) }
        status.translatesAutoresizingMaskIntoConstraints = false; status.lineBreakMode = .byTruncatingMiddle; status.setContentCompressionResistancePriority(.defaultLow, for: .horizontal); foot.addSubview(status); foot.addSubview(zoom)
        NSLayoutConstraint.activate([status.leadingAnchor.constraint(equalTo: foot.leadingAnchor, constant: 14), status.centerYAnchor.constraint(equalTo: foot.centerYAnchor), zoom.trailingAnchor.constraint(equalTo: foot.trailingAnchor, constant: -8), zoom.centerYAnchor.constraint(equalTo: foot.centerYAnchor), status.trailingAnchor.constraint(lessThanOrEqualTo: zoom.leadingAnchor, constant: -8)])
    }
    private func stack(_ p: NSView, _ x: CGFloat, _ spacing: CGFloat) -> NSStackView {
        let s = NSStackView(); s.spacing = spacing; s.translatesAutoresizingMaskIntoConstraints = false; p.addSubview(s)
        NSLayoutConstraint.activate([s.leadingAnchor.constraint(equalTo: p.leadingAnchor, constant: x), s.centerYAnchor.constraint(equalTo: p.centerYAnchor)]); return s
    }
    private func gap(_ h: CGFloat) -> NSView {
        let g = NSView(), l = ColorView(Theme.line); for v in [g, l] { v.translatesAutoresizingMaskIntoConstraints = false }; g.addSubview(l)
        NSLayoutConstraint.activate([g.widthAnchor.constraint(equalToConstant: 11), g.heightAnchor.constraint(equalToConstant: h), l.widthAnchor.constraint(equalToConstant: 1), l.heightAnchor.constraint(equalToConstant: h), l.centerXAnchor.constraint(equalTo: g.centerXAnchor), l.centerYAnchor.constraint(equalTo: g.centerYAnchor)]); return g
    }

    // MARK: Optionsleiste

    private func buildOptions(_ t: Tool) {
        shown = t; refresh = []; options.arrangedSubviews.forEach { $0.removeFromSuperview() }; let c = canvas
        if t == .none || t == .crop || t == .redact {
            options.addArrangedSubview(Theme.label(t == .crop ? "Den Teil aufziehen, der bleiben soll." : t == .redact ? "Bereich aufziehen. Im gespeicherten Bild ist er endgültig schwarz." : "Werkzeug wählen oder ein eingesetztes Objekt anklicken, um es zu ändern. Doppelklick auf einen Text bearbeitet ihn.", 13, .regular, Theme.muted)); return
        }
        func add(_ w: CGFloat, _ name: String, look: Button.Look = .tool, _ paint: ((NSRect, NSColor) -> Void)?, _ run: @escaping () -> Void) -> Button {
            let b = Button(paint == nil ? name : "", "", look, width: w, height: 36, help: name, run: run); b.paint = paint; options.addArrangedSubview(b); return b
        }
        for p in Styles.presets(t, c.scale) {
            let b = add(46, "Variante", { r, _ in Preview.sample(r, p.scaled(1 / c.scale)) }) { c.restyle { $0 = $0.styled(p) } }
            refresh.append { b.on = c.current.sameStyle(p) }
        }
        options.addArrangedSubview(gap(26))
        for col in Styles.palette { let b = add(26, "Farbe", look: .plain, { r, _ in Preview.swatch(r, col, c.current.color == col) }) { c.restyle { $0.color = col } }; refresh.append { b.needsDisplay = true } }
        let own = add(30, "Eigene Farbe", look: .plain, { r, _ in
            if !Styles.palette.contains(c.current.color) { Preview.swatch(r, c.current.color, true); return }
            Theme.muted.setStroke(); let p = NSBezierPath(); p.lineWidth = 1.6; p.move(to: NSPoint(x: r.midX - 5, y: r.midY)); p.line(to: NSPoint(x: r.midX + 5, y: r.midY)); p.move(to: NSPoint(x: r.midX, y: r.midY - 5)); p.line(to: NSPoint(x: r.midX, y: r.midY + 5)); p.stroke()
        }) { [weak self] in self?.pickColor() }
        refresh.append { own.needsDisplay = true }
        if t == .marker { return }
        options.addArrangedSubview(gap(26))
        if t == .arrow || t == .frame {
            for w in [2, 4, 7, 11] as [CGFloat] {
                let b = add(32, "Strichstärke \(Int(w))", { r, f in f.setStroke(); let p = NSBezierPath(); p.lineWidth = w * 0.8; p.lineCapStyle = .round; p.move(to: NSPoint(x: r.midX - 7, y: r.midY)); p.line(to: NSPoint(x: r.midX + 7, y: r.midY)); p.stroke() }) { c.restyle { $0.width = w * c.scale } }
                refresh.append { b.on = abs(c.current.width - w * c.scale) < 0.6 * c.scale }
            }
            options.addArrangedSubview(gap(26))
            func flag(_ n: String, _ w: CGFloat, _ k: WritableKeyPath<Note, Bool>) { let b = add(w, n, nil) { c.restyle { $0[keyPath: k].toggle() } }; refresh.append { b.on = c.current[keyPath: k] } }
            flag("Gestrichelt", 84, \.dash); flag("Kontur", 58, \.halo); if t == .frame { flag("Gefüllt", 58, \.filled) }
        } else {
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
        if c == Styles.white { NSColor(hex: 0xB8C0C0).setStroke(); NSBezierPath(ovalIn: m).stroke() }
        if on { let p = NSBezierPath(ovalIn: m.insetBy(dx: -3, dy: -3)); p.lineWidth = 1.8; Theme.petrol.setStroke(); p.stroke() }
    }
    /// Kleine Vorschau einer Variante.
    private static func sample(_ r: NSRect, _ s: Note) {
        guard let c = NSGraphicsContext.current?.cgContext else { return }
        func at(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: r.minX + r.width * x, y: r.minY + r.height * y) }
        var n = s; n.width = min(s.width, 4); n.fontSize = s.kind == .number ? 14 : min(17, s.fontSize * 0.62)
        switch s.kind {
        case .arrow: n.a = at(0.2, 0.74); n.b = at(0.8, 0.26)
        case .frame: n.a = at(0.2, 0.24); n.b = at(0.8, 0.76); n.width = min(n.width, 2.6)
        case .marker: n.a = at(0.16, 0.28); n.b = at(0.84, 0.72)
        case .number: n.text = "1"; n.a = at(0.5, 0.5); n.b = n.a
        default: n.text = "Abc"; let b = n.bounds; n.a = CGPoint(x: r.midX - b.width / 2, y: r.midY - b.height / 2); n.b = n.a
        }
        if n.halo { NSColor(hex: 0xB9C9C9).setFill(); NSBezierPath(roundedRect: r.insetBy(dx: 3, dy: 4), xRadius: 4, yRadius: 4).fill() }
        if s.kind == .marker { let a: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 12), .foregroundColor: Theme.text], z = ("Abc" as NSString).size(withAttributes: a); ("Abc" as NSString).draw(at: NSPoint(x: r.midX - z.width / 2, y: r.midY - z.height / 2), withAttributes: a) }
        n.paint(c)
    }

    private func sync() {
        if syncing || undo == nil { return }; syncing = true; defer { syncing = false }
        if canvas.context != shown { buildOptions(canvas.context) }
        refresh.forEach { $0() }; for (t, b) in tools { b.on = t == canvas.tool }
        undo.isEnabled = canvas.canUndo; redo.isEnabled = canvas.canRedo
        window.title = "snppr – Aufnahme \(canvas.img.width) × \(canvas.img.height)"; say(nil)
        zoom.title = "\(Int((canvas.zoom * canvas.scale * 100).rounded())) %  ·  " + (canvas.fitted ? "Originalgröße" : "Einpassen"); zoom.needsDisplay = true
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
