import Cocoa
import Vision

/// Texterkennung von macOS, läuft nur auf diesem Rechner.
enum Ocr {
    static func read(_ i: CGImage, _ done: @escaping (Result<String, Error>) -> Void) {
        DispatchQueue.global(qos: .userInitiated).async {
            let r = Result { () -> String in
                let q = VNRecognizeTextRequest(); q.recognitionLevel = .accurate; q.usesLanguageCorrection = true
                let have = (try? q.supportedRecognitionLanguages()) ?? []; let want = ["de-DE", "en-US"].filter(have.contains); if !want.isEmpty { q.recognitionLanguages = want }
                // Kleine Ausschnitte vergrößern, sonst übersieht die Erkennung einzelne Wörter.
                var img = i; let k = i.height < 200 ? 3 : i.height < 500 ? 2 : 1
                if k > 1, let b = ImageOut.draw(i.width * k, i.height * k, opaque: true, { c in c.interpolationQuality = .high; ImageOut.put(i, CGRect(x: 0, y: 0, width: i.width * k, height: i.height * k), c) }) { img = b }
                try VNImageRequestHandler(cgImage: img).perform([q])
                return lines((q.results ?? []).compactMap { o in o.topCandidates(1).first.map { ($0.string, o.boundingBox) } })
            }
            DispatchQueue.main.async { done(r) }
        }
    }
    /// Fundstücke nach Zeilen ordnen; was nebeneinander steht, kommt in dieselbe Zeile.
    static func lines(_ l: [(String, CGRect)]) -> String {
        var rows: [[(String, CGRect)]] = []
        for p in l.sorted(by: { $0.1.midY > $1.1.midY }) {
            if let r = rows.last?.first?.1, abs(r.midY - p.1.midY) < min(r.height, p.1.height) * 0.5 { rows[rows.count - 1].append(p) } else { rows.append([p]) }
        }
        return rows.map { $0.sorted { $0.1.minX < $1.1.minX }.map { $0.0 }.joined(separator: "  ") }.joined(separator: "\n")
    }
    static func copy(_ i: CGImage, _ then: ((String) -> Void)? = nil) {
        read(i) { r in
            switch r {
            case .success(let s) where !s.isEmpty:
                Clip.text(s); then?("Text kopiert, \(s.count) Zeichen."); if then == nil { Toast.show("Text kopiert", s) }
            case .success: then?("Kein Text gefunden."); if then == nil { Toast.show("Kein Text gefunden", "Im gewählten Bereich hat macOS keine Schrift erkannt.") }
            case .failure(let e): then?("Texterkennung fehlgeschlagen: " + e.localizedDescription); if then == nil { App.shared.failed(e) }
            }
        }
    }
}

/// Kleine Meldung oben rechts, verschwindet von selbst. Braucht keine Mitteilungsfreigabe.
final class Toast {
    private static var panel: NSPanel?, gone: DispatchWorkItem?
    static func show(_ title: String, _ text: String) {
        gone?.cancel(); panel?.orderOut(nil)
        let s = NSScreen.underMouse.visibleFrame, r = NSRect(x: s.maxX - 356, y: s.maxY - 118, width: 340, height: 102)
        let p = NSPanel(contentRect: r, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        p.level = .statusBar; p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = true; p.hidesOnDeactivate = false; p.isReleasedWhenClosed = false; p.appearance = NSAppearance(named: .aqua); p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        let v = ColorView(Theme.card, border: Theme.line, radius: 12); v.frame = NSRect(origin: .zero, size: r.size)
        let t = Theme.label(title, 13, .semibold); t.frame = NSRect(x: 14, y: 10, width: 312, height: 18)
        let b = Theme.wrapping(text); b.maximumNumberOfLines = 4; b.cell?.truncatesLastVisibleLine = true; b.frame = NSRect(x: 14, y: 30, width: 312, height: 62)
        v.addSubview(t); v.addSubview(b); p.contentView = v; p.orderFrontRegardless(); panel = p
        let w = DispatchWorkItem { p.orderOut(nil) }; gone = w; DispatchQueue.main.asyncAfter(deadline: .now() + 4, execute: w)
    }
    static func hide() { panel?.orderOut(nil) }
}
