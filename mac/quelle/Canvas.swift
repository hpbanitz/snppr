import Cocoa
import Carbon.HIToolbox

/// Bildfläche mit Zoom und bearbeitbaren Objekten. Liegt in einem NSScrollView.
final class Canvas: NSView, NSTextViewDelegate {
    struct State { var img: CGImage, crop: CGRect, notes: [Note] }
    let original: CGImage, scale: CGFloat
    private(set) var now: State
    private var undoList: [State] = [], redoList: [State] = []
    private(set) var tool = Tool.none
    private(set) var zoom: CGFloat = 1          // Punkte je Bildpunkt
    private(set) var fitted = false
    private var sel: Int?, style: [Tool: Note] = [:]
    private enum Grip: Equatable { case none, draw, move, a, b, corner, vertex(Int) }
    private var grip = Grip.none, live: Note?, before: Note?, start = CGPoint.zero, corner = CGPoint.zero, moved = false, hitOnDown: Int?, lastVertex: Int?, liveBefore: State?, frameShape: Int?
    private var box: NSTextView?, boxNote: Note?, boxIndex: Int?
    private var cache: CGImage?, cacheZoom: CGFloat = 0
    /// Zuletzt benutzte Form und Fläche.
    private(set) var shape = Tool(rawValue: Settings.string("Form") ?? "").flatMap { Note.stroked.contains($0) ? $0 : nil } ?? .arrow
    private(set) var lastFill = Settings.string("Flaeche").flatMap { Int($0) } ?? 0
    var hint: ((String, String, NSRect)?) -> Void = { _ in }       // Erklärung zu einer Ecke unter der Maus
    var changed: (() -> Void)?      // Auswahl, Werkzeug, Zoom oder Inhalt
    var edited: (() -> Void)?       // Inhalt
    var escape: (() -> Bool)?       // schließt zuerst ein offenes Menü
    var copyImage: (() -> Void)?, save: (() -> Void)?

    init(_ shot: Shot, crop: CGRect?, notes old: [Note]) {
        let notes = old.map { $0.upgraded }
        original = shot.image; scale = shot.scale
        let all = CGRect(x: 0, y: 0, width: shot.image.width, height: shot.image.height)
        now = State(img: shot.image, crop: all, notes: notes)
        super.init(frame: .zero); zoom = 1 / scale        // Originalgröße: ein Bildpunkt je Punkt des Bildschirms, auch auf Retina
        if let c = crop?.intersection(all), c.width > 3, c.height > 3, c != all, let part = shot.image.cropping(to: c) {
            // Rückgängig führt zum ganzen Bild, die Objekte bleiben an ihrer Stelle.
            undoList = [State(img: shot.image, crop: all, notes: notes.map { $0.moved(c.minX, c.minY) })]; now = State(img: part, crop: c, notes: notes)
        }
        setAccessibilityElement(true); setAccessibilityRole(.image); setAccessibilityLabel("Bild")
    }
    required init?(coder: NSCoder) { fatalError() }
    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    var img: CGImage { now.img }
    var notes: [Note] { now.notes }
    var size: CGSize { CGSize(width: now.img.width, height: now.img.height) }
    var canUndo: Bool { !undoList.isEmpty || box != nil }
    var canRedo: Bool { !redoList.isEmpty }
    var isEdited: Bool { !now.notes.isEmpty || now.crop.width != CGFloat(original.width) || now.crop.height != CGFloat(original.height) }
    var selected: Note? { sel.map { now.notes[$0] } }
    /// Welche Art Objekt die Optionsleiste gerade betrifft.
    var context: Tool { boxNote?.kind ?? selected?.kind ?? tool }
    var current: Note { boxNote ?? selected ?? styleOf(tool == .none || tool == .crop ? shape : tool) }
    /// Der Knopf „Fläche“ zeichnet gerade Flächen statt Rahmen.
    var filling: Bool { tool == .frame && styleOf(.frame).fill != nil }
    func styleOf(_ t: Tool) -> Note { if let s = style[t] { return s }; let s = Styles.current(t, scale).with { $0.unit = scale }; style[t] = s; return s }

