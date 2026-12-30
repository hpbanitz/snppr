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
    private static var current: Overlay?
    static var active: Bool { current != nil }
    private var panels: [Panel] = []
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
            p.hidesOnDeactivate = false; p.acceptsMouseMovedEvents = true; p.animationBehavior = .none; p.backgroundColor = .black
            let host = NSView(frame: NSRect(origin: .zero, size: s.frame.size)); host.wantsLayer = true; host.layer?.contents = shot.image; host.layer?.contentsGravity = .resize
            let v = OverlayView(frame: host.bounds, screen: s, shot: shot, windows: wins, help: mode.help) { [weak self] r in self?.finish(r) }
            v.autoresizingMask = [.width, .height]; host.addSubview(v); p.contentView = host; p.setFrame(s.frame, display: true); p.orderFrontRegardless(); panels.append(p)
            if s == mouse { p.makeKeyAndOrderFront(nil); p.makeFirstResponder(v); v.follow() }
        }
        NSCursor.crosshair.set()
    }
    private func finish(_ r: Pick?) {
        guard Overlay.current === self else { return }
        Overlay.current = nil; panels.forEach { $0.orderOut(nil); $0.close() }; panels = []; NSCursor.arrow.set(); done(r)
    }
}

final class OverlayView: NSView {
    let screen: NSScreen, shot: Shot, windows: [OpenWindow], help: String, finish: (Pick?) -> Void
    private var from: NSPoint?, sel: NSRect?, fit: Format.Fit?, rollAt = 0.0, rollTimer: Timer?, option = false, optionReady = !NSEvent.modifierFlags.contains(.option), over: OpenWindow?, mouse = NSPoint(x: -1, y: -1), helpShown = true

