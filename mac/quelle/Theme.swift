import Cocoa

extension NSColor {
    convenience init(hex: Int, alpha: CGFloat = 1) {
        self.init(srgbRed: CGFloat(hex >> 16 & 255) / 255, green: CGFloat(hex >> 8 & 255) / 255, blue: CGFloat(hex & 255) / 255, alpha: alpha)
    }
}

/// Dieselben Farben wie in der Windows-App und der Browsererweiterung.
enum Theme {
    static let petrol = NSColor(hex: 0x0B7F86), petrolDark = NSColor(hex: 0x075E64), cream = NSColor(hex: 0xFFF3DC), amber = NSColor(hex: 0xFFB52E)
    static let back = NSColor(hex: 0xFBF9F4), card = NSColor.white, line = NSColor(hex: 0xE4DFD3), text = NSColor(hex: 0x1D2B2D)
    static let muted = NSColor(hex: 0x5F6E70), hover = NSColor(hex: 0xE6F2F2), red = NSColor(hex: 0xD63B2F)
    static let website = URL(string: "https://snppr.de")!
    static let version = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "?"

    static func symbol(_ name: String, _ size: CGFloat, _ weight: NSFont.Weight = .medium) -> NSImage? {
        NSImage(systemSymbolName: name, accessibilityDescription: nil)?.withSymbolConfiguration(.init(pointSize: size, weight: weight))
    }
    static func tinted(_ image: NSImage, _ color: NSColor) -> NSImage {
        NSImage(size: image.size, flipped: false) { r in
            image.draw(in: r); color.set(); r.fill(using: .sourceAtop); return true
        }
    }
    static func label(_ s: String, _ size: CGFloat = 13, _ weight: NSFont.Weight = .regular, _ color: NSColor = Theme.text) -> NSTextField {
        let l = NSTextField(labelWithString: s); l.font = .systemFont(ofSize: size, weight: weight); l.textColor = color; return l
    }
    static func wrapping(_ s: String, _ size: CGFloat = 12, _ color: NSColor = Theme.muted) -> NSTextField {
        let l = NSTextField(wrappingLabelWithString: s); l.font = .systemFont(ofSize: size); l.textColor = color; l.isSelectable = false; return l
    }
}

class FlippedView: NSView { override var isFlipped: Bool { true } }

/// Fläche mit Farbe und wahlweise Rand.
class ColorView: FlippedView {
    var color: NSColor { didSet { needsDisplay = true } }
    var border: NSColor?, radius: CGFloat = 0
    init(_ c: NSColor, border: NSColor? = nil, radius: CGFloat = 0) { color = c; self.border = border; self.radius = radius; super.init(frame: .zero) }
    required init?(coder: NSCoder) { fatalError() }
    override func draw(_ dirtyRect: NSRect) {
        color.set()
        if radius == 0 && border == nil { bounds.fill(); return }
        let p = NSBezierPath(roundedRect: bounds.insetBy(dx: 0.5, dy: 0.5), xRadius: radius, yRadius: radius); p.fill()
        if let b = border { b.setStroke(); p.stroke() }
    }
}

/// Knopf im snppr-Stil.
final class Button: NSButton {
    enum Look { case normal, primary, tool, plain, tile, link, dark }
    var look: Look = .normal { didSet { needsDisplay = true } }
    var on = false { didSet { if on != oldValue { needsDisplay = true; setAccessibilityValue(on ? "an" : "aus") } } }
    /// Kleiner Pfeil: öffnet ein Menü. `list`: Zeile in einem Menü. `side`: Zeichnung links neben dem Titel.
    var menuMark = false, list = false, side: ((NSRect) -> Void)?
    var badge = "", sub = "", badgeWarn = false
    var symbolName = "" { didSet { needsDisplay = true } }
    var paint: ((NSRect, NSColor) -> Void)?
    var run: (() -> Void)?, hover: ((Bool) -> Void)?
    private var over = false

