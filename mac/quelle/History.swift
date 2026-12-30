import Cocoa

/// Die letzten Aufnahmen, nur lokal. Je Aufnahme: "snppr <Zeit>.png" ist das fertige Bild; wurde es bearbeitet,
/// liegen das Original (.urbild) und die Objekte (.notizen) daneben, damit alles änderbar bleibt.
enum History {
    static let keep = 30
    static let dir = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("snppr/verlauf")
    static let changed = Notification.Name("snppr.verlauf")
    /// Alle Schreibvorgänge nacheinander, damit sich Aufnahme und Bearbeitung nicht überholen.
    private static let queue = DispatchQueue(label: "snppr.verlauf", qos: .userInitiated)
    private static var given = Set<String>()
    private static let stamp: DateFormatter = { let f = DateFormatter(); f.locale = Locale(identifier: "en_US_POSIX"); f.dateFormat = "yyyy-MM-dd HH.mm.ss"; return f }()
    private static let fm = FileManager.default

    private static func post(_ f: @escaping () throws -> Void) {
        queue.async {
            autoreleasepool { do { try f() } catch { NSLog("snppr Verlauf: %@", "\(error)") } }
            DispatchQueue.main.async { NotificationCenter.default.post(name: changed, object: nil) }
        }
    }
    static func flush() { queue.sync {} }
    static func name(_ d: Date) -> String { stamp.string(from: d) }
    private static func side(_ e: URL, _ ext: String) -> URL { e.deletingPathExtension().appendingPathExtension(ext) }
    static func time(_ e: URL) -> Date { stamp.date(from: String(e.lastPathComponent.dropFirst(6).prefix(19))) ?? Date() }

    static func files() -> [URL] {
        ((try? fm.contentsOfDirectory(at: dir, includingPropertiesForKeys: nil)) ?? []).filter { $0.pathExtension == "png" }.sorted { $0.lastPathComponent.compare($1.lastPathComponent, options: .numeric) == .orderedDescending }
    }
    static func videos(_ n: Int) -> [URL] {
        let k: Set<URLResourceKey> = [.contentModificationDateKey]
        let l = ((try? fm.contentsOfDirectory(at: Settings.videoFolder, includingPropertiesForKeys: Array(k))) ?? []).filter { $0.pathExtension == "mp4" && $0.lastPathComponent.hasPrefix("snppr") }
        return Array(l.map { ($0, (try? $0.resourceValues(forKeys: k))?.contentModificationDate ?? .distantPast) }.sorted { $0.1 > $1.1 }.prefix(n).map { $0.0 })
    }

    static func add(_ s: Shot) -> URL {
        let base = "snppr " + name(Date()); var n = base, i = 2
        while given.contains(n) || fm.fileExists(atPath: dir.appendingPathComponent(n + ".png").path) { n = "\(base) (\(i))"; i += 1 }
        given.insert(n); let e = dir.appendingPathComponent(n + ".png")
        post {
            try fm.createDirectory(at: dir, withIntermediateDirectories: true); try ImageOut.write(s, e, .png); try thumb(s.image, e)
            for old in files().dropFirst(keep) { remove(old) }
        }
        return e
    }
    private struct Side: Codable { var crop: CGRect; var notes: [Note] }
    static func update(_ e: URL, _ s: Shot, crop: CGRect, notes: [Note]) {
        post {
            guard fm.fileExists(atPath: e.path) else { return }      // inzwischen gelöscht
            if !fm.fileExists(atPath: side(e, "urbild").path) { try fm.copyItem(at: e, to: side(e, "urbild")) }
            try JSONEncoder().encode(Side(crop: crop, notes: notes)).write(to: side(e, "notizen"), options: .atomic)
            try ImageOut.write(s, e, .png); try thumb(s.image, e)
        }
    }
    /// Alle Bearbeitungen wurden rückgängig gemacht.
    static func revert(_ e: URL) {
        post {
            let o = side(e, "urbild"); guard fm.fileExists(atPath: e.path), let s = ImageOut.load(o) else { return }
            try Data(contentsOf: o).write(to: e, options: .atomic); try fm.removeItem(at: o); try? fm.removeItem(at: side(e, "notizen")); try thumb(s.image, e)
        }
    }
    /// Lädt das unbearbeitete Bild samt Ausschnitt und Objekten.
    static func open(_ e: URL) -> (Shot, CGRect?, [Note])? {
        flush()
        if let s = ImageOut.load(side(e, "urbild")), let d = try? Data(contentsOf: side(e, "notizen")), let n = try? JSONDecoder().decode(Side.self, from: d) { return (s, n.crop, n.notes) }
        return ImageOut.load(e).map { ($0, nil, []) }
    }
    private static func remove(_ e: URL) { for x in ["png", "urbild", "notizen", "vorschau"] { try? fm.removeItem(at: side(e, x)) } }
    static func delete(_ l: [URL]) { post { l.forEach(remove) } }

    private static func thumb(_ i: CGImage, _ e: URL) throws {
        let k = min(1, 520 / CGFloat(i.width), 340 / CGFloat(i.height)), w = max(1, Int(CGFloat(i.width) * k)), h = max(1, Int(CGFloat(i.height) * k))
        let t = ImageOut.draw(w, h) { c in c.interpolationQuality = .high; ImageOut.put(i, CGRect(x: 0, y: 0, width: w, height: h), c) }
        if let t = t, let d = ImageOut.data(t, .png, scale: 1) { try d.write(to: side(e, "vorschau"), options: .atomic) }
    }
    static func thumbnail(_ e: URL) -> NSImage? { (try? Data(contentsOf: side(e, "vorschau"))).flatMap { NSImage(data: $0) } ?? NSImage(contentsOf: e) }
}
