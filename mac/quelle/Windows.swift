import Cocoa

private func column(_ w: NSWindow, _ inset: CGFloat, _ spacing: CGFloat) -> NSStackView {
    let root = NSView(), s = NSStackView(); s.orientation = .vertical; s.alignment = .leading; s.spacing = spacing; s.translatesAutoresizingMaskIntoConstraints = false; root.addSubview(s)
    NSLayoutConstraint.activate([s.leadingAnchor.constraint(equalTo: root.leadingAnchor, constant: inset), s.trailingAnchor.constraint(equalTo: root.trailingAnchor, constant: -inset), s.topAnchor.constraint(equalTo: root.topAnchor, constant: inset), s.bottomAnchor.constraint(equalTo: root.bottomAnchor, constant: -inset)])
    w.contentView = root; return s
}
private func rowOf(_ v: [NSView], _ spacing: CGFloat = 8) -> NSStackView { let s = NSStackView(views: v); s.spacing = spacing; return s }

final class MainWindow {
    let window = Window("snppr", NSSize(width: 440, height: 480)); private var timer: Timer?, had = Capture.allowed
    init() {
        build(); window.center()
        NotificationCenter.default.addObserver(forName: NSApplication.didBecomeActiveNotification, object: nil, queue: .main) { [weak self] _ in self?.check() }
    }
    private func check() { if Capture.allowed != had { had = Capture.allowed; build() } }
    func build() {
        let s = column(window, 18, 8), w: CGFloat = 404
        let logo = NSImageView(image: NSImage(named: "logo") ?? NSImage()); logo.translatesAutoresizingMaskIntoConstraints = false; logo.widthAnchor.constraint(equalToConstant: 44).isActive = true; logo.heightAnchor.constraint(equalToConstant: 44).isActive = true
        let names = NSStackView(views: [Theme.label("snppr", 20, .bold), Theme.label("Bildschirmfotos und Videos auf dem Mac", 12, .regular, Theme.muted)]); names.orientation = .vertical; names.alignment = .leading; names.spacing = 1
        let head = rowOf([logo, names], 12); s.addArrangedSubview(head); s.setCustomSpacing(14, after: head)
        if !had {
            let card = ColorView(Theme.cream, border: Theme.amber, radius: 10); card.translatesAutoresizingMaskIntoConstraints = false; card.widthAnchor.constraint(equalToConstant: w).isActive = true
            let t = Theme.wrapping("macOS lässt snppr noch nicht auf den Bildschirm sehen. „Erlauben“ klicken, in den Systemeinstellungen snppr einschalten, danach snppr neu starten.\n\nSteht der Schalter dort schon auf „ein“, gehört er zu einer älteren Fassung: snppr in der Liste markieren, mit „−“ entfernen, dann hier noch einmal „Erlauben“ klicken.", 12.5, Theme.text); t.preferredMaxLayoutWidth = w - 28
            let c = NSStackView(views: [t, rowOf([Button("Erlauben", "lock.open", .primary) { CGRequestScreenCaptureAccess(); Capture.openSettings("Privacy_ScreenCapture") }, Button("snppr neu starten", "arrow.clockwise") { App.shared.restart() }])])
            c.orientation = .vertical; c.alignment = .leading; c.spacing = 10; c.translatesAutoresizingMaskIntoConstraints = false; card.addSubview(c)
            NSLayoutConstraint.activate([c.leadingAnchor.constraint(equalTo: card.leadingAnchor, constant: 14), c.trailingAnchor.constraint(equalTo: card.trailingAnchor, constant: -14), c.topAnchor.constraint(equalTo: card.topAnchor, constant: 12), c.bottomAnchor.constraint(equalTo: card.bottomAnchor, constant: -12)])
            s.addArrangedSubview(card); s.setCustomSpacing(14, after: card)
        }
        for c in Command.starters {
            let b = Button(c.title, c.symbol, .tile, width: w, height: 54) { App.shared.run(c, fromUI: true) }; b.sub = c.hint
            b.badgeWarn = Hotkeys.shared.conflicts.contains(c); b.badge = b.badgeWarn ? "Kürzel belegt" : c.hotkey.label; s.addArrangedSubview(b)
            if c == .region, let l = LastArea.saved {
                let k = Command.again.hotkey.label, a = Button("Letzten wiederholen: " + l.size + (k.isEmpty ? "" : "  " + k), "arrow.clockwise", height: 28, help: "Letzten Bereich wiederholen") { App.shared.run(.again, fromUI: true) }
                a.setAccessibilityLabel("Letzten Bereich wiederholen"); let r = rowOf([Theme.label("", 13), a]); r.setCustomSpacing(44, after: r.arrangedSubviews[0]); s.addArrangedSubview(r)
            }
        }
        let foot = rowOf([Button("Letzte Aufnahmen", "clock.arrow.circlepath") { App.shared.showShelf() }, Button("Einstellungen", "gearshape") { App.shared.showSettings() }, Button("snppr.de", "", .link) { NSWorkspace.shared.open(Theme.website) }]); s.setCustomSpacing(14, after: s.arrangedSubviews.last!); s.addArrangedSubview(foot)
        let top = window.frame.maxY; window.layoutIfNeeded(); window.setContentSize(window.contentView!.fittingSize); if window.isVisible { window.setFrameTopLeftPoint(NSPoint(x: window.frame.minX, y: top)) }
    }
}