    private func push() { undoList.append(now); redoList = [] }
    private func fire(_ content: Bool) { needsDisplay = true; changed?(); if content { edited?() } }
    private func load(_ s: State) { let old = size; now = s; sel = nil; if old != size { cache = nil; relayout() }; fire(true) }
    @objc func undo(_ sender: Any?) { if box != nil { endText(false); return }; if let s = undoList.popLast() { redoList.append(now); load(s) } }
    @objc func redo(_ sender: Any?) { if box == nil, let s = redoList.popLast() { undoList.append(now); load(s) } }
    func set(_ t: Tool, fill: Int? = nil) {
        endText(true); let wasFilling = styleOf(.frame).fill != nil; tool = t; sel = nil
        if Note.stroked.contains(t) && fill == nil && shape != t { shape = t; Settings.set("Form", t.rawValue) }
        // „Rahmen“ beginnt immer ohne Fläche, „Fläche“ immer ohne Kontur.
        if t == .frame { var n = styleOf(.frame); n.fill = lastFill; Canvas.fill(&n, fill, scale); n.bare = fill != nil
            // Flächen beginnen eckig: Unter runden Ecken bliebe sonst etwas vom Inhalt stehen.
            if fill != nil { if !wasFilling { frameShape = n.shape }; n.shape = 0 } else if wasFilling, let q = frameShape { n.shape = q }
            if fill == nil { frameShape = nil }; style[.frame] = n; keep(fill)
        }
        window?.makeFirstResponder(self); window?.invalidateCursorRects(for: self); fire(false) }

    /// Ändert das Aussehen: am ausgewählten Objekt und als Vorgabe für die nächsten dieser Art.
    /// `live` gilt beim Ziehen eines Reglers: Erst `commit()` macht daraus einen Schritt für Rückgängig.
    func restyle(live: Bool = false, _ f: (inout Note) -> Void) {
        let t = context == .none || context == .crop ? shape : context
        let next = current.with(f); style[t] = styleOf(t).styled(next).with { $0.count = next.count; $0.symbol = next.symbol }; if style[t]!.bare != true { Styles.remember(style[t]!, scale) }
        if boxNote != nil { boxNote = next; dressBox(); fire(false) }
        else if let i = sel { if !live { push() } else if liveBefore == nil { liveBefore = now }; now.notes[i] = next; fire(!live) } else { fire(false) }
    }
    func commit() { if let s = liveBefore { liveBefore = nil; undoList.append(s); redoList = []; fire(true) } }
    private func keep(_ f: Int?) { if let f = f, f != lastFill { lastFill = f; Settings.set("Flaeche", "\(f)") } }
    /// Gilt auch als Vorgabe für andere Werkzeuge; die Auswahl selbst ändert `restyle`.
    private func share(_ tools: [Tool], _ f: (inout Note) -> Void) { for t in tools where t != context { style[t] = styleOf(t).with(f); Styles.remember(style[t]!, scale) } }
    private static let colored: [Tool] = [.arrow, .line, .pen, .frame, .text, .number, .symbol], lines: [Tool] = [.arrow, .line, .pen, .frame]

