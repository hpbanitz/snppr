// Fährt die fertige App mit echten Tasten- und Mausereignissen. Aufruf: snppr-tests <snppr.app> <Ergebnisordner>
import Cocoa
import AVFoundation
import ApplicationServices

let appPath = CommandLine.arguments[1], out = URL(fileURLWithPath: CommandLine.arguments[2]); var bad = 0
func log(_ s: String) { print(s); fflush(stdout) }
func check(_ ok: Bool, _ s: String) { log((ok ? "OK      " : "FEHLER  ") + s); if !ok { bad += 1 } }
func nap(_ s: Double) { Thread.sleep(forTimeInterval: s) }
@discardableResult func wait(_ s: Double, _ f: () -> Bool) -> Bool { let e = Date().addingTimeInterval(s); while Date() < e { if f() { return true }; nap(0.05) }; return f() }
func shot(_ n: String) { let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture"); p.arguments = ["-x", "-t", "jpg", out.appendingPathComponent(n + ".jpg").path]; try? p.run(); p.waitUntilExit() }

// ---------- Testfenster ----------
let bits = 24, cell = 14.0
var clock0 = Date()
func ms() -> Int { Int(Date().timeIntervalSince(clock0) * 1000) }
final class Pattern: NSView {       // Uhrzeit in Millisekunden als helle und dunkle Felder
    override func draw(_ r: NSRect) { let t = ms(); for i in 0..<bits { (t >> i & 1 == 1 ? NSColor.white : .black).setFill(); NSRect(x: Double(i) * cell, y: 0, width: cell, height: bounds.height).fill() } }
}
final class TextView: NSView {
    override var isFlipped: Bool { true }
    override func draw(_ r: NSRect) {
        NSColor.white.setFill(); bounds.fill(); let a: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 17), .foregroundColor: NSColor.black]
        for (i, s) in ["Grüße aus Köln, Straße 12", "Rechnung vom 29.12.2026", "Summe 1.234,56 €"].enumerated() { (s as NSString).draw(at: NSPoint(x: 14, y: 12 + i * 32), withAttributes: a) }
    }
}
final class Drop: NSView {
    static var got: [String] = []
    override init(frame: NSRect) { super.init(frame: frame); registerForDraggedTypes([.fileURL]) }
    required init?(coder: NSCoder) { fatalError() }
    override func draw(_ r: NSRect) { NSColor.systemTeal.setFill(); bounds.fill() }
    override func draggingEntered(_ s: NSDraggingInfo) -> NSDragOperation { .copy }
    override func performDragOperation(_ s: NSDraggingInfo) -> Bool { Drop.got = (s.draggingPasteboard.readObjects(forClasses: [NSURL.self]) as? [URL] ?? []).map { $0.lastPathComponent }; return true }
}
func pref(_ k: String, _ v: CFPropertyList) { CFPreferencesSetAppValue(k as CFString, v, "de.snppr.mac" as CFString); CFPreferencesAppSynchronize("de.snppr.mac" as CFString) }
func hidpi() {
    let d = CGMainDisplayID(), l = CGDisplayCopyAllDisplayModes(d, [kCGDisplayShowDuplicateLowResolutionModes: true] as CFDictionary) as? [CGDisplayMode] ?? []
    log("Bildschirmmodi: " + l.map { "\($0.width)x\($0.height)/\($0.pixelWidth)" }.joined(separator: " "))
    if l.filter({ $0.width == 1920 }).first != nil && CGDisplayBounds(d).width < 1900 { CGDisplaySetDisplayMode(d, l.first { $0.width == 1920 }!, nil) }
    if CommandLine.arguments.contains("retina") { if let m = l.filter({ $0.pixelWidth == 2 * $0.width && $0.width >= 1200 }).max(by: { $0.width < $1.width }) { log("Umschalten auf \(m.width)x\(m.height)/\(m.pixelWidth): \(CGDisplaySetDisplayMode(d, m, nil).rawValue)") } else { log("Kein Retina-Modus vorhanden") } }
}
let win = NSWindow(contentRect: NSRect(x: 60, y: 180, width: 600, height: 420), styleMask: [.titled, .closable], backing: .buffered, defer: false)
let pattern = Pattern(frame: NSRect(x: 20, y: 20, width: Double(bits) * cell, height: 40)), drop = Drop(frame: NSRect(x: 440, y: 20, width: 120, height: 90)), block = NSView(frame: NSRect(x: 20, y: 80, width: 300, height: 140)), texts = TextView(frame: NSRect(x: 20, y: 250, width: 400, height: 120))
block.wantsLayer = true; block.layer?.backgroundColor = CGColor(srgbRed: 0.8, green: 0.2, blue: 0.1, alpha: 1)
/// Lage einer Ansicht in Aufnahmekoordinaten (Ursprung oben links)
func place(_ v: NSView) -> CGRect { DispatchQueue.main.sync { let r = win.convertToScreen(v.convert(v.bounds, to: nil)); return CGRect(x: r.minX, y: NSScreen.screens[0].frame.maxY - r.maxY, width: r.width, height: r.height) } }

// ---------- Eingaben ----------
let src = CGEventSource(stateID: .hidSystemState)
func key(_ k: Int, _ f: CGEventFlags = []) { for d in [true, false] { let e = CGEvent(keyboardEventSource: src, virtualKey: CGKeyCode(k), keyDown: d)!; e.flags = f; e.post(tap: .cghidEventTap); nap(0.03) } }
func type(_ s: String) { for c in s { var u = Array(String(c).utf16); for d in [true, false] { let e = CGEvent(keyboardEventSource: src, virtualKey: 0, keyDown: d)!; e.flags = []; e.keyboardSetUnicodeString(stringLength: u.count, unicodeString: &u); e.post(tap: .cghidEventTap); nap(0.02) } } }
/// Ziffern, x und w als echte Tasten; frei gesetzte Zeichen wie in type() gehen selten verloren.
func taps(_ s: String) { let k: [Character: Int] = ["0": 29, "1": 18, "2": 19, "3": 20, "4": 21, "5": 23, "6": 22, "7": 26, "8": 28, "9": 25, "x": 7, "w": 13]; for c in s { key(k[c]!); nap(0.03) } }
func mouse(_ t: CGEventType, _ p: CGPoint, clicks: Int64 = 1) { let e = CGEvent(mouseEventSource: src, mouseType: t, mouseCursorPosition: p, mouseButton: .left)!; e.flags = []; e.setIntegerValueField(.mouseEventClickState, value: clicks); e.post(tap: .cghidEventTap); nap(0.03) }
func click(_ p: CGPoint) { mouse(.mouseMoved, p); nap(0.1); mouse(.leftMouseDown, p); mouse(.leftMouseUp, p); nap(0.15) }
func drag(_ a: CGPoint, _ b: CGPoint, hold: String? = nil) { mouse(.mouseMoved, a); nap(0.15); mouse(.leftMouseDown, a); for i in 1...(hold == nil ? 10 : 40) { let k = CGFloat(i) / (hold == nil ? 10 : 40); mouse(.leftMouseDragged, CGPoint(x: a.x + (b.x - a.x) * k, y: a.y + (b.y - a.y) * k)) }; nap(0.1); if let h = hold { nap(0.5); mouse(.leftMouseDragged, b); shot(h); mouse(.leftMouseDragged, b); nap(0.3) }; mouse(.leftMouseUp, b); nap(0.15) }
func dragRect(_ r: CGRect) { drag(r.origin, CGPoint(x: r.maxX, y: r.maxY)) }
/// Bereich aufziehen und den stehenden Rahmen mit Enter übernehmen.
/// Wartet, bis die Auswahl wirklich auf dem Bildschirm liegt; feste Pausen reichen auf langsamen Testrechnern nicht
func ready() {
    let level = Int(CGWindowLevelForKey(.screenSaverWindow))
    wait(10) {
        let l = CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? []
        return l.contains { ($0[kCGWindowOwnerPID as String] as? Int32) == pid && ($0[kCGWindowLayer as String] as? Int) == level }
    }
    nap(1.2)
}
func pick(_ r: CGRect) { dragRect(r); nap(0.3); key(36) }
let cs: CGEventFlags = [.maskControl, .maskShift]; let digit = [18, 19, 20, 21, 23]

// ---------- Bedienungshilfen ----------
var pid: pid_t = 0
func attr(_ e: AXUIElement, _ a: String) -> CFTypeRef? { var v: CFTypeRef?; AXUIElementCopyAttributeValue(e, a as CFString, &v); return v }
func all(_ e: AXUIElement, _ depth: Int = 0) -> [AXUIElement] { depth > 12 ? [e] : [e] + ((attr(e, kAXChildrenAttribute) as? [AXUIElement]) ?? []).flatMap { all($0, depth + 1) } }
func windows() -> [(AXUIElement, String)] { ((attr(AXUIElementCreateApplication(pid), kAXWindowsAttribute) as? [AXUIElement]) ?? []).map { ($0, attr($0, kAXTitleAttribute) as? String ?? "") } }
func find(_ win: String, _ label: String) -> AXUIElement? { windows().filter { $0.1.hasPrefix(win) }.flatMap { all($0.0) }.first { (attr($0, kAXTitleAttribute) as? String) == label || (attr($0, kAXDescriptionAttribute) as? String) == label } }
func frame(_ e: AXUIElement) -> CGRect { var p = CGPoint.zero, s = CGSize.zero; if let v = attr(e, kAXPositionAttribute) { AXValueGetValue(v as! AXValue, .cgPoint, &p) }; if let v = attr(e, kAXSizeAttribute) { AXValueGetValue(v as! AXValue, .cgSize, &s) }; return CGRect(origin: p, size: s) }
func press(_ win: String, _ label: String) -> Bool { guard let e = find(win, label) else { log("  nicht gefunden: \(label) in \(windows().map { $0.1 })"); return false }; let f = frame(e); click(CGPoint(x: f.midX, y: f.midY)); return true }
func close(_ t: String) { for w in windows() where w.1.hasPrefix(t) { if let b = attr(w.0, kAXCloseButtonAttribute) { AXUIElementPerformAction(b as! AXUIElement, kAXPressAction as CFString) } }; nap(0.4) }