final class SettingsWindow {
    let window = Window("snppr – Einstellungen", NSSize(width: 480, height: 480))
    init() { build(); window.center(); window.closed = { HotkeyField.stop() } }
    func build() {
        let s = column(window, 20, 8), w: CGFloat = 440
        s.addArrangedSubview(Theme.label("Tastenkürzel", 15, .bold)); s.addArrangedSubview(Theme.wrapping("Feld anklicken und die neue Kombination drücken. Rücktaste entfernt das Kürzel, Esc bricht ab."))
        for c in Command.allCases {
            let l = Theme.label(c.title); l.translatesAutoresizingMaskIntoConstraints = false; l.widthAnchor.constraint(equalToConstant: 190).isActive = true
            let f = HotkeyField(c) { [weak self] in Hotkeys.shared.register(); App.shared.keysChanged(); self?.build() }; let r = rowOf([l, f])
            if Hotkeys.shared.conflicts.contains(c) { r.addArrangedSubview(Theme.label("belegt", 12, .medium, Theme.red)) }
            s.addArrangedSubview(r)
        }
        let reset = Button("Kürzel zurücksetzen", "", .link) { [weak self] in Command.allCases.forEach { Settings.set("Kürzel." + $0.key, nil) }; Hotkeys.shared.register(); App.shared.keysChanged(); self?.build() }
        s.addArrangedSubview(reset); s.setCustomSpacing(16, after: reset)
        s.addArrangedSubview(Theme.label("Verhalten", 15, .bold))
        s.addArrangedSubview(Check("Beim Anmelden starten", Settings.autostart) { on in
            do { try Settings.setAutostart(on); return true } catch { _ = alert("Das ließ sich nicht umstellen", error.localizedDescription + "\n\nLiegt snppr im Ordner „Programme“?"); return false }
        })
        s.addArrangedSubview(Check("Jede Aufnahme sofort in die Zwischenablage kopieren", Settings.autoCopy) { Settings.autoCopy = $0; return true })
        let cd = Check("Vor Videos 3 Sekunden herunterzählen", Settings.countdown) { Settings.countdown = $0; return true }; s.addArrangedSubview(cd); s.setCustomSpacing(16, after: cd)
        s.addArrangedSubview(Theme.label("Videos speichern in", 15, .bold))
        let path = Theme.label((Settings.videoFolder.path as NSString).abbreviatingWithTildeInPath, 12, .regular, Theme.muted); path.lineBreakMode = .byTruncatingMiddle; path.translatesAutoresizingMaskIntoConstraints = false; path.widthAnchor.constraint(lessThanOrEqualToConstant: w - 110).isActive = true
        s.addArrangedSubview(rowOf([path, Button("Ändern") { [weak self] in let p = NSOpenPanel(); p.canChooseDirectories = true; p.canChooseFiles = false; p.canCreateDirectories = true; p.prompt = "Auswählen"; if p.runModal() == .OK, let u = p.url { Settings.videoFolder = u; self?.build() } }]))
        s.setCustomSpacing(16, after: s.arrangedSubviews.last!)
        s.addArrangedSubview(rowOf([Theme.label("snppr \(Theme.version)", 12, .regular, Theme.muted), Button("snppr.de", "", .link) { NSWorkspace.shared.open(Theme.website) }]))
        let top = window.frame.maxY; window.layoutIfNeeded(); window.setContentSize(NSSize(width: 480, height: window.contentView!.fittingSize.height)); if window.isVisible { window.setFrameTopLeftPoint(NSPoint(x: window.frame.minX, y: top)) }
    }
}