    func setColor(_ c: Int) { share(Canvas.colored) { $0.color = c }; let framed = context == .frame; restyle { $0.color = c; if framed { $0.bare = false } } }
    func setAlpha(_ v: CGFloat) {
        // Die Deckkraft des Textmarkers gilt nur für Striche.
        share(Note.stroked.contains(context) && current.rough == 4 ? Canvas.lines : Canvas.colored) { $0.alpha = v }; restyle(live: true) { $0.alpha = v }
    }
    func setRough(_ i: Int) {
        func f(_ n: inout Note) { if i == 4 { n.alpha = 0.4 } else if n.rough == 4 { n.alpha = 1 }; n.rough = i }
        share(Canvas.lines, f); if context == .none || context == .crop || Note.stroked.contains(context) { restyle(f) } else { fire(false) }
    }
    /// Eine der fünf Größen; `nil` nimmt dem Vieleck die Kontur.
    func setSize(_ i: Int?) {
        let t = context, k = scale
        guard let i = i else { if t == .frame { restyle { if $0.fill == nil { $0.fill = $0.color; $0.fillAlpha = 0.4 }; $0.bare = true } }; return }
        switch t {
        case .text: restyle { $0.fontSize = Styles.fonts[i] * k }
        case .number: restyle { $0.fontSize = Styles.numbers[i] * k }
        case .symbol: restyle { let q = $0.rect; $0 = $0.sized(Styles.symbols[i] * k, around: CGPoint(x: q.midX, y: q.midY)) }
        default: share(Canvas.lines) { $0.width = Styles.widths[i] * k }; restyle { $0.width = Styles.widths[i] * k; if t == .frame { $0.bare = false } }
        }
    }
    func isSize(_ i: Int?) -> Bool {
        let n = current, t = context; guard let i = i else { return t == .frame && n.bare == true }
        func same(_ a: CGFloat, _ l: [CGFloat]) -> Bool { abs(a - l[i] * scale) < 0.6 * scale }
        switch t {
        case .text: return same(n.fontSize, Styles.fonts)
        case .number: return same(n.fontSize, Styles.numbers)
        case .symbol: return same(selected == nil ? n.fontSize : n.rect.width, Styles.symbols)
        default: return same(n.width, Styles.widths) && !(t == .frame && n.bare == true)
        }
    }
    /// Regeln der Erweiterung: Schwarz deckt immer ganz, eine frisch gewählte Farbe hebt nur hervor.
    private static func fill(_ n: inout Note, _ f: Int?, _ k: CGFloat) {
        if let f = f {
            if f == 0 { n.fillAlpha = 1 } else if !Note.hides(f) && (n.fill == nil || n.fill == 0 || Note.hides(n.fill)) { n.fillAlpha = 0.4 }
            if n.grid == nil { n.grid = 20 * k }
        } else { n.bare = false }
        n.fill = f
    }
    /// Fläche des gewählten Vielecks; ohne eines beginnt eine neue Fläche ohne Kontur.
    func setFill(_ f: Int?) {
        if let f = f, selected?.kind != .frame { set(.frame, fill: f); return }
        if context != .frame { return }
        restyle { Canvas.fill(&$0, f, scale) }; keep(f)
    }
    func setFillLevel(_ v: CGFloat) { let k = scale; restyle(live: true) { if Note.hides($0.fill) { $0.grid = (12 + v * 32).rounded() * k } else { $0.fillAlpha = v } } }
    @objc func delete(_ sender: Any?) { if let i = sel { push(); now.notes.remove(at: i); sel = nil; fire(true) } }
    @objc func duplicate(_ sender: Any?) { if let s = selected { push(); now.notes.append(s.moved(14 * scale, 14 * scale)); sel = now.notes.count - 1; fire(true) } }
    @objc func copy(_ sender: Any?) { copyImage?() }
    @objc func saveDocument(_ sender: Any?) { save?() }
    private func nudge(_ dx: CGFloat, _ dy: CGFloat) { if let i = sel { push(); now.notes[i] = now.notes[i].moved(dx * scale, dy * scale); fire(true) } }

    // MARK: Anzeige