// ---------- Dateien ----------
let home = FileManager.default.homeDirectoryForCurrentUser, hist = home.appendingPathComponent("Library/Application Support/snppr/verlauf"), vids = home.appendingPathComponent("Movies/snppr")
func list(_ d: URL, _ ext: String) -> [URL] { ((try? FileManager.default.contentsOfDirectory(at: d, includingPropertiesForKeys: nil)) ?? []).filter { $0.pathExtension == ext }.sorted { $0.path < $1.path } }
func fresh(_ d: URL, _ ext: String, _ t: Double = 10, _ f: () -> Void) -> URL? { let old = Set(list(d, ext).map { $0.path }); f(); var n: URL?; wait(t) { n = list(d, ext).first { !old.contains($0.path) }; return n != nil }; nap(0.4); return n }
func image(_ u: URL?) -> NSBitmapImageRep? { u.flatMap { try? Data(contentsOf: $0) }.flatMap { NSBitmapImageRep(data: $0) } }
func px(_ i: NSBitmapImageRep, _ x: Int, _ y: Int) -> [Int] {
    var p = [UInt8](repeating: 0, count: 4); let c = CGContext(data: &p, width: 1, height: 1, bitsPerComponent: 8, bytesPerRow: 4, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    c.draw(i.cgImage!.cropping(to: CGRect(x: x, y: y, width: 1, height: 1))!, in: CGRect(x: 0, y: 0, width: 1, height: 1)); return p.map(Int.init)
}
func near(_ a: [Int], _ b: [Int], _ d: Int = 12) -> Bool { a.count == 4 && zip(a, b).allSatisfy { abs($0 - $1) <= d } }

// ---------- Ton ----------
let player = Process()
func tone() {
    let u = out.appendingPathComponent("ton.wav"), n = 48000 * 60, f = AVAudioFormat(standardFormatWithSampleRate: 48000, channels: 2)!, b = AVAudioPCMBuffer(pcmFormat: f, frameCapacity: AVAudioFrameCount(n))!; b.frameLength = AVAudioFrameCount(n)
    for i in 0..<n { let t = 2 * Double.pi * Double(i) / 48000; b.floatChannelData![0][i] = Float(0.3 * sin(440 * t)); b.floatChannelData![1][i] = Float(0.3 * sin(880 * t)) }
    try! AVAudioFile(forWriting: u, settings: f.settings).write(from: b); player.executableURL = URL(fileURLWithPath: "/usr/bin/afplay"); player.arguments = [u.path]; try! player.run(); nap(1)
}
func power(_ s: [Float], _ f: Double) -> Double { let w = 2 * Double.pi * f / 48000; var a = 0.0, b = 0.0; for (i, v) in s.enumerated() { a += Double(v) * cos(w * Double(i)); b += Double(v) * sin(w * Double(i)) }; return 2 * (a * a + b * b).squareRoot() / Double(max(1, s.count)) }

struct Film { var frames: [(Double, Int)] = [], color: [Int] = [], left: [Float] = [], right: [Float] = [], seconds = 0.0, size = CGSize.zero, audioTracks = 0 }
func read(_ u: URL, pattern: Bool) -> Film {
    var f = Film(); let a = AVURLAsset(url: u); f.seconds = a.duration.seconds; guard let r = try? AVAssetReader(asset: a), let v = a.tracks(withMediaType: .video).first else { return f }; f.size = v.naturalSize
    let vo = AVAssetReaderTrackOutput(track: v, outputSettings: [kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA]); r.add(vo); var ao: AVAssetReaderTrackOutput?; f.audioTracks = a.tracks(withMediaType: .audio).count
    if let t = a.tracks(withMediaType: .audio).first { ao = AVAssetReaderTrackOutput(track: t, outputSettings: [AVFormatIDKey: kAudioFormatLinearPCM, AVLinearPCMBitDepthKey: 32, AVLinearPCMIsFloatKey: true, AVLinearPCMIsNonInterleaved: false, AVLinearPCMIsBigEndianKey: false]); r.add(ao!) }
    r.startReading()
    while let s = vo.copyNextSampleBuffer() {
        guard let b = s.imageBuffer else { continue }; var t = 0
        CVPixelBufferLockBaseAddress(b, .readOnly); let p = CVPixelBufferGetBaseAddress(b)!.assumingMemoryBound(to: UInt8.self), row = CVPixelBufferGetBytesPerRow(b), w = Double(CVPixelBufferGetWidth(b)), h = CVPixelBufferGetHeight(b)
        for i in 0..<bits { let x = Int((Double(i) + 0.5) * w / Double(bits)); if p[h / 2 * row + x * 4 + 1] > 128 { t |= 1 << i } }
        if !pattern { let q = p + Int(Double(h) * (1 - 150.0 / 420) ) * row + Int(w * 170 / 600) * 4; f.color = [Int(q[2]), Int(q[1]), Int(q[0]), 255] }
        CVPixelBufferUnlockBaseAddress(b, .readOnly); f.frames.append((s.presentationTimeStamp.seconds, t))
    }
    if let ao = ao { while let s = ao.copyNextSampleBuffer() { if let b = s.dataBuffer { var d = [Float](repeating: 0, count: b.dataLength / 4); _ = d.withUnsafeMutableBytes { CMBlockBufferCopyDataBytes(b, atOffset: 0, dataLength: b.dataLength, destination: $0.baseAddress!) }; for i in stride(from: 0, to: d.count - 1, by: 2) { f.left.append(d[i]); f.right.append(d[i + 1]) } } } }
    return f
}

/// Wartet, bis die Aufnahme wirklich läuft. Auf den Testrechnern dauert das Vorbereiten manchmal viele Sekunden.
func running() { let t = ms(); let ok = wait(25) { all(AXUIElementCreateApplication(pid)).contains { (attr($0, kAXTitleAttribute) as? String) == "Beenden" || (attr($0, kAXDescriptionAttribute) as? String) == "Beenden" } }; if !ok || ms() - t > 4000 { log("  Vorbereiten dauerte \(ms() - t) ms, läuft: \(ok)"); if !ok { shot("99-laeuft-nicht") } } }
/// Hört unabhängig von snppr am Tongerät mit: Fehlt der Ton schon hier, liegt es am Testrechner.
final class Ear: NSObject, AVCaptureAudioDataOutputSampleBufferDelegate {
    let s = AVCaptureSession(), q = DispatchQueue(label: "ohr"); var level: [Float] = []; private var n = 0, m: Float = 0
    override init() {
        super.init(); guard let d = AVCaptureDevice.default(for: .audio), let i = try? AVCaptureDeviceInput(device: d) else { return }; let o = AVCaptureAudioDataOutput()
        o.audioSettings = [AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: 48000, AVNumberOfChannelsKey: 1, AVLinearPCMBitDepthKey: 32, AVLinearPCMIsFloatKey: true, AVLinearPCMIsBigEndianKey: false, AVLinearPCMIsNonInterleaved: false]
        o.setSampleBufferDelegate(self, queue: q); s.addInput(i); s.addOutput(o); s.startRunning()
    }
    func captureOutput(_ output: AVCaptureOutput, didOutput b: CMSampleBuffer, from connection: AVCaptureConnection) {
        try? b.withAudioBufferList { l, _ in for x in l { if let p = x.mData?.assumingMemoryBound(to: Float.self) { for i in 0..<Int(x.mDataByteSize) / 4 { m = max(m, abs(p[i])) } } } }
        n += b.numSamples; if n >= 12000 { level.append(m); n = 0; m = 0 }
    }
    func text() -> String { let r = q.sync { level }; s.stopRunning(); return r.map { String(format: "%.1f", $0) }.joined(separator: " ") }
}
func tonprobe() {
    pref("Countdown", false as CFBoolean); let pt = place(pattern)
    for v in ["vorher", "spaeter", "vorher", "spaeter", "spaeter"] {
        let p = Process(); p.executableURL = URL(fileURLWithPath: appPath + "/Contents/MacOS/snppr"); try! p.run(); pid = p.processIdentifier; wait(20) { !windows().isEmpty }; nap(4); let ear = Ear()
        func play() -> Process { let q = Process(); q.executableURL = URL(fileURLWithPath: "/usr/bin/afplay"); q.arguments = [out.appendingPathComponent("ton.wav").path]; try! q.run(); return q }
        var q: Process?; if v == "vorher" { q = play(); nap(1) }
        let old = Set(list(vids, "mp4").map { $0.path }); key(digit[3], cs); nap(3); pick(pt); nap(1); key(digit[3], cs); running(); nap(1.5); if q == nil { q = play() }; nap(3); key(digit[3], cs)
        var n: URL?; wait(15) { n = list(vids, "mp4").first { !old.contains($0.path) }; return windows().contains { $0.1 == "snppr – Video" } }; nap(0.5)
        if let n = n { let f = read(n, pattern: true); let w = stride(from: 0, to: f.left.count - 12000, by: 12000).map { power(Array(f.left[$0..<$0 + 12000]), 440) }, e = w.dropLast(2).suffix(4); check(e.allSatisfy { $0 > 0.2 }, "Ton \(v) gestartet, je Viertelsekunde: " + w.map { String(format: "%.1f", $0) }.joined(separator: " ")) } else { check(false, "Ton \(v) gestartet: kein Video"); shot("98-kein-video") }
        q?.terminate(); log("  Am Tongerät, je Viertelsekunde: " + ear.text()); p.terminate(); p.waitUntilExit(); nap(0.5)
    }
}
func run() {
    if CommandLine.arguments.contains("raster") { raster(); return }
    if CommandLine.arguments.contains("rahmen") { rahmen(); return }
    if CommandLine.arguments.contains("zeiger") { zeiger(); return }
    if CommandLine.arguments.contains("werkzeuge") { werkzeuge(); return }; if CommandLine.arguments.contains("vieleck") { vieleck(); return }
    if CommandLine.arguments.contains("vorn") { vorn(); return }
    if CommandLine.arguments.contains("ton") { tone(); player.terminate(); tonprobe(); return }
    log("Freigaben: Aufnahme \(CGPreflightScreenCaptureAccess()), Bedienungshilfen \(AXIsProcessTrusted())")
    let p = Process(); p.executableURL = URL(fileURLWithPath: appPath + "/Contents/MacOS/snppr"); try! p.run(); pid = p.processIdentifier
    check(wait(10) { windows().contains { $0.1 == "snppr" } }, "Start: Hauptfenster offen"); nap(1); shot("01-start")
    let b = place(block), t = place(texts), pt = place(pattern), k = Int(NSScreen.main!.backingScaleFactor); log("Bildschirm \(NSScreen.main!.frame.size), Faktor \(k)")

    // Bereich
    let r = b.insetBy(dx: 20, dy: 20)
    let e1 = fresh(hist, "png") { key(digit[0], cs); ready(); mouse(.mouseMoved, CGPoint(x: b.midX, y: b.midY)); nap(0.3); shot("02-auswahl"); pick(r) }; var i = image(e1)
    check(i?.pixelsWide == Int(r.width) * k && i?.pixelsHigh == Int(r.height) * k, "Bereich: Größe \(i?.pixelsWide ?? 0) x \(i?.pixelsHigh ?? 0), erwartet \(Int(r.width) * k) x \(Int(r.height) * k)")
    if let i = i { let a = px(i, 1, 1), z = px(i, i.pixelsWide - 2, i.pixelsHigh - 2); check(near(a, [204, 51, 26, 255]) && near(z, [204, 51, 26, 255]), "Bereich: Farbe \(a) \(z)") }
    check(wait(5) { windows().contains { $0.1.hasPrefix("snppr – Aufnahme") } }, "Vorschau geht auf"); nap(0.5)

    // Bearbeiten: Pfeil, Text, Nummer, Schwärzen
    let pv = "snppr – Aufnahme"; var c = find(pv, "Bild").map(frame) ?? .zero; log("  Bildfläche \(c)"); let m = CGPoint(x: c.midX, y: c.midY)
    check(press(pv, "Form") && { nap(0.3); return press(pv, "Pfeil") }(), "Werkzeug Pfeil"); drag(CGPoint(x: m.x - 100, y: m.y + 35), CGPoint(x: m.x - 20, y: m.y - 25)); nap(0.3); shot("03-pfeil")
    check(press(pv, "Text"), "Werkzeug Text"); click(CGPoint(x: m.x + 5, y: m.y - 30)); type("Größe ß"); nap(0.3); shot("04-text"); key(36, .maskCommand); nap(0.3)
    check(press(pv, "Nummer"), "Werkzeug Nummer"); click(CGPoint(x: m.x - 110, y: m.y - 30)); click(CGPoint(x: m.x - 75, y: m.y - 30))
    check(press(pv, "Fläche"), "Werkzeug Fläche"); nap(0.4); dragRect(CGRect(x: m.x + 60, y: m.y + 10, width: 50, height: 30)); nap(1.5); shot("05-bearbeitet")
    i = image(e1); if let i = i { let q = px(i, i.pixelsWide / 2 + 85 * k, i.pixelsHigh / 2 + 25 * k); check(near(q, [0, 0, 0, 255], 1), "Schwärzen steht im gespeicherten Bild \(q)") }
    let side = e1!.deletingPathExtension().appendingPathExtension("notizen"); func notes() -> [[String: Any]] { ((try? Data(contentsOf: side)).flatMap { try? JSONSerialization.jsonObject(with: $0) } as? [String: Any])?["notes"] as? [[String: Any]] ?? [] }
    check(notes().compactMap { $0["kind"] as? String } == ["arrow", "text", "number", "number", "frame"], "Objekte gesichert \(notes().map { "\($0["kind"] ?? "")" })"); check(notes().dropFirst().first?["text"] as? String == "Größe ß", "Text mit Umlauten")
    key(6 , .maskCommand); nap(1.5); check(notes().count == 4 || notes().isEmpty == false && notes().count < 5, "Rückgängig (\(notes().count) Objekte)")
    NSPasteboard.general.clearContents(); key(8, .maskCommand); nap(1); check(NSPasteboard.general.data(forType: .png).flatMap { NSBitmapImageRep(data: $0) }?.pixelsWide == i?.pixelsWide, "Kopieren legt PNG in die Zwischenablage")
    if ProcessInfo.processInfo.operatingSystemVersion.majorVersion >= 26 { log("  Speichern-Dialog ausgelassen: NSSavePanel hängt auf diesen Testrechnern auch in einem leeren Programm") } else { let pics = home.appendingPathComponent("Pictures/snppr"); let saved = fresh(pics, "png", 8) { key(1, .maskCommand); let z = Date(); var dumped = false; wait(90) { if !dumped && Date().timeIntervalSince(z) > 8 { dumped = true; let q = Process(); q.executableURL = URL(fileURLWithPath: "/usr/bin/sample"); q.arguments = ["\(pid)", "1", "-file", out.appendingPathComponent("haenger.txt").path]; try? q.run(); q.waitUntilExit() }; return windows().filter { $0.1.hasPrefix(pv) }.contains { all($0.0).contains { (attr($0, kAXRoleAttribute) as? String) == "AXSheet" } } }; log(String(format: "  Dialog nach %.1f s", Date().timeIntervalSince(z))); nap(1); shot("06-speichern"); key(36) }; check(image(saved)?.pixelsWide == i?.pixelsWide, "Speichern-Dialog schreibt PNG") }
    check(press(pv, "Zuschneiden"), "Werkzeug Zuschneiden"); c = find(pv, "Bild").map(frame) ?? c; dragRect(CGRect(x: c.midX - 100, y: c.midY - 30, width: 120, height: 60)); nap(1.5); i = image(e1); check(i?.pixelsWide == 120 * k && i?.pixelsHigh == 60 * k, "Zuschneiden: \(i?.pixelsWide ?? 0) x \(i?.pixelsHigh ?? 0)"); close(pv)

    // Fenster, von einem anderen teilweise verdeckt? Hier frei sichtbar; geprüft werden Größe und durchsichtige Ecken.
    let wf = place(win.contentView!.superview!)
    let e2 = fresh(hist, "png") { key(digit[0], cs); ready(); mouse(.mouseMoved, CGPoint(x: b.maxX + 60, y: b.midY)); nap(0.3); shot("07-fenster"); click(CGPoint(x: b.maxX + 60, y: b.midY)) }; i = image(e2)
    check(i?.pixelsWide == Int(wf.width) * k && i?.pixelsHigh == Int(wf.height) * k, "Fenster: \(i?.pixelsWide ?? 0) x \(i?.pixelsHigh ?? 0), erwartet \(wf.size)"); if let i = i { check(px(i, 0, 0).last == 0, "Fenster: Ecke durchsichtig \(px(i, 0, 0))"); try? FileManager.default.copyItem(at: e2!, to: out.appendingPathComponent("08-fensterbild.png")) }; nap(0.5); close(pv)

    // Ganzer Bildschirm
    let e3 = fresh(hist, "png") { key(digit[1], cs) }; check(image(e3)?.pixelsWide == Int(NSScreen.main!.frame.width) * k, "Ganzer Bildschirm"); nap(0.5); close(pv)

    // Text
    NSPasteboard.general.clearContents(); key(digit[2], cs); ready(); dragRect(t.insetBy(dx: 2, dy: 2)); wait(20) { NSPasteboard.general.string(forType: .string) != nil }; nap(0.3); shot("09-text"); let s = NSPasteboard.general.string(forType: .string) ?? ""
    check(["Grüße aus Köln, Straße 12", "29.12.2026", "1.234,56 €"].allSatisfy(s.contains), "Text kopieren: \(s.replacingOccurrences(of: "\n", with: " | "))")

    // Abbrechen
    let n0 = list(hist, "png").count; key(digit[0], cs); nap(1); key(53); nap(0.6); check(list(hist, "png").count == n0 && !windows().contains { $0.1.hasPrefix(pv) }, "Esc bricht ab")

    // Video mit Ton und Pause
    tone(); key(digit[3], cs); ready(); pick(pt); nap(1); shot("10-videoleiste")
    let old = Set(list(vids, "mp4").map { $0.path }), t0 = ms(); key(digit[3], cs); running(); nap(2.5); shot("11-video-laeuft"); nap(1.5); let t1 = ms(); key(digit[3], cs)
    var v: URL?; check(wait(15) { v = list(vids, "mp4").first { !old.contains($0.path) }; return v != nil && windows().contains { $0.1 == "snppr – Video" } }, "Video gespeichert"); check(v?.lastPathComponent.range(of: "^snppr-video_\\d{4}-\\d\\d-\\d\\d_\\d\\d-\\d\\d-\\d\\d\\.mp4$", options: .regularExpression) != nil, "Videoname: \(v?.lastPathComponent ?? "fehlt")"); nap(0.7); shot("12-video-fertig")
    if let v = v {
        let f = read(v, pattern: true); log("  \(f.frames.count) Bilder, \(String(format: "%.2f", f.seconds)) s, \(f.size), erste Marken \(f.frames.prefix(4).map { $0.1 - t0 }) ms nach dem Kürzel")
        check(f.size == CGSize(width: pt.width * Double(k), height: pt.height * Double(k)), "Video: Größe")
        // Inhalt gegen Zeitstempel: Jedes Bild muss zeigen, was zu seiner Zeit auf dem Schirm war.
        let off = f.frames.map { Double($0.1) - $0.0 * 1000 }, mid = off.sorted()[off.count / 2], worst = off.map { abs($0 - mid) }.max()!; log("  Start der Zeitachse \(Int(mid) - t0) ms nach dem Kürzel, größte Abweichung \(Int(worst)) ms, erstes Bild \(Int(off[0] - mid)) ms")
        check(abs(off[0] - mid) < 120, "Video: Anfang vollständig"); check(f.frames[0].0 == 0, "Video: beginnt bei 0"); check(abs(Double(t1) - mid - f.seconds * 1000) < 300, "Video: Ende am Stoppbefehl (\(Int(Double(t1) - mid - f.seconds * 1000)) ms)")
        check(f.audioTracks == 1 && abs(Double(f.left.count) / 48000 - f.seconds) < 0.15, "Ton so lang wie das Bild (\(String(format: "%.2f", Double(f.left.count) / 48000)) s)")
        let l = Array(f.left.dropFirst(48000).prefix(48000)), rr = Array(f.right.dropFirst(48000).prefix(48000)); log(String(format: "  Ton links 440 Hz %.3f, 880 Hz %.3f; rechts 440 Hz %.3f, 880 Hz %.3f", power(l, 440), power(l, 880), power(rr, 440), power(rr, 880)))
        check(power(l, 440) > 0.1 && power(rr, 880) > 0.1 && power(l, 880) < 0.03 && power(rr, 440) < 0.03, "Systemton links und rechts richtig")
        var gap = 0, max0 = 0; for x in f.left.dropFirst(4800).dropLast(9600) { if abs(x) < 0.003 { gap += 1; max0 = max(max0, gap) } else { gap = 0 } }; check(max0 < 480, "Ton ohne Lücken (längste \(max0 / 48) ms)")
    }
    close("snppr – Video")

    // Fenster als Video, nur Mikrofon, mit Pause
    pref("Mikrofon", true as CFBoolean); pref("Systemton", false as CFBoolean); pref("Countdown", false as CFBoolean); pref("Kürzel.VideoPause", "22,393216" as CFString); p.terminate(); p.waitUntilExit()
    let p2 = Process(); p2.executableURL = p.executableURL; try! p2.run(); pid = p2.processIdentifier; nap(3)
    let old2 = Set(list(vids, "mp4").map { $0.path }); key(digit[3], cs); ready(); click(CGPoint(x: b.maxX + 60, y: b.midY)); nap(1); key(digit[3], cs); nap(3); key(22, cs); nap(2); shot("13-pause"); key(22, cs); nap(2); key(digit[3], cs)
    var v2: URL?; check(wait(15) { v2 = list(vids, "mp4").first { !old2.contains($0.path) }; return windows().contains { $0.1 == "snppr – Video" } }, "Fenstervideo gespeichert"); nap(0.5); shot("14-fenstervideo")
    if let v = v2 { let f = read(v, pattern: false); log("  \(f.frames.count) Bilder, \(String(format: "%.2f", f.seconds)) s, \(f.size)"); check(f.seconds > 3.2 && f.seconds < 5.4, "Pause fehlt im Film (\(String(format: "%.2f", f.seconds)) s)"); check(abs(f.size.width - wf.width * Double(k)) <= 2 && abs(f.size.height - wf.height * Double(k)) <= 2, "Fenstervideo: Größe"); check(near(f.color, [204, 51, 26, 255], 16), "Video: Farbe \(f.color)"); let l = Array(f.left.dropFirst(24000).prefix(48000)); check(power(l, 440) > 0.05 && abs(Double(f.left.count) / 48000 - f.seconds) < 0.15, String(format: "Mikrofon im Fenstervideo, mit Pause (440 Hz %.3f, %.2f s)", power(l, 440), Double(f.left.count) / 48000)) }
    player.terminate(); try? FileManager.default.removeItem(at: out.appendingPathComponent("ton.wav"));
    close("snppr – Video")

    // Letzte Aufnahmen, Einstellungen
    key(digit[4], cs); check(wait(5) { windows().contains { $0.1 == "snppr – Letzte Aufnahmen" } }, "Letzte Aufnahmen"); nap(1.5); shot("15-verlauf")
    if let e = e1, let tile = find("snppr – Letzte", e.lastPathComponent) { let f = frame(tile); click(CGPoint(x: f.midX, y: f.midY)); check(wait(5) { windows().contains { $0.1.hasPrefix(pv) } }, "Aufnahme wieder geöffnet"); nap(0.7); shot("16-wieder-offen"); close(pv) } else { check(false, "Kachel nicht gefunden") }
    if let e = e1, let tile = find("snppr – Letzte", e.lastPathComponent) {
        let f = frame(tile), z = place(drop); log("  Kachel \(f), Ziel \(z)"); drag(CGPoint(x: f.midX, y: f.midY), CGPoint(x: z.midX, y: z.midY), hold: "19-ziehen"); nap(1); check(Drop.got == [e.lastPathComponent], "Ziehen aus der Liste: \(Drop.got)")
    }
    close("snppr – Letzte")
    if let m = attr(AXUIElementCreateApplication(pid), "AXExtrasMenuBar"), let i = (attr(m as! AXUIElement, kAXChildrenAttribute) as? [AXUIElement])?.first { let f = frame(i); click(CGPoint(x: f.midX, y: f.midY)); nap(1); shot("18-menue"); key(53); nap(0.5) } else { check(false, "Symbol in der Menüleiste") }
    NSWorkspace.shared.openApplication(at: URL(fileURLWithPath: appPath).absoluteURL, configuration: .init()); nap(2)
    let e4 = fresh(hist, "png") { check(press("snppr", "Bereich oder Fenster"), "Kachel im Hauptfenster"); nap(1.8); shot("20-aus-fenster"); pick(r) }; i = image(e4); if let i = i { check(i.pixelsWide == Int(r.width) * k && near(px(i, 5, 5), [204, 51, 26, 255]), "Aufnahme aus dem Hauptfenster gestartet") } else { check(false, "Aufnahme aus dem Hauptfenster") }; nap(0.5); close(pv)
    NSWorkspace.shared.openApplication(at: URL(fileURLWithPath: appPath).absoluteURL, configuration: .init()); nap(2)
    check(press("snppr", "Einstellungen"), "Knopf Einstellungen"); nap(1); shot("17-einstellungen")
    check(p2.isRunning, "App läuft am Ende noch"); p2.terminate(); check(wait(5) { !p2.isRunning }, "App beendet sich")
}

/// Vorn liegt das Fenster einer App ohne Dock-Symbol (wie „Über diesen Mac“), dahinter der Finder. Daran darf snppr nichts ändern.
func raster() {
    // Rechnung, auch für Retina (2 Bildpunkte je Punkt)
    func f(_ w: Double, _ h: Double, _ k: Double, _ rw: Double = 5000, _ rh: Double = 5000) -> String { let t = Format.fit(CGSize(width: w, height: h), room: CGSize(width: rw, height: rh), scale: k); return t.map { "\($0.size.width)x\($0.size.height) \($0.label)" } ?? "nichts" }
    for (got, want) in [(f(795, 590, 1), "800.0x600.0 800 × 600 · 4:3"), (f(590, 795, 1), "600.0x800.0 600 × 800 · 3:4"), (f(950, 545, 2), "960.0x540.0 1920 × 1080 · 16:9"), (f(690, 380, 2), "683.0x384.0 1366 × 768 · 16:9"),
                        (f(734, 1305, 1), "720.0x1280.0 720 × 1280 · 9:16"), (f(795, 590, 1, 797, 900), "720.0x480.0 720 × 480 · 3:2"), (f(300, 310, 1, 5000, 310), "320.0x240.0 320 × 240 · 4:3"), (f(100, 5, 1, 100, 100), "nichts")] { check(got == want, "Format: \(got)" + (got == want ? "" : ", erwartet \(want)")) }
    check(Format.all.count == 37 && zip(Format.all, Format.all.dropFirst()).allSatisfy { $0.w * $0.h <= $1.w * $1.h }, "Format: 37 Größen nach Fläche sortiert (\(Format.all.count))")
    let p = Process(); p.executableURL = URL(fileURLWithPath: appPath + "/Contents/MacOS/snppr"); try! p.run(); pid = p.processIdentifier; wait(20) { windows().contains { $0.1 == "snppr" } }; nap(3); close("snppr")
    let alt = CGEventFlags.maskAlternate, a = CGPoint(x: 300, y: 200)
    func option(_ on: Bool) { let e = CGEvent(keyboardEventSource: src, virtualKey: 58, keyDown: on)!; e.type = .flagsChanged; e.flags = on ? alt : []; e.post(tap: .cghidEventTap); nap(0.2) }
    func pull(_ a: CGPoint, _ b: CGPoint, _ name: String, release: Bool = false) {
        func m(_ t: CGEventType, _ p: CGPoint, _ f: CGEventFlags) { let e = CGEvent(mouseEventSource: src, mouseType: t, mouseCursorPosition: p, mouseButton: .left)!; e.flags = f; e.post(tap: .cghidEventTap); nap(0.05) }
        m(.mouseMoved, a, []); nap(0.2); m(.leftMouseDown, a, []); m(.leftMouseDragged, CGPoint(x: (a.x + b.x) / 2, y: (a.y + b.y) / 2), []); option(true); m(.leftMouseDragged, b, alt); nap(0.5); shot(name)
        if release { option(false) }; m(.leftMouseUp, b, release ? [] : alt); if !release { option(false) }
    }
    func size(_ n: String, _ b: CGPoint, _ from: CGPoint, _ w: Int, _ h: Int, release: Bool = false) {
        let u = fresh(hist, "png", 15) { key(digit[0], cs); ready(); pull(from, b, n, release: release); nap(0.3); key(36) }, i = image(u); check(i?.pixelsWide == w && i?.pixelsHigh == h, "Wahltaste, \(n): \(i?.pixelsWide ?? 0) x \(i?.pixelsHigh ?? 0), erwartet \(w) x \(h)"); nap(1); close("snppr – Aufnahme"); nap(0.5)
    }
    size("40-standard", CGPoint(x: a.x + 795, y: a.y + 590), a, 800, 600)
    size("41-links-oben", CGPoint(x: 1500 - 1270, y: 900 - 715), CGPoint(x: 1500, y: 900), 1280, 720)
    size("42-hochkant", CGPoint(x: a.x + 300, y: a.y + 410), a, 300, 400)
    size("43-losgelassen", CGPoint(x: a.x + 795, y: a.y + 590), a, 795, 590, release: true)
    pref("Countdown", false as CFBoolean); p.terminate(); p.waitUntilExit(); let p2 = Process(); p2.executableURL = p.executableURL; try! p2.run(); pid = p2.processIdentifier; nap(4)
    let old = Set(list(vids, "mp4").map { $0.path }); key(digit[3], cs); ready(); pull(a, CGPoint(x: a.x + 1275, y: a.y + 718), "44-video"); nap(0.5); shot("45-video-rahmen"); key(36); nap(1.5); key(digit[3], cs); running(); nap(2); key(digit[3], cs)
    var v: URL?; wait(20) { v = list(vids, "mp4").first { !old.contains($0.path) }; return windows().contains { $0.1 == "snppr – Video" } }; let s = v.map { read($0, pattern: true).size } ?? .zero; check(s == CGSize(width: 1280, height: 720), "Wahltaste, Video: \(s)"); p2.terminate()
}
/// Stehender Rahmen mit Anfassern, feste Größen, letzten Bereich wiederholen.
func rahmen() {
    pref("Kürzel.Wiederholen", "26,393216" as CFString)
    let p = Process(); p.executableURL = URL(fileURLWithPath: appPath + "/Contents/MacOS/snppr"); try! p.run(); pid = p.processIdentifier; wait(20) { windows().contains { $0.1 == "snppr" } }; nap(3); close("snppr")
    func P(_ x: Double, _ y: Double) -> CGPoint { CGPoint(x: x, y: y) }
    func saved() -> String { CFPreferencesAppSynchronize("de.snppr.mac" as CFString); return (CFPreferencesCopyAppValue("LetzterBereich" as CFString, "de.snppr.mac" as CFString) as? String ?? "").split(separator: ";").dropFirst().joined(separator: " ") }
    func ui(_ l: String) -> Bool {
        let a = AXUIElementCreateApplication(pid); var e: AXUIElement?; let t0 = Date(); var there = false
        // Hängt die App, zeigt eine Stichprobe ihres Hauptthreads, worin.
        DispatchQueue.global().asyncAfter(deadline: .now() + 7) { if !there { let f = out.appendingPathComponent("haenger-\(Int(Date().timeIntervalSince1970)).txt"), q = Process(); q.executableURL = URL(fileURLWithPath: "/usr/bin/sample"); q.arguments = ["\(pid)", "1", "-file", f.path]; try? q.run(); q.waitUntilExit(); log("  STICHPROBE nach 7 s bei \(l)\n" + ((try? String(contentsOf: f, encoding: .utf8)) ?? "leer").split(separator: "\n").prefix(90).joined(separator: "\n")) } }
        defer { there = true; let d = Date().timeIntervalSince(t0); if d > 3 { log(String(format: "  Suche nach \(l) dauerte %.1f s", d)) } }
        wait(4) { e = (all(a) + windows().flatMap { all($0.0) }).first { (attr($0, kAXTitleAttribute) as? String) == l || (attr($0, kAXDescriptionAttribute) as? String) == l }; return e != nil }
        guard let x = e else { log("  nicht gefunden: \(l)"); return false }; let f = frame(x); click(P(f.midX, f.midY)); nap(0.3); return true
    }
    func go(_ n: String, _ w: Int, _ h: Int, _ at: String?, open: Bool = true, _ f: () -> Void) -> NSBitmapImageRep? {
        let u = fresh(hist, "png", 12) { if open { key(digit[0], cs); ready() }; f() }, i = image(u); if u == nil { shot("9-" + n.filter { $0.isLetter }) }
        check(i?.pixelsWide == w && i?.pixelsHigh == h, "\(n): \(i?.pixelsWide ?? 0) x \(i?.pixelsHigh ?? 0), erwartet \(w) x \(h)"); if let a = at { let s = saved(); check(s == a, "\(n): Lage \(s)" + (s == a ? "" : ", erwartet \(a)")) }
        nap(0.7); close("snppr – Aufnahme"); nap(0.3); return i
    }
    let one = go("Anfasser", 500, 360, "291.0 230.0 500 360") {
        drag(P(300, 200), P(700, 500)); nap(0.3); shot("50-rahmen"); drag(P(700, 500), P(760, 560)); drag(P(300, 380), P(260, 380)); drag(P(500, 400), P(530, 420)); key(124); key(125, .maskShift); nap(0.3); shot("51-angepasst"); key(36)
    }
    let two = go("Kürzel wiederholt", 500, 360, "291.0 230.0 500 360", open: false) { mouse(.mouseMoved, P(1500, 900)); key(26, cs) }
    if let a = one, let b = two { let l = stride(from: 5, to: 495, by: 35).flatMap { x in stride(from: 5, to: 355, by: 35).map { (x, $0) } }, same = l.filter { near(px(a, $0.0, $0.1), px(b, $0.0, $0.1)) }.count; check(same > l.count * 9 / 10, "Wiederholung zeigt dieselbe Stelle (\(same) von \(l.count) Proben)") }
    _ = go("Getipptes Maß", 1200, 630, "200.0 185.0 1200 630") { mouse(.mouseMoved, P(790, 500)); taps("1200x630"); nap(0.2); mouse(.mouseMoved, P(800, 500)); nap(0.4); shot("52-getippt"); click(P(800, 500)) }
    _ = go("Pfeiltasten", 640, 480, "481.0 250.0 640 480") { taps("640x480"); mouse(.mouseMoved, P(800, 500)); nap(0.2); key(124); key(126, .maskShift); nap(0.2); key(36) }
    _ = go("Taste W", 640, 480, "481.0 250.0 640 480") { mouse(.mouseMoved, P(1500, 900)); nap(0.2); taps("w") }
    _ = go("Aus der Liste", 1280, 720, "360.0 240.0 1280 720") { check(ui("Größe ▾"), "Liste öffnen"); shot("53-liste"); check(ui("1280 × 720"), "1280 × 720 wählen"); mouse(.mouseMoved, P(1000, 600)); nap(0.3); shot("54-gewaehlt"); click(P(1000, 600)) }
    _ = go("Tauschen", 480, 640, nil) { taps("640x480"); check(ui("⇄"), "Tauschen"); mouse(.mouseMoved, P(900, 600)); nap(0.2); click(P(900, 600)) }
    _ = go("Maß für stehenden Rahmen, Knopf", 800, 600, "300.0 200.0 800 600") { drag(P(300, 200), P(700, 500)); taps("800x600"); nap(0.4); shot("55-stehend-getippt"); check(ui("Aufnehmen"), "Knopf Aufnehmen") }
    _ = go("Umschalt nimmt sofort auf", 400, 300, "300.0 200.0 400 300") {
        mouse(.mouseMoved, P(300, 200)); nap(0.2); mouse(.leftMouseDown, P(300, 200)); mouse(.leftMouseDragged, P(500, 400)); mouse(.leftMouseDragged, P(700, 500))
        let e = CGEvent(mouseEventSource: src, mouseType: .leftMouseUp, mouseCursorPosition: P(700, 500), mouseButton: .left)!; e.flags = .maskShift; e.post(tap: .cghidEventTap)
    }
    _ = go("Ecke mit Wahltaste", 800, 600, "300.0 200.0 800 600") {
        drag(P(300, 200), P(700, 500)); func m(_ t: CGEventType, _ p: CGPoint, _ f: CGEventFlags) { let e = CGEvent(mouseEventSource: src, mouseType: t, mouseCursorPosition: p, mouseButton: .left)!; e.flags = f; e.post(tap: .cghidEventTap); nap(0.05) }
        m(.leftMouseDown, P(702, 501), []); m(.leftMouseDragged, P(900, 700), []); m(.leftMouseDragged, P(1080, 790), .maskAlternate); nap(0.4); shot("56-ecke-einrasten"); m(.leftMouseUp, P(1080, 790), .maskAlternate); nap(0.3); key(36)
    }
    let n = list(hist, "png").count; key(digit[0], cs); ready(); mouse(.mouseMoved, P(900, 600)); taps("5000x5000"); nap(0.3); shot("57-zu-gross"); key(36); nap(1); check(list(hist, "png").count == n, "Zu großes Maß wird nicht aufgenommen"); key(53); nap(1)
    key(digit[0], cs); ready(); drag(P(900, 300), P(1200, 600)); let b = place(block); click(P(b.midX, b.midY)); nap(1); check(list(hist, "png").count == n, "Klick neben den Rahmen verwirft ihn nur"); shot("58-verworfen"); key(53); nap(1); check(list(hist, "png").count == n && p.isRunning, "Esc bricht danach ab")
    _ = go("Rahmen unter der Leiste", 700, 440, "700.0 20.0 700 440") { drag(P(700, 60), P(1400, 500)); nap(0.3); shot("61-oben"); drag(P(1050, 60), P(1050, 20)); drag(P(1050, 500), P(1050, 460)); nap(0.3); key(36) }
    _ = go("Wiederherstellen", 800, 600, "300.0 200.0 800 600") { drag(P(300, 200), P(700, 500)); taps("800x600"); nap(0.3); key(36) }
    NSWorkspace.shared.openApplication(at: URL(fileURLWithPath: appPath).absoluteURL, configuration: .init()); nap(2); shot("59-uebersicht")
    if let m = attr(AXUIElementCreateApplication(pid), "AXExtrasMenuBar"), let i = (attr(m as! AXUIElement, kAXChildrenAttribute) as? [AXUIElement])?.first { let f = frame(i); click(P(f.midX, f.midY)); nap(1); shot("60-menue"); key(53); nap(0.5) }
    _ = go("Übersicht wiederholt", 800, 600, "300.0 200.0 800 600", open: false) { check(ui("Letzten Bereich wiederholen"), "Knopf in der Übersicht") }
    p.terminate()
}
/// Zeichenwerkzeuge, Stricharten, Symbole, Zählweisen und Größe der Ansicht.
func werkzeuge() {
    var paper: NSWindow!
    DispatchQueue.main.sync { paper = NSWindow(contentRect: NSRect(x: 200, y: 200, width: 1000, height: 600), styleMask: [.titled], backing: .buffered, defer: false); paper.backgroundColor = .white; paper.isReleasedWhenClosed = false; paper.orderFrontRegardless() }
    let p = Process(); p.executableURL = URL(fileURLWithPath: appPath + "/Contents/MacOS/snppr"); try! p.run(); pid = p.processIdentifier; wait(20) { windows().contains { $0.1 == "snppr" } }; nap(3); close("snppr"); nap(1)
    DispatchQueue.main.sync { paper.orderFrontRegardless() }; let r = place(DispatchQueue.main.sync { paper.contentView! }), k = Int(NSScreen.main!.backingScaleFactor), pv = "snppr – Aufnahme"
    guard let e = fresh(hist, "png", 15, { key(digit[0], cs); ready(); pick(r) }) else { check(false, "Aufnahme fehlt"); return }
    wait(8) { find(pv, "Bild") != nil }; nap(1); shot("80-leer")
    let c = frame(find(pv, "Bild")!), o = CGPoint(x: c.midX - 500, y: c.midY - 300); func P(_ x: Double, _ y: Double) -> CGPoint { CGPoint(x: o.x + x, y: o.y + y) }
    let side = e.deletingPathExtension().appendingPathExtension("notizen"); func notes() -> [[String: Any]] { ((try? Data(contentsOf: side)).flatMap { try? JSONSerialization.jsonObject(with: $0) } as? [String: Any])?["notes"] as? [[String: Any]] ?? [] }
    func tool(_ n: String) { check(press(pv, n), n); nap(0.15) }
    check(find(pv, "100 %") != nil, "Vorschau startet in Originalgröße")
    let rough = ["Vollstrich", "Strich leicht rau", "Strich wie Wachsstift", "Strich wie Kreide", "Textmarker"]
    func form(_ n: String) { tool("Form"); nap(0.2); if n == "Linie" { shot("81-form") }; tool(n) }
    /// Menü bleibt beim Auswählen offen und schließt beim nächsten Klick daneben; der Klick selbst zeichnet schon.
    func stroke(_ w: String?, _ i: Int) { if find(pv, rough[0]) == nil { tool("Strich"); nap(0.2) }; if let w = w { tool("Größe " + w) }; tool(rough[i]) }
    form("Linie"); for i in 0..<5 { stroke(i == 4 ? "sehr breit" : "groß", i); if i == 3 { shot("82-strich") }; drag(P(40, 40 + Double(i) * 45), P(330, 60 + Double(i) * 45)); key(53) }
    form("Freihand")
    for i in 0..<5 { stroke(i == 4 ? "breit" : "groß", i); let y = 60 + Double(i) * 45; mouse(.mouseMoved, P(370, y)); mouse(.leftMouseDown, P(370, y)); for q in 1...60 { let d = Double(q), py: Double = y + 16 * sin(d / 4); mouse(.leftMouseDragged, P(370 + d * 4.5, py)) }; mouse(.leftMouseUp, P(640, y + 16 * sin(15))); nap(0.2); key(53) }
    form("Pfeil"); for i in 0..<5 { stroke(i == 3 ? "breit" : "groß", i); key(53); nap(0.1); drag(P(690, 60 + Double(i) * 45), P(960, 40 + Double(i) * 45)); key(53) }
    form("Rahmen"); for i in 0..<5 { stroke("mittel", i); let x = 40 + Double(i) * 110; dragRect(CGRect(x: o.x + x, y: o.y + 260, width: 85, height: 60)); key(53) }
    tool("Nummer"); tool("1 2 3"); click(P(620, 290)); click(P(670, 290)); shot("83-nummer-optionen"); tool("A B C"); for x in [720.0, 770, 820] { click(P(x, 290)) }; tool("a b c"); click(P(870, 290)); tool("1 2 3"); click(P(920, 290))
    tool("Symbol"); shot("84-symbol-optionen")
    for (i, n) in ["Häkchen", "Falsch", "Ausrufezeichen", "Fragezeichen", "Info", "Warnung", "Lächeln", "Traurig", "Stern", "Herz", "Blitz", "Fahne", "Idee", "Schloss", "Lupe", "Mauszeiger"].enumerated() { tool(n); click(P(60 + Double(i % 8) * 80, 380 + Double(i / 8) * 80)); key(53) }
    drag(P(720, 360), P(860, 480)); nap(0.3); tool("Farbe"); nap(0.2); shot("84-farbe"); tool("Farbe Lagune"); key(53); nap(0.2); tool("Fläche"); nap(0.2); tool("Fläche Bernstein"); dragRect(CGRect(x: o.x + 30, y: o.y + 500, width: 300, height: 40)); nap(1.8); shot("85-alles")
    let l = notes(), kinds = l.compactMap { $0["kind"] as? String }; log("  Objekte: \(kinds.joined(separator: " "))")
    for (n, w) in [("line", 5), ("pen", 5), ("arrow", 5), ("frame", 6), ("number", 7), ("symbol", 17)] { let g = kinds.filter { $0 == n }.count; check(g == w, "Objekte \(n): \(g), erwartet \(w)") }
    check(l.compactMap { $0["kind"] as? String == "number" ? $0["text"] as? String : nil } == ["1", "2", "A", "B", "C", "a", "3"], "Zählweise \(l.compactMap { $0["kind"] as? String == "number" ? $0["text"] as? String : nil })")
    for n in ["line", "pen", "arrow", "frame"] { check(l.filter { $0["kind"] as? String == n }.map { $0["rough"] as? Int ?? 0 }.prefix(5) == [0, 1, 2, 3, 4], "Stricharten \(n)") }
    check((l.filter { $0["kind"] as? String == "pen" }.first?["pts"] as? [Any])?.count ?? 0 > 30, "Freihand hat viele Punkte")
    if let i = image(e) {
        try? FileManager.default.copyItem(at: e, to: out.appendingPathComponent("86-gespeichert.png"))
        let probes: [(String, Int, Double, Double)] = [("Vollstrich", 50, 0.97, 1.0), ("Kreide", 185, 0.3, 0.93)]; for (n, y, lo, hi) in probes { var v = 0; for x in 80..<290 { let row: Int = y + (x - 185) * 20 / 290; if px(i, x * k, row * k)[1] < 200 { v += 1 } }; let q = Double(v) / 210; check(q >= lo && q <= hi, "\(n) deckt \(Int(q * 100)) % der Linienmitte") }
        check(i.pixelsWide == 1000 * k, "Gespeichertes Bild in voller Größe")
    }
    // Raue Linie anfassen und verschieben
    tool("Auswählen"); drag(P(200, 187), P(200, 205)); nap(1.5); let q = notes().filter { $0["kind"] as? String == "line" }.dropFirst(3).first?["a"] as? [Double] ?? []; check(q.count == 2 && abs(q[1] - Double(193 * k)) <= 3, "Raue Linie verschoben \(q)")
    // Größe der Ansicht
    key(53); tool("Ansicht vergrößern"); check(find(pv, "125 %") != nil, "Eine Stufe größer"); shot("87-125"); tool("Ansicht vergrößern"); shot("88-156"); tool("Ansicht verkleinern"); tool("Ansicht verkleinern"); check(find(pv, "100 %") != nil, "Zurück bei 100 %")
    if let s = find(pv, "Größe der Ansicht") { let f = frame(s); let mid = f.minX + 8 + (f.width - 16) * 0.6; drag(CGPoint(x: mid, y: f.midY), CGPoint(x: f.maxX - 6, y: f.midY)); nap(0.3); shot("89-regler"); check(find(pv, "100 %") == nil, "Regler ändert die Größe"); click(CGPoint(x: mid, y: f.midY)); nap(0.3); check(find(pv, "100 %") != nil, "Regler rastet bei 100 % ein") } else { check(false, "Regler nicht gefunden") }
    tool("Einpassen"); nap(0.3); shot("90-einpassen"); check(p.isRunning, "snppr läuft noch"); p.terminate()
}
/// Zeilen mit Schrift, damit sich Verwischen und Verpixeln prüfen lassen.
final class Lines: NSView {
    override var isFlipped: Bool { true }
    override func draw(_ r: NSRect) {
        NSColor.white.setFill(); bounds.fill(); let a: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 16), .foregroundColor: NSColor.black]
        for i in 0..<24 { ("Kontonummer 4711 0815 2342, Passwort Geheim123, Erika Mustermann. Kontonummer 4711 0815 2342, Passwort Geheim123, Erika" as NSString).draw(at: NSPoint(x: 10, y: 10 + i * 24), withAttributes: a) }
    }
}
/// Vieleck: Ecken, Kontur, Fläche, Verwischen, Verpixeln, Regler, Rückgängig und alte Objekte.
func vieleck() {
    var paper: NSWindow!
    DispatchQueue.main.sync { paper = NSWindow(contentRect: NSRect(x: 200, y: 200, width: 1000, height: 600), styleMask: [.titled], backing: .buffered, defer: false); paper.contentView = Lines(); paper.isReleasedWhenClosed = false; paper.orderFrontRegardless() }
    let p = Process(); p.executableURL = URL(fileURLWithPath: appPath + "/Contents/MacOS/snppr"); try! p.run(); pid = p.processIdentifier; wait(20) { windows().contains { $0.1 == "snppr" } }; nap(3); close("snppr"); nap(1)
    DispatchQueue.main.sync { paper.orderFrontRegardless() }; let r = place(DispatchQueue.main.sync { paper.contentView! }), pv = "snppr – Aufnahme"
    guard let e = fresh(hist, "png", 15, { key(digit[0], cs); ready(); pick(r) }) else { check(false, "Aufnahme fehlt"); return }
    wait(8) { find(pv, "Bild") != nil }; nap(1); let c = frame(find(pv, "Bild")!), o = CGPoint(x: c.midX - 500, y: c.midY - 300); func P(_ x: Double, _ y: Double) -> CGPoint { CGPoint(x: o.x + x, y: o.y + y) }
    let side = e.deletingPathExtension().appendingPathExtension("notizen"), plain = image(e)
    func notes() -> [[String: Any]] { ((try? Data(contentsOf: side)).flatMap { try? JSONSerialization.jsonObject(with: $0) } as? [String: Any])?["notes"] as? [[String: Any]] ?? [] }
    func tool(_ n: String) { check(press(pv, n), n); nap(0.25) }
    func last() -> [String: Any] { nap(1.5); return notes().last ?? [:] }
    func pts(_ n: [String: Any]) -> [[Double]] { n["pts"] as? [[Double]] ?? [] }
    func num(_ n: [String: Any], _ k: String) -> Double { (n[k] as? NSNumber)?.doubleValue ?? -99 }
    func same(_ a: [[Double]], _ b: [[Double]]) -> Bool { a.count == b.count && zip(a, b).allSatisfy { abs($0[0] - $1[0]) <= 1 && abs($0[1] - $1[1]) <= 1 } }
    func double(_ q: CGPoint) { mouse(.mouseMoved, q); for n in [1, 2] as [Int64] { mouse(.leftMouseDown, q, clicks: n); mouse(.leftMouseUp, q, clicks: n) }; nap(0.3) }

    mouse(.mouseMoved, frame(find(pv, "Strich")!).origin.applying(.init(translationX: 12, y: 12))); nap(0.8); shot("70-erklaerung")
    // Flächen: erste ist Schwarz, dann Verwischen, Verpixeln, Farbe
    tool("Fläche"); shot("71-flaeche"); drag(P(40, 40), P(240, 120)); var n = last()
    check(n["kind"] as? String == "frame" && num(n, "fill") == 0 && num(n, "fillAlpha") == 1 && n["bare"] as? Bool == true, "Erste Fläche ist schwarz ohne Kontur"); check(same(pts(n), [[40, 40], [240, 40], [240, 120], [40, 120]]), "Vier Ecken \(pts(n))"); if let i = image(e) { check(px(i, 41, 41)[0] == 0 && px(i, 238, 118)[0] == 0, "Schwarz bis in die Ecken") }; key(53)
    tool("Fläche"); tool("Verwischen"); drag(P(40, 160), P(240, 260)); n = last(); check(num(n, "fill") == -1, "Verwischen"); key(53)
    tool("Fläche"); tool("Verpixeln"); drag(P(40, 300), P(240, 400)); n = last(); check(num(n, "fill") == -2 && num(n, "grid") == 20, "Verpixeln, Raster \(num(n, "grid"))"); key(53)
    tool("Fläche"); tool("Fläche Bernstein"); drag(P(40, 440), P(240, 540)); n = last(); check(num(n, "fillAlpha") == 0.4 && num(n, "fill") == Double(0xFFB52E), "Farbe hebt mit 40 % hervor"); key(53); shot("72-flaechen")
    if let i = image(e), let q = plain {
        check((50..<230).allSatisfy { px(i, $0, 80)[0] == 0 }, "Schwarz deckt ganz")
        func spread(_ b: NSBitmapImageRep, _ y: Int) -> Int { let l = stride(from: 60, to: 220, by: 1).flatMap { x in stride(from: y, to: y + 60, by: 3).map { px(b, x, $0)[1] } }; return l.max()! - l.min()! }
        log("  Kontrast vorher \(spread(q, 180)), verwischt \(spread(i, 180)), verpixelt \(spread(i, 320))"); check(spread(i, 180) < 110 && spread(i, 320) < 140, "Schrift ist unkenntlich")
        // Innerhalb eines Kästchens ist alles gleich, das Raster beginnt bei 0.
        check(stride(from: 60, to: 220, by: 20).allSatisfy { x in let a = px(i, x + 2, 322); return near(a, px(i, x + 17, 337), 2) && near(a, px(i, x + 10, 330), 2) }, "Kästchen sind einfarbig")
        try? FileManager.default.copyItem(at: e, to: out.appendingPathComponent("73-gespeichert.png"))
    }
    // Ecken: ziehen, mit Umschalt, neue Ecke, löschen
    tool("Form"); tool("Rahmen"); drag(P(400, 100), P(600, 200)); n = last(); check(n["fill"] == nil && n["bare"] as? Bool != true, "Rahmen beginnt ohne Fläche"); shot("74-rahmen")
    drag(P(600, 200), P(660, 240)); n = last(); check(same(pts(n), [[400, 100], [600, 100], [660, 240], [400, 200]]), "Ecke frei verschoben \(pts(n))")
    drag(P(500, 100), P(500, 60)); n = last(); check(same(pts(n), [[400, 100], [500, 60], [600, 100], [660, 240], [400, 200]]), "Neue Ecke herausgezogen \(pts(n))"); shot("75-fuenfeck")
    click(P(400, 150)); n = last(); check(pts(n).count == 6, "Neue Ecke durch Klick (\(pts(n).count))"); key(6, .maskCommand); n = last(); check(pts(n).count == 5, "Rückgängig nimmt sie zurück (\(pts(n).count))")
    click(P(550, 80)); n = last(); log("  gewählt durch Klick auf die Kontur, Ecken \(pts(n).count)"); double(P(500, 60)); n = last(); check(same(pts(n), [[400, 100], [600, 100], [660, 240], [400, 200]]), "Doppelklick löscht die Ecke \(pts(n))")
    // Kontur und Fläche am gewählten Objekt
    tool("Fläche"); tool("Fläche Seegras"); n = last(); check(num(n, "fill") == Double(0x5C9E4A) && num(n, "fillAlpha") == 0.4 && n["bare"] as? Bool != true, "Fläche am Vieleck, Kontur bleibt"); shot("76-gefuellt")
    if let s = find(pv, "Deckkraft der Fläche") { let f = frame(s), u = notes(); drag(CGPoint(x: f.minX + 8 + (f.width - 16) / 3, y: f.midY), CGPoint(x: f.minX + f.width * 0.8, y: f.midY)); n = last(); let v = num(n, "fillAlpha"); check(v > 0.6 && v < 1, "Regler Deckkraft \(v)"); key(6, .maskCommand); n = last(); check(num(n, "fillAlpha") == 0.4 && notes().count == u.count, "Ein Zug ist ein Schritt \(num(n, "fillAlpha"))") } else { check(false, "Regler der Fläche fehlt") }
    key(53); key(53); tool("Auswählen"); click(P(520, 160)); tool("Strich"); shot("77-strich"); tool("Ohne Kontur"); n = last(); check(n["bare"] as? Bool == true, "Kontur abgeschaltet"); key(53)
    tool("Fläche"); tool("Keine Fläche"); n = last(); check(n["fill"] == nil && n["bare"] as? Bool != true, "Ohne Fläche kommt die Kontur zurück"); key(53); key(53)
    // Ohne Fläche nur an der Kontur greifbar
    let was = pts(last()); drag(P(500, 160), P(520, 180)); check(same(pts(last()), was), "Innen nicht greifbar"); drag(P(430, 100), P(440, 110)); check(same(pts(last()), was.map { [$0[0] + 10, $0[1] + 10] }), "An der Kontur greifbar"); key(53)
    // Umschalt: Rechteck bleibt Rechteck
    tool("Form"); tool("Rahmen"); drag(P(720, 100), P(860, 200)); let from = P(860, 200)
    func m(_ t: CGEventType, _ q: CGPoint) { let v = CGEvent(mouseEventSource: src, mouseType: t, mouseCursorPosition: q, mouseButton: .left)!; v.flags = .maskShift; v.post(tap: .cghidEventTap); nap(0.05) }
    m(.leftMouseDown, from); m(.leftMouseDragged, P(880, 220)); m(.leftMouseDragged, P(900, 260)); m(.leftMouseUp, P(900, 260)); n = last(); check(same(pts(n), [[720, 100], [900, 100], [900, 260], [720, 260]]), "Mit Umschalt bleibt es ein Rechteck \(pts(n))")
    shot("78-ende")
    // Objekte aus alten Fassungen
    let old = #"{"crop":[[0,0],[1000,600]],"notes":["# + ["redact", "marker", "frame"].enumerated().map { i, k in #"{"kind":"\#(k)","a":[\#(100 + i * 200),450],"b":[\#(200 + i * 200),520],"text":"","color":16758062,"width":4,"fontSize":22,"font":"","bold":true,"dash":false,"halo":false,"filled":\#(k == "frame"),"shape":0}"# }.joined(separator: ",") + "]}"
    key(53); close(pv); nap(1); try? Data(old.utf8).write(to: side); key(digit[4], cs); nap(2.5)
    if let t = find("snppr – Letzte", e.lastPathComponent) { let f = frame(t); click(CGPoint(x: f.midX, y: f.midY)); check(wait(5) { windows().contains { $0.1.hasPrefix(pv) } }, "Alte Aufnahme geöffnet"); nap(1); shot("79-alt"); key(8, .maskCommand); nap(1.5)
        if let d = NSPasteboard.general.data(forType: .png), let i = NSBitmapImageRep(data: d) { check(px(i, 150, 480)[0] == 0, "Alte Schwärzung bleibt schwarz \(px(i, 150, 480))"); let q = px(i, 350, 446), z = px(i, 350, 519); log("  über dem alten Marker \(q), darin \(z)"); check(z[2] < 200, "Alter Marker ist farbig") } else { check(false, "Kopie fehlt") } } else { check(false, "Kachel fehlt") }
    check(p.isRunning, "snppr läuft noch"); p.terminate()
}
/// Welchen Mauszeiger das System gerade wirklich zeigt, auch wenn ihn ein anderes Programm gesetzt hat.
func cursor() -> String { DispatchQueue.main.sync {
    guard let c = NSCursor.currentSystem else { return "unbekannt" }
    let l: [(String, NSCursor)] = [("Pfeil", .arrow), ("Kreuz", .crosshair), ("Hand", .openHand), ("Faust", .closedHand), ("hoch/runter", .resizeUpDown), ("links/rechts", .resizeLeftRight), ("Text", .iBeam)]
    func ink(_ c: NSCursor) -> Data { var r = NSRect(origin: .zero, size: c.image.size); return c.image.cgImage(forProposedRect: &r, context: nil, hints: nil).flatMap { NSBitmapImageRep(cgImage: $0).representation(using: .png, properties: [:]) } ?? Data() }
    if let h = l.first(where: { ink($0.1) == ink(c) }) { return h.0 }
    let near = l.filter { $0.1.hotSpot == c.hotSpot && $0.1.image.size == c.image.size }.map { $0.0 }
    return near.isEmpty ? "anderer \(c.image.size) \(c.hotSpot)" : near.joined(separator: " oder ")
} }
/// Zeiger beim Weg zwischen Rahmen, Leiste und Größenliste.
func zeiger() {
    let p = Process(); p.executableURL = URL(fileURLWithPath: appPath + "/Contents/MacOS/snppr"); try! p.run(); pid = p.processIdentifier; wait(20) { windows().contains { $0.1 == "snppr" } }; nap(3); close("snppr")
    func P(_ x: Double, _ y: Double) -> CGPoint { CGPoint(x: x, y: y) }
    var here = P(1500, 1000)
    func glide(_ b: CGPoint) { let n = max(6, Int(hypot(b.x - here.x, b.y - here.y) / 12)); for i in 1...n { let k = Double(i) / Double(n); let e = CGEvent(mouseEventSource: src, mouseType: .mouseMoved, mouseCursorPosition: P(here.x + (b.x - here.x) * k, here.y + (b.y - here.y) * k), mouseButton: .left)!; e.post(tap: .cghidEventTap); nap(0.012) }; here = b; nap(0.4) }
    func want(_ s: String, _ w: String) { let c = cursor(); check(c.components(separatedBy: " oder ").contains(w), "Zeiger, \(s): \(c), erwartet \(w)") }
    func at(_ l: String) -> CGPoint? { all(AXUIElementCreateApplication(pid)).first { (attr($0, kAXTitleAttribute) as? String) == l || (attr($0, kAXDescriptionAttribute) as? String) == l }.map(frame).map { P($0.midX, $0.midY) } }
    func press() { mouse(.leftMouseDown, here); mouse(.leftMouseUp, here); nap(0.4) }
    func pull(_ b: CGPoint) { mouse(.leftMouseDown, here); for i in 1...10 { let k = Double(i) / 10; mouse(.leftMouseDragged, P(here.x + (b.x - here.x) * k, here.y + (b.y - here.y) * k)) }; mouse(.leftMouseUp, b); here = b; nap(0.4) }
    glide(P(1400, 1000)); key(digit[0], cs); wait(20) { at("Größe ▾") != nil }; nap(1.2); want("gleich nach dem Öffnen, Maus ruht", "Kreuz"); glide(P(1300, 950)); want("vor dem Aufziehen", "Kreuz")
    guard let size = at("Größe ▾") else { check(false, "Leiste nicht gefunden"); return }
    glide(size); want("Leiste ohne Rahmen", "Pfeil"); glide(P(700, 300)); want("zurück aus der Leiste", "Kreuz"); pull(P(1200, 700))
    glide(P(950, 500)); want("im Rahmen", "Hand"); glide(P(850, 300)); want("obere Kante", "hoch/runter"); glide(size); want("von der Kante in die Leiste", "Pfeil")
    press(); want("Liste geöffnet", "Pfeil"); if let s = at("800 × 600") { glide(s); want("in der Liste", "Pfeil") } else { check(false, "Liste nicht gefunden") }; shot("70-liste")
    glide(P(700, 500)); want("von der Liste an die linke Kante", "links/rechts"); glide(P(850, 450)); want("wieder im Rahmen", "Hand")
    if let s = at("800 × 600") { glide(s); want("zurück in der Liste", "Pfeil"); press(); want("nach der Wahl, Maus ruht", "Kreuz"); glide(P(1500, 600)); want("neue rechte Kante", "links/rechts"); glide(P(1400, 900)); want("neue untere Kante", "hoch/runter"); shot("71-gewaehlt") } else { check(false, "Liste beim zweiten Mal nicht gefunden") }
    key(53); nap(0.6); want("nach Esc", "Pfeil")
    // Liste liegt über dem Rahmen: oben über der oberen Kante, unten über der unteren
    for (n, a, b, inner, edge) in [("oben", P(600, 200), P(1300, 800), P(950, 600), P(600, 500)), ("unten", P(600, 60), P(1300, 850), P(950, 300), P(1300, 300))] {
        glide(P(1500, 950)); key(digit[0], cs); ready(); glide(a); pull(b); glide(inner); want(n + ", im Rahmen", "Hand")
        guard let q = at("Größe ▾") else { check(false, "Leiste nicht gefunden"); continue }; glide(q); want(n + ", Leiste", "Pfeil"); press(); shot("72-" + n)
        for s in ["1280 × 720", "640 × 480", "320 × 240", "1280 × 540", "1600 × 1200", "960 × 600"] { if let z = at(s) { glide(z); want(n + ", Liste über dem Rahmen bei " + s, "Pfeil") } else { check(false, "Liste: \(s) fehlt") } }
        glide(edge); want(n + ", von der Liste an die Kante", "links/rechts"); glide(inner); want(n + ", wieder im Rahmen", "Hand")
        if let z = at("960 × 600") { glide(z); press(); shot("73-" + n); log("  \(n), nach der Wahl, Maus ruht: \(cursor())"); glide(P(1700, 950)); want(n + ", neben allem", "Kreuz") }
        key(53); nap(0.8)
    }
    p.terminate()
}
func vorn() {
    func order() -> [String] { (CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []).filter { $0[kCGWindowLayer as String] as? Int == 0 && ($0[kCGWindowBounds as String] as? [String: Double])?["Height"] ?? 0 > 100 }.map { $0[kCGWindowOwnerName as String] as? String ?? "?" } }
    DispatchQueue.main.sync { _ = app.setActivationPolicy(.accessory) }
    NSWorkspace.shared.open(URL(fileURLWithPath: "/Applications")); nap(4)
    DispatchQueue.main.sync { win.makeKeyAndOrderFront(nil); app.activate(ignoringOtherApps: true) }; nap(1.5)
    let p = Process(); p.executableURL = URL(fileURLWithPath: appPath + "/Contents/MacOS/snppr"); try! p.run(); pid = p.processIdentifier
    wait(20) { windows().contains { $0.1 == "snppr" } }; nap(2); log("  vorher: \(order())"); shot("30-vorher")
    let me = "snppr-tests"; check(order().filter { $0 != "snppr" }.first == me, "Ausgangslage: Testfenster vor dem Finder")
    check(press("snppr", "Bereich oder Fenster"), "Kachel im Hauptfenster"); nap(4); shot("31-auswahl"); log("  in der Auswahl: \(order())")
    check(order().first == me, "Reihenfolge der fremden Fenster bleibt")
    key(53); nap(1.5); shot("32-nach-esc"); log("  nach Esc: \(order())")
    check(windows().contains { $0.1 == "snppr" }, "Hauptfenster nach Esc wieder da"); check(order().filter { $0 != "snppr" }.first == me, "Reihenfolge nach Esc bleibt")
    DispatchQueue.main.sync { win.makeKeyAndOrderFront(nil); app.activate(ignoringOtherApps: true) }; nap(1.5); let before = order(); log("  per Kürzel, vorher: \(before)")
    key(digit[0], cs); ready(); key(53); nap(1.5); let l = order(); log("  per Kürzel, nach Esc: \(l)"); shot("33-kuerzel")
    check(l == before && l.first == me, "Kürzel und Esc: alles liegt wie vorher"); p.terminate()
}
hidpi(); let app = NSApplication.shared; app.setActivationPolicy(.regular)
win.title = "Testfenster"; win.backgroundColor = .windowBackgroundColor; for v in [pattern, block, texts, drop] { win.contentView!.addSubview(v) }; win.makeKeyAndOrderFront(nil); app.activate(ignoringOtherApps: true)
Timer.scheduledTimer(withTimeInterval: 1 / 60, repeats: true) { _ in pattern.needsDisplay = true }
try? FileManager.default.createDirectory(at: out, withIntermediateDirectories: true)
Thread { nap(1.5); run(); log(bad == 0 ? "ALLES OK" : "\(bad) FEHLER"); exit(bad == 0 ? 0 : 1) }.start()
app.run()