    convenience init(_ title: String, _ symbol: String = "", _ look: Look = .normal, width: CGFloat? = nil, height: CGFloat? = nil, help: String? = nil, run: (() -> Void)? = nil) {
        self.init(frame: .zero)
        self.title = title; symbolName = symbol; self.look = look; self.run = run; toolTip = help
        isBordered = false; setButtonType(.momentaryChange); target = self; action = #selector(fire); focusRingType = .default
        setAccessibilityLabel(title.isEmpty ? help : title)
        translatesAutoresizingMaskIntoConstraints = false
        var w = width ?? 0
        if width == nil {
            let t = (title as NSString).size(withAttributes: [.font: NSFont.systemFont(ofSize: 13, weight: .medium)]).width
            w = ceil(t) + (symbol.isEmpty ? 0 : 22) + (look == .link ? 6 : 26)
        }
        widthAnchor.constraint(equalToConstant: w).isActive = true
        heightAnchor.constraint(equalToConstant: height ?? 32).isActive = true
    }
    @objc private func fire() { run?() }
    override var acceptsFirstResponder: Bool { false }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func updateTrackingAreas() {
        trackingAreas.forEach(removeTrackingArea)
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .activeAlways], owner: self)); super.updateTrackingAreas()
    }
    override func mouseEntered(with event: NSEvent) { over = true; needsDisplay = true; hover?(true) }
    override func mouseExited(with event: NSEvent) { over = false; needsDisplay = true; hover?(false) }
    override func resetCursorRects() { if look == .link { addCursorRect(bounds, cursor: .pointingHand) } }

    override func draw(_ dirtyRect: NSRect) {
        let down = isHighlighted, r = bounds.insetBy(dx: 0.5, dy: 0.5)
        var fg = isEnabled ? Theme.text : NSColor(hex: 0xB9C2C3)
        func fill(_ c: NSColor?, _ line: NSColor?, _ rad: CGFloat) {
            let p = NSBezierPath(roundedRect: r, xRadius: rad, yRadius: rad)
            if let c = c { c.setFill(); p.fill() }
            if let l = line { l.setStroke(); p.stroke() }
        }
        switch look {
        case .normal: fill(on ? Theme.hover : down ? Theme.hover : over && isEnabled ? NSColor(hex: 0xF1F6F6) : Theme.card, on ? Theme.petrol : Theme.line, 7); if on { fg = Theme.petrolDark }
        case .primary: fill(!isEnabled ? NSColor(hex: 0x9CC3C5) : down ? Theme.petrolDark : over ? NSColor(hex: 0x096F75) : Theme.petrol, nil, 7); fg = .white
        case .tool: if on || over && isEnabled { fill(on ? NSColor(hex: 0xD6ECEC) : NSColor(hex: 0xF1F6F6), nil, 7) }; if on { fg = Theme.petrolDark }
        case .tile: fill(down || over ? Theme.hover : Theme.card, over ? Theme.petrol : Theme.line, 10)
        case .link: fg = Theme.petrol
        case .dark: fg = NSColor(white: 1, alpha: isEnabled ? 1 : 0.4); if on || over && isEnabled { fill(on ? Theme.petrol : NSColor(white: 1, alpha: 0.16), nil, 6) }
        case .plain: break
        }
        if look == .tile { drawTile(); return }
        if menuMark {
            let m = NSBezierPath(), x = bounds.width - 11, y = title.isEmpty || side != nil ? bounds.midY : 17; m.move(to: NSPoint(x: x - 3, y: y - 1.5)); m.line(to: NSPoint(x: x, y: y + 1.5)); m.line(to: NSPoint(x: x + 3, y: y - 1.5)); m.lineWidth = 1.4; fg.setStroke(); m.stroke()
        }
        if let s = side { s(NSRect(x: 2, y: 0, width: 40, height: bounds.height)); text(title, .systemFont(ofSize: 13), fg, NSRect(x: 42, y: (bounds.height - 16) / 2, width: bounds.width - 58, height: 16), center: false); return }
        if list { icon(in: NSRect(x: 9, y: (bounds.height - 18) / 2, width: 18, height: 18), 14, fg); text(title, .systemFont(ofSize: 13), fg, NSRect(x: 36, y: (bounds.height - 16) / 2, width: bounds.width - 40, height: 16), center: false); return }
        if look == .tool && !title.isEmpty && (!symbolName.isEmpty || paint != nil) {
            icon(in: NSRect(x: (bounds.width - 20) / 2, y: 7, width: 20, height: 20), 16, fg)
            text(title, NSFont.systemFont(ofSize: 11, weight: on ? .semibold : .regular), fg, NSRect(x: 0, y: 30, width: bounds.width, height: 15)); return
        }
        if let p = paint { p(bounds, fg); return }
        let font = NSFont.systemFont(ofSize: 13, weight: look == .tool ? .regular : .medium)
        let tw = title.isEmpty ? 0 : ceil((title as NSString).size(withAttributes: [.font: font]).width), iw: CGFloat = symbolName.isEmpty ? 0 : 16, gap: CGFloat = tw > 0 && iw > 0 ? 6 : 0
        var x = (bounds.width - tw - iw - gap) / 2
        if iw > 0 { icon(in: NSRect(x: x, y: (bounds.height - 16) / 2, width: 16, height: 16), 13, fg); x += iw + gap }
        if tw > 0 { text(title, font, fg, NSRect(x: x, y: (bounds.height - 16) / 2, width: tw + 1, height: 16), center: false) }
    }
    private func icon(in r: NSRect, _ size: CGFloat, _ c: NSColor) {
        if let p = paint { p(r, c); return }
        guard let i = Theme.symbol(symbolName, size) else { return }
        let k = min(1, r.width * 1.25 / i.size.width), s = NSSize(width: i.size.width * k, height: i.size.height * k)
        Theme.tinted(i, c).draw(in: NSRect(x: r.midX - s.width / 2, y: r.midY - s.height / 2, width: s.width, height: s.height), from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
    }
    private func text(_ s: String, _ f: NSFont, _ c: NSColor, _ r: NSRect, center: Bool = true) {
        let p = NSMutableParagraphStyle(); p.alignment = center ? .center : .left; p.lineBreakMode = .byTruncatingTail
        (s as NSString).draw(in: r, withAttributes: [.font: f, .foregroundColor: c, .paragraphStyle: p])
    }
    private func drawTile() {
        icon(in: NSRect(x: 14, y: (bounds.height - 24) / 2, width: 24, height: 24), 18, Theme.petrol)
        let f = NSFont.systemFont(ofSize: 11, weight: .medium), bw = badge.isEmpty ? 0 : ceil((badge as NSString).size(withAttributes: [.font: f]).width) + 14
        text(title, .systemFont(ofSize: 14, weight: .semibold), Theme.text, NSRect(x: 52, y: 9, width: bounds.width - 66 - bw, height: 18), center: false)
        text(sub, .systemFont(ofSize: 12), Theme.muted, NSRect(x: 52, y: 28, width: bounds.width - 66 - bw, height: 16), center: false)
        if bw > 0 {
            let b = NSRect(x: bounds.width - bw - 12, y: (bounds.height - 20) / 2, width: bw, height: 20)
            (badgeWarn ? Theme.cream : Theme.back).setFill(); let p = NSBezierPath(roundedRect: b, xRadius: 5, yRadius: 5); p.fill(); Theme.line.setStroke(); p.stroke()
            text(badge, f, badgeWarn ? Theme.red : Theme.muted, NSRect(x: b.minX, y: b.minY + 3, width: bw, height: 14))
        }
    }
    override var isFlipped: Bool { true }
}

