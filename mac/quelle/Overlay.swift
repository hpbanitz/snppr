import Cocoa
import Carbon.HIToolbox

enum Pick {
    case rect(NSScreen, CGRect, Shot)       // Ausschnitt in Punkten, Ursprung oben links auf diesem Bildschirm
    case window(OpenWindow, NSScreen, Shot)
    case screen(NSScreen, Shot)
}

/// Eingefrorener Bildschirm zum Auswählen. Die Fenster aktivieren snppr nicht, damit das andere Programm vorn bleibt.
final class Overlay {
    enum Mode { case region, text, video
        var help: String {
            switch self {
            case .region: return "Bereich aufziehen oder Fenster anklicken  ·  Wahltaste (⌥) halten: Standardgröße  ·  Enter: ganzer Bildschirm  ·  Esc: abbrechen"
            case .text: return "Bereich mit Schrift aufziehen oder Fenster anklicken  ·  Esc: abbrechen"
            case .video: return "Was soll ins Video? Bereich aufziehen, Fenster anklicken oder Enter für den ganzen Bildschirm  ·  Wahltaste (⌥) halten: Standardgröße  ·  Esc: abbrechen"
            }
        }
    }
    /// Was für alle Bildschirme gemeinsam gilt: das eingegebene Maß und der Bildschirm, auf dem ein Rahmen steht.
    final class Choice {
        var typed = "", fresh = false, tall = false; weak var owner: OverlayView?; var views: [OverlayView] = []
        var wanted: (w: Int, h: Int)? { let p = typed.split(separator: "×", omittingEmptySubsequences: false).map { Int($0) ?? 0 }; return p.count == 2 && p[0] > 0 && p[1] > 0 ? (p[0], p[1]) : nil }
    }
    private static var current: Overlay?
    static var active: Bool { current != nil }
    private var panels: [Panel] = []; private let choice = Choice()
    private let done: (Pick?) -> Void

    final class Panel: NSPanel { override var canBecomeKey: Bool { true } }

    private init(_ done: @escaping (Pick?) -> Void) { self.done = done }

    static func pick(_ mode: Mode, _ done: @escaping (Pick?) -> Void) {
        Task { @MainActor in
            do {
                let wins = Capture.windows(); var shots: [(NSScreen, Shot)] = []
                for s in NSScreen.screens { shots.append((s, try await Capture.screen(s))) }
                let o = Overlay(done); current = o; o.show(mode, shots, wins)
            } catch { done(nil); App.shared.failed(error) }
        }
    }

    private func show(_ mode: Mode, _ shots: [(NSScreen, Shot)], _ wins: [OpenWindow]) {
        let mouse = NSScreen.underMouse
        for (s, shot) in shots {
            let p = Panel(contentRect: s.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
            p.level = .screenSaver; p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]; p.isReleasedWhenClosed = false
            p.hidesOnDeactivate = false; p.disableCursorRects(); p.acceptsMouseMovedEvents = true; p.animationBehavior = .none; p.backgroundColor = .black
            let host = NSView(frame: NSRect(origin: .zero, size: s.frame.size)); host.wantsLayer = true; host.layer?.contents = shot.image; host.layer?.contentsGravity = .resize
            let v = OverlayView(frame: host.bounds, screen: s, shot: shot, windows: wins, mode: mode, choice: choice) { [weak self] r in self?.finish(r) }
            v.autoresizingMask = [.width, .height]; host.addSubview(v); choice.views.append(v); p.contentView = host; p.setFrame(s.frame, display: true); p.orderFrontRegardless(); panels.append(p)
            if s == mouse { p.makeKeyAndOrderFront(nil); p.makeFirstResponder(v); v.follow() }
        }
        // Bis macOS die neuen Fenster unter der Maus kennt, bleibt set() wirkungslos; bei ruhender Maus deshalb wiederholen.
        choice.views.forEach { v in for t in [0, 0.1, 0.3, 0.8] { v.repoint(after: t) } }
    }
    private func finish(_ r: Pick?) {
        guard Overlay.current === self else { return }
        Overlay.current = nil; panels.forEach { $0.orderOut(nil); $0.close() }; panels = []; choice.views = []; NSCursor.arrow.set(); done(r)
    }
}

