import Cocoa
import AVFoundation

/// Fenster „Letzte Aufnahmen“: Bilder und Videos zum Öffnen und Herausziehen.
final class Shelf {
    let window = Window("snppr – Letzte Aufnahmen", NSSize(width: 760, height: 520), resizable: true)
    private let scroll = NSScrollView(), doc = FlippedView(), hint = Theme.label("", 12, .regular, Theme.muted)
    private var tiles: [Tile] = [], marked = Set<URL>()

    init() {
        window.minSize = NSSize(width: 420, height: 320); window.center()
        let root = NSView(); window.contentView = root; let foot = ColorView(Theme.back)
        scroll.documentView = doc; scroll.hasVerticalScroller = true; scroll.scrollerStyle = .overlay; scroll.backgroundColor = Theme.back; scroll.postsFrameChangedNotifications = true
        for v in [scroll, foot, hint] as [NSView] { v.translatesAutoresizingMaskIntoConstraints = false }; root.addSubview(scroll); root.addSubview(foot); foot.addSubview(hint)
        NSLayoutConstraint.activate([scroll.topAnchor.constraint(equalTo: root.topAnchor), scroll.leadingAnchor.constraint(equalTo: root.leadingAnchor), scroll.trailingAnchor.constraint(equalTo: root.trailingAnchor), foot.topAnchor.constraint(equalTo: scroll.bottomAnchor), foot.leadingAnchor.constraint(equalTo: root.leadingAnchor), foot.trailingAnchor.constraint(equalTo: root.trailingAnchor), foot.bottomAnchor.constraint(equalTo: root.bottomAnchor), foot.heightAnchor.constraint(equalToConstant: 32), hint.leadingAnchor.constraint(equalTo: foot.leadingAnchor, constant: 14), hint.centerYAnchor.constraint(equalTo: foot.centerYAnchor)])
        NotificationCenter.default.addObserver(forName: History.changed, object: nil, queue: .main) { [weak self] _ in if self?.window.isVisible == true { self?.reload() } }
        NotificationCenter.default.addObserver(forName: NSView.frameDidChangeNotification, object: scroll, queue: nil) { [weak self] _ in self?.layout() }
    }
    func show() { marked = []; reload(); window.present() }

    func reload() {
        let list = (History.files().map { ($0, false) } + History.videos(10).map { ($0, true) }).sorted { $0.0.lastPathComponent.compare($1.0.lastPathComponent, options: .numeric) == .orderedDescending }
        marked.formIntersection(list.map { $0.0 }); tiles.forEach { $0.removeFromSuperview() }
        tiles = list.map { u, v in
            let t = Tile(u, video: v); t.marked = marked.contains(u)
            t.files = { [weak self] in guard let me = self else { return [u] }; History.flush(); return me.marked.contains(u) ? me.tiles.map { $0.url }.filter(me.marked.contains) : [u] }
            t.picture = { [weak t] in t?.image }
            t.click = { [weak self] e in guard let me = self else { return }; if e.modifierFlags.contains(.command) { me.marked.formSymmetricDifference([u]); me.mark() } else if !me.marked.isEmpty { me.marked = []; me.mark() } else { me.open(u, v) } }
            t.items = { [weak self] in self?.menu(u, v) }
            doc.addSubview(t); return t
        }
        mark(); layout()
    }
    private func mark() {
        tiles.forEach { $0.marked = marked.contains($0.url) }
        hint.stringValue = tiles.isEmpty ? "Noch keine Aufnahmen." : marked.isEmpty ? "Festhalten und in Ordner, Chat oder Webformular ziehen. Klick öffnet, Cmd+Klick markiert mehrere." : "\(marked.count) markiert, werden zusammen gezogen."
    }
    private func layout() {
        let w = scroll.contentSize.width, g: CGFloat = 12, n = max(1, Int((w - g) / (180 + g))), tw = ((w - g) / CGFloat(n) - g).rounded(.down), th: CGFloat = 158
        for (i, t) in tiles.enumerated() { t.frame = NSRect(x: g + CGFloat(i % n) * (tw + g), y: g + CGFloat(i / n) * (th + g), width: tw, height: th) }
        doc.setFrameSize(NSSize(width: w, height: max(scroll.contentSize.height, g + CGFloat((tiles.count + n - 1) / n) * (th + g))))
    }
    private func open(_ u: URL, _ v: Bool) { if v { NSWorkspace.shared.open(u) } else { Preview.open(u) } }