    private let pad: CGFloat = 16
    func relayout() {
        guard let clip = enclosingScrollView?.contentView else { return }; let room = clip.bounds.size
        if fitted { zoom = max(0.02, min(1 / scale, (room.width - 2 * pad) / size.width, (room.height - 2 * pad) / size.height)) }
        setFrameSize(NSSize(width: max(room.width, (size.width * zoom).rounded(.up) + 2 * pad), height: max(room.height, (size.height * zoom).rounded(.up) + 2 * pad)))
        if boxNote != nil { dressBox() }
        needsDisplay = true
    }
    /// 1 ist die Originalgröße.
    var factor: CGFloat { zoom * scale }
    /// Ändert die Größe der Ansicht so, dass die Stelle unter `at` (Fensterkoordinaten, sonst die Mitte) stehen bleibt.
    func setZoom(_ f: CGFloat, fit: Bool = false, at: NSPoint? = nil) {
        endText(true); fitted = fit; let clip = enclosingScrollView?.contentView
        let spot = at.map { convert($0, from: nil) } ?? CGPoint(x: visibleRect.midX, y: visibleRect.midY), o = origin, u = (spot.x - o.x) / zoom, v = (spot.y - o.y) / zoom
        if !fit { zoom = max(0.125, min(4, f)) / scale }
        relayout()
        if let clip = clip {
            let to = toView(CGPoint(x: u, y: v)), b = NSRect(x: clip.bounds.minX + to.x - spot.x, y: clip.bounds.minY + to.y - spot.y, width: clip.bounds.width, height: clip.bounds.height)
            clip.setBoundsOrigin(clip.constrainBoundsRect(b).origin); enclosingScrollView?.reflectScrolledClipView(clip)
        }
        fire(false)
    }
    /// Eine Stufe größer oder kleiner; hält auf dem Weg immer bei 100 %.
    func step(_ k: CGFloat) { let f = factor, n = f * k; setZoom((f - 1) * (n - 1) < 0 && abs(f - 1) > 0.001 ? 1 : n) }
    override func magnify(with e: NSEvent) { setZoom(factor * (1 + e.magnification), at: e.locationInWindow) }
    override func scrollWheel(with e: NSEvent) {
        if e.modifierFlags.contains(.command) { setZoom(factor * (e.scrollingDeltaY > 0 ? 1.1 : e.scrollingDeltaY < 0 ? 1 / 1.1 : 1), at: e.locationInWindow) } else { super.scrollWheel(with: e) }
    }
    private var origin: CGPoint { CGPoint(x: max(pad, (bounds.width - size.width * zoom) / 2).rounded(), y: max(pad, (bounds.height - size.height * zoom) / 2).rounded()) }
    private func toImage(_ p: CGPoint) -> CGPoint { let o = origin; return CGPoint(x: max(0, min(size.width, ((p.x - o.x) / zoom).rounded())), y: max(0, min(size.height, ((p.y - o.y) / zoom).rounded()))) }
    private func toView(_ p: CGPoint) -> CGPoint { let o = origin; return CGPoint(x: o.x + p.x * zoom, y: o.y + p.y * zoom) }