    init(frame: NSRect, screen: NSScreen, shot: Shot, windows: [OpenWindow], help: String, finish: @escaping (Pick?) -> Void) {
        self.screen = screen; self.shot = shot; self.windows = windows; self.help = help; self.finish = finish
        super.init(frame: frame); setAccessibilityLabel("snppr Auswahl")
    }
    required init?(coder: NSCoder) { fatalError() }
    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .crosshair) }
    override func updateTrackingAreas() {
        trackingAreas.forEach(removeTrackingArea)
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.mouseMoved, .mouseEnteredAndExited, .activeAlways], owner: self)); super.updateTrackingAreas()
    }

    /// Rechteck eines Fensters auf diesem Bildschirm.
    private func local(_ w: OpenWindow) -> NSRect { w.frame.offsetBy(dx: -screen.top.minX, dy: -screen.top.minY) }
    func follow() {
        let g = NSEvent.mouseLocation, p = NSPoint(x: g.x - screen.frame.minX, y: screen.frame.maxY - g.y)
        update(bounds.contains(p) ? p : NSPoint(x: -1, y: -1))
    }
    private func update(_ p: NSPoint) { mouse = p; over = bounds.contains(p) ? windows.first { local($0).contains(p) } : nil; needsDisplay = true }
    private func at(_ e: NSEvent) -> NSPoint { let p = convert(e.locationInWindow, from: nil); return NSPoint(x: min(max(0, p.x), bounds.width), y: min(max(0, p.y), bounds.height)) }

    override func mouseMoved(with e: NSEvent) {
        if window?.isKeyWindow == false { window?.makeKey(); window?.makeFirstResponder(self) }
        NSCursor.crosshair.set(); update(at(e))
    }
    override func mouseExited(with e: NSEvent) { if from == nil { update(NSPoint(x: -1, y: -1)) } }
    override func mouseDown(with e: NSEvent) { from = at(e); sel = nil; helpShown = false; update(from!) }
    override func mouseDragged(with e: NSEvent) {
        guard from != nil else { return }; mouse = at(e); aim(e.modifierFlags)
    }
    /// Rahmen neu berechnen. Die Wahltaste kann auch zum Kürzel gehören, das die Auswahl geöffnet hat; sie zählt erst nach neuem Drücken.
    private func aim(_ m: NSEvent.ModifierFlags) {
        if !m.contains(.option) { optionReady = true }
        option = optionReady && m.intersection([.option, .shift, .control, .command]) == .option
        guard var f = from else { return }; let p = mouse, w = abs(p.x - f.x), h = abs(p.y - f.y)
        guard sel != nil || max(w, h) > 4 else { return }
        fit = nil; sel = NSRect(x: min(f.x, p.x), y: min(f.y, p.y), width: w, height: h)
        if option {
            f = NSPoint(x: f.x.rounded(), y: f.y.rounded())
            let room = CGSize(width: p.x < f.x ? f.x : bounds.width - f.x, height: p.y < f.y ? f.y : bounds.height - f.y)
            if let t = Format.fit(CGSize(width: abs(p.x - f.x), height: abs(p.y - f.y)), room: room, scale: Double(shot.scale)) {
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
        guard from != nil else { return }; if sel != nil { mouse = at(e); aim(e.modifierFlags) }; from = nil
        if let s = sel {
            let r = (fit == nil ? s.integral : s).intersection(bounds); sel = nil; fit = nil; roll()     // eingerastet: Maße schon genau in Bildpunkten
            if r.width >= 4 && r.height >= 4 { finish(.rect(screen, r, shot)) } else { helpShown = true; needsDisplay = true }
        } else if let w = over { finish(.window(w, screen, shot)) } else { helpShown = true; needsDisplay = true }
    }
    override func rightMouseDown(with e: NSEvent) { finish(nil) }
    override func keyDown(with e: NSEvent) {
        switch Int(e.keyCode) {
        case kVK_Escape: if from != nil { from = nil; sel = nil; fit = nil; roll(); helpShown = true; needsDisplay = true } else { finish(nil) }
        case kVK_Return, kVK_ANSI_KeypadEnter: finish(.screen(screen, shot))
        default: break
        }
    }

    override func draw(_ dirtyRect: NSRect) {
        let hole = sel ?? (from == nil ? over.map { local($0).intersection(bounds) } : nil)
        let dim = NSBezierPath(rect: bounds); if let h = hole { dim.appendRect(h) }; dim.windingRule = .evenOdd
        NSColor(white: 0, alpha: 0.42).setFill(); dim.fill()
        if let h = hole {
            (fit == nil ? Theme.amber : Theme.petrol).setStroke(); let p = NSBezierPath(rect: h.insetBy(dx: -1, dy: -1)); p.lineWidth = 2; p.stroke()
            let s = fit?.label ?? "\(Int((h.width * shot.scale).rounded())) × \(Int((h.height * shot.scale).rounded()))"
            tag(s, NSPoint(x: h.minX, y: h.minY > 34 ? h.minY - 30 : h.minY + 8), 12)
        }
        if sel == nil && from == nil && mouse.x >= 0 {
            NSColor(white: 1, alpha: 0.35).setFill(); NSRect(x: mouse.x, y: 0, width: 1, height: bounds.height).fill(); NSRect(x: 0, y: mouse.y, width: bounds.width, height: 1).fill()
        }
        if let f = fit, from != nil { drawRoll(f) }
        if helpShown && mouse.x >= 0 {
            let w = size(help, 13).width + 24, low = mouse.y < 120
            tag(help, NSPoint(x: (bounds.width - w) / 2, y: low ? bounds.height - 90 : 46), 13)
        }
    }
    private func size(_ s: String, _ px: CGFloat) -> NSSize { (s as NSString).size(withAttributes: [.font: NSFont.systemFont(ofSize: px, weight: .medium)]) }
    private func tag(_ s: String, _ at: NSPoint, _ px: CGFloat) {
        let z = size(s, px), r = NSRect(x: max(4, min(at.x, bounds.width - z.width - 28)), y: at.y, width: z.width + 24, height: z.height + 10)
        NSColor(hex: 0x1D2B2D, alpha: 0.94).setFill(); NSBezierPath(roundedRect: r, xRadius: 7, yRadius: 7).fill()
        (s as NSString).draw(at: NSPoint(x: r.minX + 12, y: r.minY + 5), withAttributes: [.font: NSFont.systemFont(ofSize: px, weight: .medium), .foregroundColor: Theme.cream])
    }
}