    private func menu(_ u: URL, _ v: Bool) -> NSMenu {
        let m = NSMenu(), many = marked.contains(u) ? tiles.map { $0.url }.filter(marked.contains) : [u]
        m.addItem(MenuItem("Öffnen") { self.open(u, v) })
        if !v {
            m.addItem(MenuItem("Bild kopieren") { History.flush(); if let s = ImageOut.load(u) { Clip.image(s) } })
            m.addItem(MenuItem("Text kopieren") { History.flush(); if let s = ImageOut.load(u) { Ocr.copy(s.image) } })
        }
        m.addItem(MenuItem("Im Finder zeigen") { NSWorkspace.shared.activateFileViewerSelecting(many) }); m.addItem(.separator())
        m.addItem(MenuItem(many.count > 1 ? "\(many.count) löschen" : "Löschen") {
            let vids = many.filter { $0.pathExtension == "mp4" }; vids.forEach { try? FileManager.default.trashItem(at: $0, resultingItemURL: nil) }     // Videos in den Papierkorb
            History.delete(many.filter { $0.pathExtension == "png" }); if vids.count == many.count { self.reload() }
        }); return m
    }

    final class Tile: DragView {
        let url: URL, video: Bool; var image: NSImage?, items: (() -> NSMenu?)?
        var marked = false { didSet { needsDisplay = true } }
        private var over = false
        init(_ u: URL, video v: Bool) {
            url = u; video = v; super.init(frame: .zero); setAccessibilityElement(true); setAccessibilityRole(.button); setAccessibilityLabel(u.lastPathComponent)
            DispatchQueue.global(qos: .userInitiated).async {
                var i: NSImage?
                if v { let g = AVAssetImageGenerator(asset: AVURLAsset(url: u)); g.maximumSize = CGSize(width: 520, height: 340); g.appliesPreferredTrackTransform = true; if let c = try? g.copyCGImage(at: .zero, actualTime: nil) { i = NSImage(cgImage: c, size: .zero) } } else { i = History.thumbnail(u) }
                DispatchQueue.main.async { self.image = i; self.needsDisplay = true }
            }
        }
        required init?(coder: NSCoder) { fatalError() }
        override func menu(for event: NSEvent) -> NSMenu? { items?() }
        override func updateTrackingAreas() { trackingAreas.forEach(removeTrackingArea); addTrackingArea(NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .activeAlways], owner: self)); super.updateTrackingAreas() }
        override func mouseEntered(with event: NSEvent) { over = true; needsDisplay = true }
        override func mouseExited(with event: NSEvent) { over = false; needsDisplay = true }
        override func draw(_ dirtyRect: NSRect) {
            let p = NSBezierPath(roundedRect: bounds.insetBy(dx: 1, dy: 1), xRadius: 9, yRadius: 9); (marked ? Theme.hover : Theme.card).setFill(); p.fill(); (marked || over ? Theme.petrol : Theme.line).setStroke(); p.lineWidth = marked ? 2 : 1; p.stroke()
            let a = NSRect(x: 8, y: 8, width: bounds.width - 16, height: bounds.height - 40)
            if let i = image, i.size.width > 0 {
                let k = min(1, a.width / i.size.width, a.height / i.size.height), r = NSRect(x: a.midX - i.size.width * k / 2, y: a.midY - i.size.height * k / 2, width: i.size.width * k, height: i.size.height * k)
                i.draw(in: r, from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil); Theme.line.setStroke(); NSBezierPath(rect: r).stroke()
            }
            if video, let s = Theme.symbol("play.circle.fill", 30) { Theme.tinted(s, .white).draw(in: NSRect(x: a.midX - 17, y: a.midY - 17, width: 34, height: 34), from: .zero, operation: .sourceOver, fraction: 0.92, respectFlipped: true, hints: nil) }
            let f = DateFormatter(); f.locale = Locale(identifier: "de_DE"); f.dateFormat = "d. MMM, HH:mm:ss"
            ((video ? "Video  ·  " : "") + f.string(from: History.time(url)) as NSString).draw(at: NSPoint(x: 10, y: bounds.height - 25), withAttributes: [.font: NSFont.systemFont(ofSize: 11.5), .foregroundColor: Theme.muted])
        }
    }
}

final class MenuItem: NSMenuItem {
    private var run: () -> Void = {}
    convenience init(_ t: String, _ key: Hotkey? = nil, _ f: @escaping () -> Void) {
        self.init(title: t, action: #selector(go), keyEquivalent: ""); target = self; run = f
        if let k = key, k.code >= 0 { let n = Hotkey.name(k.code); if n.count == 1 { keyEquivalent = n.lowercased(); keyEquivalentModifierMask = k.mods } }
    }
    @objc private func go() { run() }
}