    /// Verkleinertes Bild in Bildschirmauflösung, damit das Zeichnen beim Ziehen flüssig bleibt.
    private func shown() -> CGImage {
        let z = zoom * (window?.backingScaleFactor ?? 1); if z >= 1 { return now.img }
        if let c = cache, cacheZoom == z { return c }
        let w = Int(size.width * z), h = Int(size.height * z)
        cache = ImageOut.draw(w, h) { c in c.interpolationQuality = .high; ImageOut.put(self.now.img, CGRect(x: 0, y: 0, width: w, height: h), c) }; cacheZoom = z
        return cache ?? now.img
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let c = NSGraphicsContext.current?.cgContext else { return }
        NSColor(hex: 0xECE8DE).setFill(); dirtyRect.fill()
        let o = origin, full = CGRect(x: o.x, y: o.y, width: size.width * zoom, height: size.height * zoom)
        c.saveGState(); c.clip(to: full); NSColor.white.setFill(); full.fill()
        c.interpolationQuality = zoom * (window?.backingScaleFactor ?? 1) > 2 ? .none : .high; ImageOut.put(shown(), full, c)
        c.translateBy(x: o.x, y: o.y); c.scaleBy(x: zoom, y: zoom)
        for (i, n) in now.notes.enumerated() where box == nil || i != boxIndex { n.paint(c, now.img) }
        if let l = live {
            if l.kind == .crop {
                c.addRect(CGRect(origin: .zero, size: size)); c.addRect(l.rect); c.setFillColor(NSColor(white: 0, alpha: 0.47).cgColor); c.fillPath(using: .evenOdd)
                c.setStrokeColor(Theme.amber.cgColor); c.setLineWidth(2 / zoom); c.stroke(l.rect)
            } else { l.paint(c, now.img) }
        }
        c.restoreGState()
        if let n = selected, box == nil {
            if !n.hasEnds && (n.kind != .frame || n.isEllipse) {
                let b = n.bounds, p = toView(b.origin), m: CGFloat = n.hasCorners || n.isEllipse ? 0 : 4
                let path = NSBezierPath(rect: NSRect(x: p.x - m, y: p.y - m, width: b.width * zoom + 2 * m, height: b.height * zoom + 2 * m)); path.setLineDash([4, 3], count: 2, phase: 0); Theme.petrol.setStroke(); path.stroke()
            }
            for (_, m) in middles(n) { let p = toView(m); Theme.petrol.setFill(); let d = NSBezierPath(ovalIn: NSRect(x: p.x - 4, y: p.y - 4, width: 8, height: 8)); d.fill(); NSColor.white.setStroke(); d.lineWidth = 1.2; d.stroke() }
            for h in n.kind == .frame ? n.corners : n.handles { let p = toView(h), d = NSBezierPath(ovalIn: NSRect(x: p.x - 4.5, y: p.y - 4.5, width: 9, height: 9)); NSColor.white.setFill(); d.fill(); d.lineWidth = 1.6; Theme.petrol.setStroke(); d.stroke() }
        }
    }

    // MARK: Maus und Tasten