final class OverlayView: NSView {
    let screen: NSScreen, shot: Shot, windows: [OpenWindow], mode: Overlay.Mode, choice: Overlay.Choice, finish: (Pick?) -> Void
    private var from: NSPoint?, offset = CGSize.zero, sel: NSRect?, before: NSRect?      // Aufziehen; before: Rahmen, an dessen Ecke gezogen wird
    private var fit: Format.Fit?, rollAt = 0.0, rollTimer: Timer?, option = false, optionReady = !NSEvent.modifierFlags.contains(.option)
    private(set) var edit: NSRect?; private var grab: (dx: Int, dy: Int, r: NSRect, at: NSPoint)?      // stehender Rahmen; grab: gezogene Seite, 0/0 = ganzer Rahmen
    private var placing = false, nudge = CGSize.zero, peek: NSRect?, over: OpenWindow?, mouse = NSPoint(x: -1, y: -1), low = false, why = "", pointer = NSCursor.crosshair
    private lazy var bar = SizeBar(self); private lazy var go = Button(mode == .video ? "Weiter" : "Aufnehmen", "", .primary, height: 30) { [weak self] in if let s = self, let r = s.edit { s.take(r) } }
    private var k: CGFloat { shot.scale }
    private var busy: Bool { from != nil || grab != nil }

