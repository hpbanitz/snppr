import Cocoa

/// Fläche, aus der sich Dateien in Ordner, Chats und Webformulare ziehen lassen, immer als Kopie.
class DragView: FlippedView, NSDraggingSource {
    var files: () -> [URL] = { [] }, picture: () -> NSImage? = { nil }
    var click: ((NSEvent) -> Void)?
    private var down: NSEvent?, dragged = false
    func draggingSession(_ session: NSDraggingSession, sourceOperationMaskFor context: NSDraggingContext) -> NSDragOperation { .copy }
    func ignoreModifierKeys(for session: NSDraggingSession) -> Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override var mouseDownCanMoveWindow: Bool { false }
    override func mouseDown(with e: NSEvent) { down = e; dragged = false }
    override func mouseDragged(with e: NSEvent) {
        guard let d = down, !dragged, hypot(e.locationInWindow.x - d.locationInWindow.x, e.locationInWindow.y - d.locationInWindow.y) > 4 else { return }
        dragged = true; let l = files(); if l.isEmpty { return }
        let p = convert(d.locationInWindow, from: nil), img = picture() ?? NSImage(size: NSSize(width: 48, height: 48)), k = min(1, 140 / max(1, max(img.size.width, img.size.height)))
        let items = l.enumerated().map { (i, u) -> NSDraggingItem in
            let it = NSDraggingItem(pasteboardWriter: u as NSURL), o = CGFloat(i * 8)
            it.setDraggingFrame(NSRect(x: p.x - 30 + o, y: p.y - 30 + o, width: img.size.width * k, height: img.size.height * k), contents: i == 0 ? img : NSWorkspace.shared.icon(forFile: u.path)); return it
        }
        beginDraggingSession(with: items, event: d, source: self)
    }
    override func mouseUp(with e: NSEvent) { if down != nil && !dragged { click?(e) }; down = nil }
}