    private func hitNote(_ p: CGPoint) -> Int? { now.notes.lastIndex { $0.hit(p, 7 / zoom) } }
    private func touches(_ p: CGPoint, _ v: CGPoint) -> Bool { let s = toView(p); return abs(s.x - v.x) <= 8 && abs(s.y - v.y) <= 8 }
    private func hitHandle(_ v: CGPoint) -> Int? { selected?.handles.firstIndex { touches($0, v) } }
    /// Mitten langer Seiten, dort entsteht eine neue Ecke; dazu die Nummer, die sie bekäme.
    private func middles(_ n: Note) -> [(Int, CGPoint)] {
        if n.kind != .frame || n.isEllipse { return [] }; let p = n.corners
        return p.indices.compactMap { i in let a = p[i], b = p[(i + 1) % p.count]; return hypot(a.x - b.x, a.y - b.y) * zoom < 36 ? nil : (i + 1, CGPoint(x: ((a.x + b.x) / 2).rounded(), y: ((a.y + b.y) / 2).rounded())) }
    }
    override func updateTrackingAreas() {
        trackingAreas.forEach(removeTrackingArea); addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseMoved, .mouseEnteredAndExited, .activeInKeyWindow, .inVisibleRect], owner: self)); super.updateTrackingAreas()
    }
    private var hinted: CGPoint?
    override func mouseExited(with event: NSEvent) { tell(nil, "", "") }
    override func mouseMoved(with e: NSEvent) {
        guard let n = selected, n.kind == .frame, box == nil else { tell(nil, "", ""); return }; let v = convert(e.locationInWindow, from: nil)
        if let c = n.corners.first(where: { touches($0, v) }) { tell(c, "Ecke", n.isEllipse ? "Ziehen ändert die Größe" : (Note.isBox(n.corners) ? "Ziehen verschiebt, mit Umschalt bleibt es ein Rechteck" : "Ziehen verschiebt") + (n.corners.count > 3 ? ", Doppelklick löscht" : "")) }
        else if let m = middles(n).first(where: { touches($0.1, v) }) { tell(m.1, "Neue Ecke", "Anklicken oder herausziehen") } else { tell(nil, "", "") }
    }
    private func tell(_ p: CGPoint?, _ name: String, _ text: String) {
        if p == hinted { return }; hinted = p
        hint(p.map { let s = toView($0); return (name, text, convert(NSRect(x: s.x - 6, y: s.y - 6, width: 12, height: 12), to: nil)) })
    }
    override func resetCursorRects() { addCursorRect(visibleRect, cursor: tool == .none ? .arrow : tool == .text ? .iBeam : .crosshair) }

    override func mouseDown(with e: NSEvent) {
        let v = convert(e.locationInWindow, from: nil), p = toImage(v)
        if box != nil { endText(true); return }
        window?.makeFirstResponder(self); tell(nil, "", ""); start = p; moved = false; before = selected
        let again = lastVertex; lastVertex = nil
        if let i = sel, let s = selected, s.kind == .frame {
            if let h = s.corners.firstIndex(where: { touches($0, v) }) {
                if e.clickCount == 2 && again == h && s.corners.count > 3 && !s.isEllipse { grip = .none; push(); now.notes[i] = s.with { var q = $0.corners; q.remove(at: h); $0.pts = q }; fire(true); return }
                lastVertex = h; grip = .vertex(h); return
            }
            if let (at, m) = middles(s).first(where: { touches($0.1, v) }) {
                // Die neue Ecke entsteht schon beim Klick; Herausziehen gehört zum selben Schritt.
                push(); moved = true; now.notes[i] = s.with { var q = $0.corners; q.insert(m, at: at); $0.pts = q }; before = now.notes[i]; grip = .vertex(at); fire(false); return
            }
        }
        if e.clickCount == 2, let i = hitNote(p), now.notes[i].kind == .text || now.notes[i].kind == .number { grip = .none; sel = i; beginText(now.notes[i], i); return }
        hitOnDown = hitNote(p)
        if let h = hitHandle(v), let s = selected {
            if s.hasEnds { grip = h == 0 ? .a : .b } else { corner = s.handles[(h + 2) % 4]; grip = .corner }
            return
        }
        // Das ausgewählte Objekt lässt sich immer greifen, andere ohne Werkzeug; Texte und Nummern auch mit ihrem eigenen Werkzeug.
        if let i = hitOnDown, tool == .none || i == sel || now.notes[i].kind == tool && (tool == .text || tool == .number) {
            if sel != i { sel = i; before = selected; fire(false) }
            grip = .move; return
        }
        if sel != nil { sel = nil; fire(false) }
        switch tool {
        case .none: return
        case .text: beginText(styleOf(.text).with { $0.a = p; $0.b = p; $0.text = "" }, nil)
        case .number:
            let s = styleOf(.number); push(); now.notes.append(s.with { $0.a = p; $0.b = p; $0.text = Styles.next(now.notes, s.count ?? "1") }); fire(true)
        default:
            live = tool == .crop ? Note(kind: tool, a: p, b: p) : styleOf(tool).with { $0.a = p; $0.b = p; $0.pts = tool == .pen ? [p] : tool == .frame ? Note.box(p, p) : nil }; grip = .draw
        }
    }
    override func mouseDragged(with e: NSEvent) {
        let p = toImage(convert(e.locationInWindow, from: nil))
        if grip == .none { return }
        if grip == .draw { 
            if let l = live {
                if l.kind == .frame { let q = e.modifierFlags.contains(.shift) ? straight(l, p) : p; live!.b = q; live!.pts = Note.box(l.a, q) }
                else if let q = l.pts?.last { if hypot(p.x - q.x, p.y - q.y) >= 2 * scale { live!.pts!.append(p); live!.b = p } }
                else { live!.b = l.kind == .symbol ? square(l.a, p) : e.modifierFlags.contains(.shift) ? straight(l, p) : p }
            }
            needsDisplay = true; return
        }
        guard let i = sel, let b = before else { return }
        if !moved { if (abs(p.x - start.x) + abs(p.y - start.y)) * zoom < 4 { return }; moved = true; push() }
        let shift = e.modifierFlags.contains(.shift)
        switch grip {
        case .move: now.notes[i] = b.moved(p.x - start.x, p.y - start.y)
        case .a: now.notes[i] = b.with { $0.a = shift ? straight(b.with { $0.a = b.b }, p) : p }
        case .b: now.notes[i] = b.with { $0.b = shift ? straight(b, p) : p }
        case .vertex(let h): now.notes[i] = b.corner(h, to: p, shift)
        case .corner: now.notes[i] = b.with { $0.a = corner; $0.b = b.kind == .symbol ? square(corner, p) : p }
        default: break
        }
        needsDisplay = true
    }
    /// Symbole bleiben quadratisch.
    private func square(_ a: CGPoint, _ p: CGPoint) -> CGPoint { let s = max(12, abs(p.x - a.x), abs(p.y - a.y)); return CGPoint(x: a.x + (p.x < a.x ? -s : s), y: a.y + (p.y < a.y ? -s : s)) }
    /// Umschalt: Pfeile und Linien waagerecht, senkrecht oder schräg, Rahmen quadratisch.
    private func straight(_ n: Note, _ p: CGPoint) -> CGPoint {
        var dx = p.x - n.a.x, dy = p.y - n.a.y
        if n.hasEnds { if abs(dx) > 2 * abs(dy) { dy = 0 } else if abs(dy) > 2 * abs(dx) { dx = 0 } }
        if dx != 0 && dy != 0 { let m = min(abs(dx), abs(dy)); dx = dx < 0 ? -m : m; dy = dy < 0 ? -m : m }
        return CGPoint(x: n.a.x + dx, y: n.a.y + dy)
    }
    override func mouseUp(with event: NSEvent) {
        let g = grip; grip = .none
        if g == .none { return }; if g != .draw { if moved { fire(true) }; return }
        guard var n = live else { return }; live = nil; let e = n.extent
        // Ein Klick, auch ein leicht verwackelter, setzt das Symbol in der gewählten Größe um die Stelle herum.
        if n.kind == .symbol && e.width < 16 * scale { n = n.sized(n.fontSize, around: n.a) }
        else if (e.width + e.height) * zoom < 6 { if let h = hitOnDown { sel = h }; fire(false); return }
        if n.kind == .crop {
            let r = n.rect.intersection(CGRect(origin: .zero, size: size)).integral
            guard r.width >= 4, r.height >= 4, let part = now.img.cropping(to: r) else { needsDisplay = true; return }
            push(); now = State(img: part, crop: r.offsetBy(dx: now.crop.minX, dy: now.crop.minY), notes: now.notes.map { $0.moved(-r.minX, -r.minY) }); tool = .none; cache = nil; relayout()
        } else { push(); now.notes.append(n); sel = now.notes.count - 1 }
        fire(true)
    }
    override func keyDown(with e: NSEvent) {
        let step: CGFloat = e.modifierFlags.contains(.shift) ? 10 : 1
        switch Int(e.keyCode) {
        case kVK_Delete, kVK_ForwardDelete: delete(nil)
        case kVK_Escape: tell(nil, "", ""); if escape?() == true { return }; if sel != nil { sel = nil; fire(false) } else { set(.none) }
        case kVK_Return, kVK_F2: if let i = sel, now.notes[i].kind == .text || now.notes[i].kind == .number { beginText(now.notes[i], i) }
        case kVK_LeftArrow: nudge(-step, 0)
        case kVK_RightArrow: nudge(step, 0)
        case kVK_UpArrow: nudge(0, -step)
        case kVK_DownArrow: nudge(0, step)
        default: super.keyDown(with: e)
        }
    }

    // MARK: Text

    final class Box: NSTextView {
        weak var canvas: Canvas?
        override func performKeyEquivalent(with e: NSEvent) -> Bool {
            if e.keyCode == kVK_Return && e.modifierFlags.contains(.command) { canvas?.endText(true); return true }
            return super.performKeyEquivalent(with: e)
        }
    }
    var typing: Bool { box != nil }
    private func beginText(_ n: Note, _ index: Int?) {
        endText(true); boxNote = n; boxIndex = index
        let t = Box(frame: .zero); t.canvas = self; t.isRichText = false; t.allowsUndo = true; t.delegate = self; t.string = n.text; t.textContainerInset = NSSize(width: 4, height: 4); t.wantsLayer = true; t.layer?.borderWidth = 1; t.layer?.borderColor = Theme.petrol.cgColor
        t.isAutomaticSpellingCorrectionEnabled = false; t.isAutomaticQuoteSubstitutionEnabled = false; t.isAutomaticDashSubstitutionEnabled = false; t.isAutomaticTextReplacementEnabled = false
        t.textContainer?.lineFragmentPadding = 0; t.textContainer?.widthTracksTextView = false; t.textContainer?.size = NSSize(width: 1e6, height: 1e6); t.isHorizontallyResizable = false; t.isVerticallyResizable = false; t.setAccessibilityLabel("Text")
        box = t; addSubview(t); dressBox(); window?.makeFirstResponder(t); t.selectAll(nil); fire(false)
    }
    private func dressBox() {
        guard let t = box, let n = boxNote else { return }
        t.font = n.makeFont(max(zoom, 9 / max(1, n.fontSize))); let c = n.ns, dark = Note.bright(n.color); t.textColor = c; t.insertionPointColor = c; t.backgroundColor = dark ? Theme.text : .white
        let o = toView(n.bounds.origin), s = ((t.string.isEmpty ? "M" : t.string) as NSString).size(withAttributes: [.font: t.font!]), lines = CGFloat(t.string.hasSuffix("\n") ? 1 : 0)
        t.frame = NSRect(x: o.x - 4, y: o.y - 4, width: max(60, s.width + s.height + 12), height: s.height + lines * t.font!.boundingRectForFont.height + 10)
    }
    func textDidChange(_ notification: Notification) { dressBox() }
    func textView(_ textView: NSTextView, doCommandBy s: Selector) -> Bool {
        if s == #selector(cancelOperation(_:)) { endText(false); return true }
        if s == #selector(insertNewline(_:)) && boxNote?.kind == .number { endText(true); return true }
        return false
    }
    func endText(_ keep: Bool) {
        guard let t = box, let n = boxNote else { return }
        let i = boxIndex; var s = t.string; while let l = s.last, l.isWhitespace { s.removeLast() }
        box = nil; boxNote = nil; boxIndex = nil; t.removeFromSuperview(); window?.makeFirstResponder(self)
        var change = false
        if keep && i == nil && !s.isEmpty { push(); now.notes.append(n.with { $0.text = s }); sel = now.notes.count - 1; change = true }
        else if keep, let i = i, now.notes[i] != n.with({ $0.text = s }) {
            push(); change = true; if s.isEmpty { now.notes.remove(at: i); sel = nil } else { now.notes[i] = n.with { $0.text = s }; sel = i }
        }
        fire(change)
    }

    /// Bild für die Texterkennung: ohne Pfeile und Rahmen, aber Verdecktes bleibt verdeckt.
    func readable() -> CGImage { endText(true); return ImageOut.render(now.img, now.notes.filter { $0.covers }.map { $0.with { $0.bare = true } }) }
    /// Fertiges Bild mit allen Objekten.
    func render() -> Shot { endText(true); return quiet() }
    /// Wie render(), ohne eine laufende Texteingabe abzuschließen.
    func quiet() -> Shot { Shot(image: ImageOut.render(now.img, now.notes), scale: scale) }
}