    init(frame: NSRect, screen: NSScreen, shot: Shot, windows: [OpenWindow], mode: Overlay.Mode, choice: Overlay.Choice, finish: @escaping (Pick?) -> Void) {
        self.screen = screen; self.shot = shot; self.windows = windows; self.mode = mode; self.choice = choice; self.finish = finish
        super.init(frame: frame); setAccessibilityLabel("snppr Auswahl")
        if mode != .text { go.setFrameSize(go.fittingSize); go.translatesAutoresizingMaskIntoConstraints = true; go.isHidden = true; addSubview(go); addSubview(bar); refresh() }
    }
    required init?(coder: NSCoder) { fatalError() }
    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func updateTrackingAreas() {
        trackingAreas.forEach(removeTrackingArea)
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.mouseMoved, .mouseEnteredAndExited, .cursorUpdate, .activeAlways], owner: self)); super.updateTrackingAreas()
    }

    // MARK: Lage und Maße

    /// Rechteck eines Fensters auf diesem Bildschirm.
    private func local(_ w: OpenWindow) -> NSRect { w.frame.offsetBy(dx: -screen.top.minX, dy: -screen.top.minY) }
    /// Auf ganze Bildpunkte gerundet, damit die Anzeige genau der fertigen Datei entspricht.
    private func px(_ v: CGFloat) -> CGFloat { (v * k).rounded() / k }
    private func clamp(_ v: CGFloat, _ m: CGFloat) -> CGFloat { max(0, min(v, m)) }
    private func text(_ r: NSRect) -> String { "\(Int((r.width * k).rounded())) × \(Int((r.height * k).rounded()))" }
    func problem(_ w: Int, _ h: Int) -> String? { LastArea.problem(w, h, bounds.size, k) }
    /// Rahmen in fester Größe, folgt dem Mauszeiger.
    private var fixed: NSRect? {
        guard mode != .text, edit == nil, choice.owner == nil, let t = choice.wanted, problem(t.w, t.h) == nil else { return nil }
        let w = CGFloat(t.w) / k, h = CGFloat(t.h) / k, c = mouse.x < 0 ? NSPoint(x: bounds.midX, y: bounds.midY) : mouse
        return NSRect(x: px(clamp(c.x - w / 2 + nudge.width / k, bounds.width - w)), y: px(clamp(c.y - h / 2 + nudge.height / k, bounds.height - h)), width: w, height: h)
    }
    /// Seite oder Ecke unter dem Zeiger; bei sehr kleinen Rahmen gewinnt die nähere Seite.
    private func hit(_ p: NSPoint) -> (dx: Int, dy: Int)? {
        let near: CGFloat = 9; guard let r = edit, r.insetBy(dx: -near, dy: -near).contains(p) else { return nil }
        func side(_ v: CGFloat, _ size: CGFloat) -> Int { min(abs(v), abs(v - size)) > near ? 0 : abs(v) < abs(v - size) ? -1 : 1 }
        return (side(p.x - r.minX, r.width), side(p.y - r.minY, r.height))
    }
    private static let corners: [NSCursor] = {
        if #available(macOS 15.0, *) { return [.frameResize(position: .topLeft, directions: .all), .frameResize(position: .topRight, directions: .all)] }; return [.crosshair, .crosshair]
    }()
    private func cursor(_ p: NSPoint) -> NSCursor {
        guard let h = hit(p) else { return .crosshair }
        if h.dx == 0 && h.dy == 0 { return .openHand }; if h.dy == 0 { return .resizeLeftRight }; if h.dx == 0 { return .resizeUpDown }
        return OverlayView.corners[h.dx * h.dy < 0 ? 1 : 0]
    }

    // MARK: Maus

    func follow() {
        let g = NSEvent.mouseLocation, p = NSPoint(x: g.x - screen.frame.minX, y: screen.frame.maxY - g.y)
        update(bounds.contains(p) ? p : NSPoint(x: -1, y: -1))
    }
    private func update(_ p: NSPoint) {
        mouse = p; over = bounds.contains(p) && choice.owner == nil && fixed == nil ? windows.first { local($0).contains(p) } : nil; needsDisplay = true
    }
    private func at(_ e: NSEvent) -> NSPoint { let p = convert(e.locationInWindow, from: nil); return NSPoint(x: min(max(0, p.x), bounds.width), y: min(max(0, p.y), bounds.height)) }
    /// Zeiger passend zur Stelle unter der Maus. Ohne cursorRects: AppKit setzt darüber beim Wechsel zwischen Leiste und Rahmen den vorigen Zeiger wieder ein.
    private func point(_ c: NSCursor) { let new = c != pointer; pointer = c; c.set(); if new { verify(4) } }
    /// snppr ist beim Auswählen nicht die aktive App, dann geht ein set() manchmal ins Leere. AppKit hält den Zeiger trotzdem für gesetzt
    /// und übergeht jedes weitere set() desselben Zeigers. Deshalb nachsehen, was das System zeigt, und notfalls über einen anderen Zeiger wechseln.
    private func verify(_ n: Int) {
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.06) { [weak self] in
            guard let s = self, s.window != nil, s.screen.frame.contains(NSEvent.mouseLocation), let real = NSCursor.currentSystem else { return }
            if real.hotSpot == s.pointer.hotSpot && real.image.size == s.pointer.image.size { return }
            (s.pointer == .arrow ? NSCursor.crosshair : .arrow).set(); s.pointer.set(); if n > 1 { s.verify(n - 1) }
        }
    }
    private func point(at p: NSPoint) { point(covered(p) ? .arrow : cursor(p)) }
    private func covered(_ p: NSPoint) -> Bool { [bar, go].contains { $0.superview != nil && !$0.isHidden && $0.frame.contains(p) } }
    /// Auch ohne Mausbewegung, etwa wenn die Liste zuklappt oder der Rahmen unter der Maus seine Größe ändert.
    func repoint(after t: Double = 0) {
        DispatchQueue.main.asyncAfter(deadline: .now() + t) { [weak self] in
            guard let s = self, s.window != nil, !s.busy else { return }; let g = NSEvent.mouseLocation, p = NSPoint(x: g.x - s.screen.frame.minX, y: s.screen.frame.maxY - g.y)
            if s.bounds.contains(p) { s.point(at: p); s.verify(2) }
        }
    }
    override func cursorUpdate(with e: NSEvent) { if busy { pointer.set() } else { point(at: at(e)) } }

    override func mouseMoved(with e: NSEvent) {
        if window?.isKeyWindow == false { window?.makeKey(); window?.makeFirstResponder(self) }
        let p = at(e)
        if covered(p) { point(.arrow); if over != nil { over = nil; needsDisplay = true }; return }
        if p != mouse { nudge = .zero }
        point(cursor(p)); update(p)
    }
    override func mouseExited(with e: NSEvent) { if !busy && !placing { update(NSPoint(x: -1, y: -1)) } }
    override func mouseDown(with e: NSEvent) {
        let p = at(e); bar.open = false; peek = nil; why = ""; offset = .zero
        if let r = edit {
            if let h = hit(p) {
                forget(); mouse = p
                if h.dx != 0 && h.dy != 0 {     // Ecke: wie beim Aufziehen von der gegenüberliegenden Ecke aus, also auch mit Wahltaste
                    from = NSPoint(x: h.dx < 0 ? r.maxX : r.minX, y: h.dy < 0 ? r.maxY : r.minY); offset = CGSize(width: (h.dx < 0 ? r.minX : r.maxX) - p.x, height: (h.dy < 0 ? r.minY : r.maxY) - p.y)
                    sel = r; before = r; edit = nil; aim(e.modifierFlags)
                } else { grab = (h.dx, h.dy, r, p); if h.dx == 0 && h.dy == 0 { point(.closedHand) } }
                refresh(); return
            }
            drop(); begin(p); over = nil
        } else if let o = choice.owner { o.drop(); begin(p); over = nil }      // Rahmen auf einem anderen Bildschirm verwerfen
        else if fixed != nil { if p != mouse { nudge = .zero }; placing = true; update(p) }
        else { begin(p) }
    }
    private func begin(_ p: NSPoint) { from = NSPoint(x: px(p.x), y: px(p.y)); sel = nil; before = nil; update(p); refresh() }
    /// Stehenden Rahmen und eingegebenes Maß verwerfen.
    private func drop() { edit = nil; choice.owner = nil; forget() }
    private func forget() { choice.typed = ""; choice.fresh = false; choice.views.forEach { $0.refresh() } }

    override func mouseDragged(with e: NSEvent) {
        if placing { let p = at(e); if p != mouse { nudge = .zero }; update(p) } else if grab != nil { mouse = at(e); pull() } else if from != nil { mouse = at(e); aim(e.modifierFlags) }
    }
    /// Eine Seite oder der ganze Rahmen folgt dem Zeiger.
    private func pull() {
        guard let g = grab else { return }; let mx = mouse.x - g.at.x, my = mouse.y - g.at.y, r = g.r
        if g.dx == 0 && g.dy == 0 { edit = NSRect(x: px(clamp(r.minX + mx, bounds.width - r.width)), y: px(clamp(r.minY + my, bounds.height - r.height)), width: r.width, height: r.height); needsDisplay = true; return }
        func span(_ a: CGFloat, _ size: CGFloat, _ d: Int, _ by: CGFloat, _ end: CGFloat) -> (CGFloat, CGFloat) {
            if d == 0 { return (a, size) }; let still = d < 0 ? a + size : a, side = px(clamp((d < 0 ? a : a + size) + by, end)), w = max(4, abs(side - still)); return (min(min(still, side), end - w), w)
        }
        let x = span(r.minX, r.width, g.dx, mx, bounds.width), y = span(r.minY, r.height, g.dy, my, bounds.height)
        edit = NSRect(x: x.0, y: y.0, width: x.1, height: y.1); needsDisplay = true
    }
    /// Rahmen neu berechnen. Die Wahltaste kann auch zum Kürzel gehören, das die Auswahl geöffnet hat; sie zählt erst nach neuem Drücken.
    private func aim(_ m: NSEvent.ModifierFlags) {
        if !m.contains(.option) { optionReady = true }
        option = optionReady && m.contains(.option) && m.intersection([.control, .command]).isEmpty
        guard let f = from else { return }; let p = NSPoint(x: px(clamp(mouse.x + offset.width, bounds.width)), y: px(clamp(mouse.y + offset.height, bounds.height))), w = abs(p.x - f.x), h = abs(p.y - f.y)
        guard sel != nil || max(w, h) > 4 else { return }
        fit = nil; sel = NSRect(x: min(f.x, p.x), y: min(f.y, p.y), width: w, height: h)
        if option {
            let room = CGSize(width: p.x < f.x ? f.x : bounds.width - f.x, height: p.y < f.y ? f.y : bounds.height - f.y)
            if let t = Format.fit(CGSize(width: w, height: h), room: room, scale: Double(k)) {
                sel = NSRect(x: p.x < f.x ? f.x - t.size.width : f.x, y: p.y < f.y ? f.y - t.size.height : f.y, width: t.size.width, height: t.size.height); fit = t
            }
        }
        roll(); needsDisplay = true
    }
    /// Lässt die Liste weich zur gewählten Größe rollen; beim ersten Zeigen steht sie gleich richtig.
    private func roll() {
        guard let i = fit.map({ Double($0.index) }) else { rollTimer?.invalidate(); rollTimer = nil; return }
        if rollTimer != nil { return }; rollAt = i
        let t = Timer(timeInterval: 1 / 60, repeats: true) { [weak self] t in
            guard let self = self, self.window != nil, let i = self.fit.map({ Double($0.index) }) else { t.invalidate(); return }
            if self.rollAt == i { return }
            self.rollAt = abs(i - self.rollAt) < 0.03 ? i : self.rollAt + (i - self.rollAt) * 0.25; self.setNeedsDisplay(self.rollRect.insetBy(dx: -2, dy: -2))
        }
        RunLoop.main.add(t, forMode: .common); rollTimer = t
    }
    private var rollRect: NSRect {
        let w: CGFloat = 168, h: CGFloat = 110, right = mouse.x + 20; let x: CGFloat = right + w < bounds.width ? right : mouse.x - 20 - w
        return NSRect(x: max(4, x), y: max(4, min(mouse.y - h / 2, bounds.height - h - 4)), width: w, height: h)
    }
    /// Gewählte Größe in der Mitte, zwei kleinere darüber, zwei größere darunter; was nicht passt, ist blass.
    private func drawRoll(_ f: Format.Fit) {
        let r = rollRect, row: CGFloat = 22, shape = NSBezierPath(roundedRect: r, xRadius: 8, yRadius: 8)
        NSGraphicsContext.saveGraphicsState(); shape.addClip(); NSColor(hex: 0x1D2B2D, alpha: 0.94).setFill(); r.fill(); Theme.petrol.setFill(); NSRect(x: r.minX, y: r.minY + 2 * row, width: r.width, height: row).fill()
        for (i, e) in f.list.enumerated() {
            let y: CGFloat = r.minY + CGFloat(Double(i) - rollAt + 2) * row; if y <= r.minY - row || y >= r.maxY { continue }
            let c = Theme.cream.withAlphaComponent(e.fits ? (i == f.index ? 1 : 0.8) : 0.35); let a: [NSAttributedString.Key: Any] = [.font: NSFont.monospacedDigitSystemFont(ofSize: 12, weight: i == f.index ? .semibold : .regular), .foregroundColor: c]
            (e.format.text as NSString).draw(at: NSPoint(x: r.minX + 12, y: y + 3), withAttributes: a)
            let z = (e.format.ratio as NSString).size(withAttributes: a); (e.format.ratio as NSString).draw(at: NSPoint(x: r.maxX - 12 - z.width, y: y + 3), withAttributes: a)
        }
        NSGraphicsContext.restoreGraphicsState()
    }
    override func flagsChanged(with e: NSEvent) { aim(e.modifierFlags) }
    override func mouseUp(with e: NSEvent) {
        let now = e.modifierFlags.contains(.shift)      // Umschalt beim Loslassen: ohne Zwischenschritt aufnehmen
        if placing { placing = false; update(at(e)); if let r = fixed { take(r) }; return }
        if grab != nil { mouse = at(e); pull(); grab = nil; if now, let r = edit { take(r) } else { point(cursor(mouse)); refresh() }; return }
        guard from != nil else { return }; if sel != nil { mouse = at(e); aim(e.modifierFlags) }; from = nil; before = nil
        if let r = sel?.intersection(bounds) {
            sel = nil; fit = nil; roll()
            if r.width < 4 || r.height < 4 { choice.owner = nil; update(mouse); refresh() }
            else if now || mode == .text { take(r) } else { edit = r; choice.owner = self; over = nil; choice.views.forEach { $0.refresh() }; point(cursor(mouse)) }
        } else if let w = over { finish(.window(w, screen, shot)) } else { update(mouse); refresh() }
    }
    override func rightMouseDown(with e: NSEvent) { finish(nil) }
    private func take(_ r: NSRect) {
        if mode != .text { LastArea.saved = LastArea(screen: screen.uuid, x: Double(r.minX), y: Double(r.minY), w: Int((r.width * k).rounded()), h: Int((r.height * k).rounded())) }
        finish(.rect(screen, r, shot))
    }

    // MARK: Feste Größe und letzter Bereich

    /// Text wie „1200×630“; keep: aus der Liste, die nächste Ziffer beginnt eine neue Eingabe.
    func size(_ t: String, keep: Bool = false) {
        choice.typed = t; choice.fresh = keep; nudge = .zero; why = ""; let v = choice.owner ?? self
        if let s = choice.wanted {
            if s.w != s.h { choice.tall = s.h > s.w }
            if let r = v.edit, v.problem(s.w, s.h) == nil { let w = CGFloat(s.w) / v.k, h = CGFloat(s.h) / v.k; v.edit = NSRect(x: v.px(v.clamp(r.minX, v.bounds.width - w)), y: v.px(v.clamp(r.minY, v.bounds.height - h)), width: w, height: h) }
        }
        choice.views.forEach { $0.update($0.mouse); $0.refresh() }
    }
    func free() { (choice.owner ?? self).drop(); size("") }
    func turn() { choice.tall.toggle(); if let s = choice.wanted { size("\(s.h)×\(s.w)", keep: true) } else { refresh() } }
    /// Hinweis zum eingegebenen Maß; eine noch unfertige Höhe zählt nicht als Fehler.
    var complaint: String { if !why.isEmpty { return why }; guard let s = choice.wanted, !(s.w >= 10 && s.h < 10) else { return "" }; return (choice.owner ?? self).problem(s.w, s.h) ?? "" }
    private func last(_ l: LastArea) -> (OverlayView, NSRect?) { let v = choice.views.first { $0.screen.uuid == l.screen } ?? self; return (v, l.rect(v.bounds.size, v.k)) }
    func again() {
        guard let l = LastArea.saved else { return }; let (v, r) = last(l)
        if let r = r { v.take(r) } else { why = v.problem(l.w, l.h) ?? ""; refresh() }
    }
    func preview(_ on: Bool) { choice.views.forEach { $0.peek = nil; $0.needsDisplay = true }; if on, let l = LastArea.saved { let (v, r) = last(l); v.peek = r } }

    override func keyDown(with e: NSEvent) { (choice.owner ?? self).key(e) }
    private func key(_ e: NSEvent) {
        let code = Int(e.keyCode)
        if code == kVK_Escape {
            if from != nil { from = nil; sel = nil; fit = nil; roll(); edit = before; before = nil; update(mouse); refresh() } else if let g = grab { grab = nil; edit = g.r; refresh() } else { finish(nil) }
            return
        }
        if busy || placing || !e.modifierFlags.intersection([.command, .control, .option]).isEmpty { return }
        if code == kVK_Return || code == kVK_ANSI_KeypadEnter {
            if let r = edit ?? fixed { take(r) } else if choice.typed.isEmpty { finish(.screen(screen, shot)) } else { NSSound.beep() }
            return
        }
        if mode == .text { return }
        let step: CGFloat = e.modifierFlags.contains(.shift) ? 10 : 1
        if let a = [kVK_LeftArrow: CGSize(width: -step, height: 0), kVK_RightArrow: CGSize(width: step, height: 0), kVK_UpArrow: CGSize(width: 0, height: -step), kVK_DownArrow: CGSize(width: 0, height: step)][code] {
            if let r = edit { edit = NSRect(x: px(clamp(r.minX + a.width / k, bounds.width - r.width)), y: px(clamp(r.minY + a.height / k, bounds.height - r.height)), width: r.width, height: r.height); refresh() }
            else if fixed != nil { nudge.width += a.width; nudge.height += a.height; needsDisplay = true }
            return
        }
        let base = choice.fresh ? "" : choice.typed
        if code == kVK_Delete { size(String(base.dropLast())); return }
        guard let c = e.characters?.lowercased().first else { return }
        if c.isASCII && c.isNumber { if (base.split(separator: "×", omittingEmptySubsequences: false).last ?? "").count < 5 { size(base + String(c)) } }
        else if "x×*,; ".contains(c) { if !base.isEmpty && !base.contains("×") { size(base + "×") } }
        else if c == "w" { again() }
    }

    // MARK: Anzeige

    private var help: String {
        if edit != nil { return "Seiten und Ecken ziehen  ·  innen verschieben  ·  Enter oder „\(go.title)“  ·  Esc: abbrechen" }
        if fixed != nil { return "Rahmen platzieren und klicken  ·  Pfeiltasten: 1 Bildpunkt, mit Umschalt 10  ·  Enter: \(mode == .video ? "übernehmen" : "aufnehmen")  ·  Esc: abbrechen" }
        return mode.help
    }
    /// Leiste und Knopf neu anordnen. Beide weichen dem stehenden Rahmen nach unten aus, sonst wären seine Anfasser verdeckt.
    func refresh() {
        needsDisplay = true; if mode == .text { return }
        bar.build(); bar.isHidden = busy; let s = bar.frame.size
        if !bar.open { let r = (edit ?? .zero).insetBy(dx: -14, dy: -14), area = NSRect(x: 0, y: 40, width: bounds.width, height: 48 + s.height); low = edit != nil && r.intersects(area) && r.maxY < bounds.height - 100 - s.height }
        bar.setFrameOrigin(NSPoint(x: ((bounds.width - s.width) / 2).rounded(), y: low ? bounds.height - 56 - s.height : 80))
        go.isHidden = edit == nil || grab != nil; repoint(); guard let r = edit else { return }
        let z = go.fittingSize, inside = r.maxY + 8 + z.height > bounds.height
        go.frame = NSRect(x: clamp(r.maxX - z.width - (inside ? 14 : 0), bounds.width - z.width - 4), y: inside ? min(r.maxY, bounds.height) - z.height - 14 : r.maxY + 10, width: z.width, height: z.height)
    }
    override func draw(_ dirtyRect: NSRect) {
        let set = peek ?? sel ?? edit ?? (mouse.x < 0 ? nil : fixed), hole = set ?? (from == nil ? over.map { local($0).intersection(bounds) } : nil)
        let dim = NSBezierPath(rect: bounds); if let h = hole { dim.appendRect(h) }; dim.windingRule = .evenOdd
        NSColor(white: 0, alpha: 0.42).setFill(); dim.fill()
        if let h = hole {
            (fit != nil || set != nil && sel == nil ? Theme.petrol : Theme.amber).setStroke(); let p = NSBezierPath(rect: h.insetBy(dx: -1, dy: -1)); p.lineWidth = 2; p.stroke()
            let s = peek != nil ? text(h) + " · letzter Bereich" : fit?.label ?? (sel == nil && edit == nil && set != nil ? text(h) + (mode == .video ? " · Klick übernimmt" : " · Klick nimmt auf") : text(h))
            tag(s, NSPoint(x: h.minX, y: h.minY > 40 ? h.minY - 36 : h.minY + 12), 12)
            if peek == nil && edit != nil {
                for x in [h.minX, h.midX, h.maxX] { for y in [h.minY, h.midY, h.maxY] where x != h.midX || y != h.midY {
                    let g = NSBezierPath(roundedRect: NSRect(x: min(max(x, 5), bounds.width - 5) - 5, y: min(max(y, 5), bounds.height - 5) - 5, width: 10, height: 10), xRadius: 3, yRadius: 3); Theme.petrol.setFill(); g.fill(); NSColor.white.setStroke(); g.lineWidth = 2; g.stroke()
                } }
            }
        }
        if set == nil && from == nil && mouse.x >= 0 {
            NSColor(white: 1, alpha: 0.35).setFill(); NSRect(x: mouse.x, y: 0, width: 1, height: bounds.height).fill(); NSRect(x: 0, y: mouse.y, width: bounds.width, height: 1).fill()
        }
        if let f = fit, from != nil { drawRoll(f) }
        if !busy && (mouse.x >= 0 || edit != nil) {
            let w = size(help, 13).width + 24
            tag(help, NSPoint(x: (bounds.width - w) / 2, y: low ? bounds.height - 48 : 46), 13)
        }
    }
    private func size(_ s: String, _ px: CGFloat) -> NSSize { (s as NSString).size(withAttributes: [.font: NSFont.systemFont(ofSize: px, weight: .medium)]) }
    private func tag(_ s: String, _ at: NSPoint, _ px: CGFloat) {
        let z = size(s, px), r = NSRect(x: max(4, min(at.x, bounds.width - z.width - 28)), y: at.y, width: z.width + 24, height: z.height + 10)
        NSColor(hex: 0x1D2B2D, alpha: 0.94).setFill(); NSBezierPath(roundedRect: r, xRadius: 7, yRadius: 7).fill()
        (s as NSString).draw(at: NSPoint(x: r.minX + 12, y: r.minY + 5), withAttributes: [.font: NSFont.systemFont(ofSize: px, weight: .medium), .foregroundColor: Theme.cream])
    }
}