/// Fenster, das sich beim Schließen nicht selbst freigibt und die App im Dock zeigt, solange es offen ist.
class Window: NSWindow, NSWindowDelegate {
    static var open: [Window] = []
    var closed: (() -> Void)?
    init(_ title: String, _ size: NSSize, resizable: Bool = false) {
        super.init(contentRect: NSRect(origin: .zero, size: size), styleMask: resizable ? [.titled, .closable, .miniaturizable, .resizable] : [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
        self.title = title; isReleasedWhenClosed = false; delegate = self; backgroundColor = Theme.back
        appearance = NSAppearance(named: .aqua); tabbingMode = .disallowed; collectionBehavior = [.moveToActiveSpace]
    }
    func present() {
        if !Window.open.contains(self) { Window.open.append(self) }
        Window.policy(); if isMiniaturized { deminiaturize(nil) }
        makeKeyAndOrderFront(nil); NSApp.activate(ignoringOtherApps: true)
    }
    func windowWillClose(_ notification: Notification) {
        closed?(); Window.open.removeAll { $0 === self }
        DispatchQueue.main.async { Window.policy() }
    }
    /// Mit offenen Fenstern eine normale App (Dock, Cmd+Tab), sonst nur das Symbol in der Menüleiste.
    static func policy() {
        let want: NSApplication.ActivationPolicy = open.isEmpty ? .accessory : .regular
        if NSApp.activationPolicy() != want { NSApp.setActivationPolicy(want) }
    }
}

func alert(_ title: String, _ text: String, _ buttons: [String] = ["OK"]) -> Int {
    let a = NSAlert(); a.messageText = title; a.informativeText = text; buttons.forEach { a.addButton(withTitle: $0) }
    NSApp.activate(ignoringOtherApps: true)
    return a.runModal().rawValue - NSApplication.ModalResponse.alertFirstButtonReturn.rawValue
}