final class Check: NSButton {
    private var f: (Bool) -> Bool = { _ in true }
    convenience init(_ t: String, _ on: Bool, _ f: @escaping (Bool) -> Bool) { self.init(checkboxWithTitle: t, target: nil, action: nil); state = on ? .on : .off; self.f = f; target = self; action = #selector(go) }
    @objc private func go() { if !f(state == .on) { state = state == .on ? .off : .on } }
}

/// Feld, das die nächste Tastenkombination übernimmt.
final class HotkeyField: NSView {
    private static var monitor: Any?, active: HotkeyField?
    private let command: Command, done: () -> Void
    init(_ c: Command, _ done: @escaping () -> Void) {
        command = c; self.done = done; super.init(frame: .zero); translatesAutoresizingMaskIntoConstraints = false
        widthAnchor.constraint(equalToConstant: 170).isActive = true; heightAnchor.constraint(equalToConstant: 28).isActive = true
        setAccessibilityElement(true); setAccessibilityRole(.button); setAccessibilityLabel("Kürzel für " + c.title)
    }
    required init?(coder: NSCoder) { fatalError() }
    override func mouseDown(with event: NSEvent) { HotkeyField.stop(); HotkeyField.active = self; Hotkeys.shared.unregister(); needsDisplay = true; HotkeyField.monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] e in self?.key(e); return nil } }
    static func stop() { if let m = monitor { NSEvent.removeMonitor(m); Hotkeys.shared.register() }; monitor = nil; active?.needsDisplay = true; active = nil }
    private func key(_ e: NSEvent) {
        let h = Hotkey(code: Int(e.keyCode), mods: e.modifierFlags)
        if e.keyCode == 53 && h.mods.isEmpty { HotkeyField.stop(); return }
        if e.keyCode == 51 && h.mods.isEmpty { command.hotkey = .none; HotkeyField.stop(); done(); return }
        guard h.allowed else { NSSound.beep(); return }
        if let o = Command.allCases.first(where: { $0 != command && $0.hotkey == h }) { HotkeyField.stop(); _ = alert("Schon vergeben", "\(h.label) gehört bereits zu „\(o.title)“."); return }
        command.hotkey = h; HotkeyField.stop(); done()
    }
    override func draw(_ dirtyRect: NSRect) {
        let on = HotkeyField.active === self, p = NSBezierPath(roundedRect: bounds.insetBy(dx: 1, dy: 1), xRadius: 6, yRadius: 6); (on ? Theme.hover : Theme.card).setFill(); p.fill(); (on ? Theme.petrol : Theme.line).setStroke(); p.stroke()
        let l = command.hotkey.label, t = on ? "Kombination drücken …" : l.isEmpty ? "nicht vergeben" : l, a: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 13), .foregroundColor: l.isEmpty || on ? Theme.muted : Theme.text], z = (t as NSString).size(withAttributes: a)
        (t as NSString).draw(at: NSPoint(x: (bounds.width - z.width) / 2, y: (bounds.height - z.height) / 2), withAttributes: a)
    }
}

/// Nach einer Videoaufnahme: ansehen, ziehen, im Finder zeigen.
final class VideoDone {
    static var all: [VideoDone] = []
    let window = Window("snppr – Video", NSSize(width: 460, height: 160))
    init(_ r: Recorder.Result) {
        let s = column(window, 18, 10); s.addArrangedSubview(Theme.label("Video gespeichert", 16, .bold))
        let bytes = (try? r.url.resourceValues(forKeys: [.fileSizeKey]))?.fileSize ?? 0
        let n = Theme.label("\(r.url.lastPathComponent)  ·  \(ByteCountFormatter.string(fromByteCount: Int64(bytes), countStyle: .file))", 12.5, .regular, Theme.muted); s.addArrangedSubview(n)
        if let t = r.note { let l = Theme.wrapping(t, 12.5, Theme.red); l.preferredMaxLayoutWidth = 420; s.addArrangedSubview(l) }
        let drag = DragView(); drag.translatesAutoresizingMaskIntoConstraints = false; drag.files = { [r.url] }; drag.picture = { NSWorkspace.shared.icon(forFile: r.url.path) }; drag.toolTip = "Festhalten und in Ordner, Chat oder Webformular ziehen"
        let box = ColorView(Theme.hover, border: Theme.petrol, radius: 8), t = Theme.label("Hier festhalten und das Video hinziehen, wo es gebraucht wird", 12.5, .medium, Theme.petrolDark); box.frame = NSRect(x: 0, y: 0, width: 424, height: 44)
        t.frame = NSRect(x: 16, y: 13, width: 400, height: 18); box.addSubview(t); let cover = DragView(frame: box.bounds); cover.files = drag.files; cover.picture = drag.picture; box.addSubview(cover); drag.addSubview(box)
        drag.widthAnchor.constraint(equalToConstant: 424).isActive = true; drag.heightAnchor.constraint(equalToConstant: 44).isActive = true; s.addArrangedSubview(drag)
        s.addArrangedSubview(rowOf([Button("Ansehen", "play.fill", .primary) { NSWorkspace.shared.open(r.url) }, Button("Im Finder zeigen", "folder") { NSWorkspace.shared.activateFileViewerSelecting([r.url]) }, Button("Schließen") { [weak self] in self?.window.close() }]))
        window.setContentSize(window.contentView!.fittingSize); window.center(); VideoDone.all.append(self); window.closed = { [weak self] in VideoDone.all.removeAll { $0 === self } }
        window.present()
    }
}
