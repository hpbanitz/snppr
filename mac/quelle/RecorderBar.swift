import Cocoa
import AVFoundation

/// Steuerleiste und Rahmen einer Videoaufnahme. Beides ist im Film nicht zu sehen.
final class RecorderBar {
    enum Phase { case ready, preparing, counting, running, paused, finishing }
    private(set) var phase = Phase.ready { didSet { if phase != oldValue { build() } } }
    private let source: Recorder.Source, screen: NSScreen, area: CGRect      // area: globale Punkte, Ursprung oben links
    private let panel: NSPanel, frame: NSPanel, view = ColorView(Theme.card, border: Theme.line, radius: 12)
    private var recorder: Recorder?, timer: Timer?, time = Theme.label("", 14, .semibold), count = 0
    private let done: (Recorder.Result?) -> Void

    init(_ pick: Pick, _ done: @escaping (Recorder.Result?) -> Void) {
        self.done = done
        switch pick {
        case .rect(let s, let r, _): source = .rect(s, r); screen = s; area = r.offsetBy(dx: s.top.minX, dy: s.top.minY)
        case .window(let w, let s, _): source = .window(w); screen = s; area = w.frame
        case .screen(let s, _): source = .screen(s); screen = s; area = s.top
        }
        func make(_ r: NSRect) -> NSPanel {
            let p = NSPanel(contentRect: r, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
            p.level = .statusBar; p.isOpaque = false; p.backgroundColor = .clear; p.hidesOnDeactivate = false; p.isReleasedWhenClosed = false; p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]; p.appearance = NSAppearance(named: .aqua); return p
        }
        frame = make(NSScreen.flip(area).insetBy(dx: -4, dy: -4)); frame.ignoresMouseEvents = true
        let edge = EdgeView(); frame.contentView = edge
        panel = make(NSRect(x: 0, y: 0, width: 500, height: 52)); panel.hasShadow = true; panel.isMovableByWindowBackground = true; panel.title = "snppr Aufnahme"; panel.contentView = view
        if case .rect = source { frame.orderFrontRegardless() }
        if case .window(let w) = source { NSRunningApplication(processIdentifier: w.pid)?.activate(options: []) }
        build()
    }

    private func build() {
        view.subviews.forEach { $0.removeFromSuperview() }
        let row = NSStackView(); row.orientation = .horizontal; row.spacing = 8; row.translatesAutoresizingMaskIntoConstraints = false
        func add(_ v: NSView) { row.addArrangedSubview(v) }
        switch phase {
        case .ready:
            add(toggle("Systemton", "speaker.wave.2", Settings.systemAudio, 140) { Settings.systemAudio.toggle(); self.build() })
            add(toggle("Mikrofon", "mic", Settings.microphone, 132) { self.microphone() })
            add(Button("Aufnahme starten", "record.circle", .primary) { self.begin() })
            add(Button("Abbrechen") { self.abort() })
        case .preparing: time.stringValue = "Wird vorbereitet …"; add(time); add(Button("Abbrechen") { self.abort() })
        case .counting: add(time); add(Button("Abbrechen") { self.abort() })
        case .running, .paused:
            let dot = ColorView(phase == .running ? Theme.red : Theme.amber, radius: 6); dot.translatesAutoresizingMaskIntoConstraints = false
            dot.widthAnchor.constraint(equalToConstant: 12).isActive = true; dot.heightAnchor.constraint(equalToConstant: 12).isActive = true; add(dot); add(time)
            time.font = .monospacedDigitSystemFont(ofSize: 14, weight: .semibold)
            add(Button(phase == .running ? "Pause" : "Weiter", phase == .running ? "pause.fill" : "play.fill") { self.togglePause() })
            add(Button("Beenden", "stop.fill", .primary) { self.stop() })
        case .finishing: time.stringValue = "Video wird gespeichert …"; add(time)
        }
        view.addSubview(row)
        NSLayoutConstraint.activate([row.leadingAnchor.constraint(equalTo: view.leadingAnchor, constant: 12), row.centerYAnchor.constraint(equalTo: view.centerYAnchor)])
        row.layoutSubtreeIfNeeded(); let w = row.fittingSize.width + 24, f = NSScreen.flip(area), v = screen.visibleFrame
        // Unter den Ausschnitt, sonst darüber, sonst unten in den Bildschirm.
        var y = f.minY - 64; if y < v.minY + 4 { y = f.maxY + 12 }; if y + 52 > v.maxY - 4 { y = v.minY + 24 }
        let mid = panel.isVisible ? panel.frame.midX : f.midX; if panel.isVisible { y = panel.frame.minY }
        panel.setFrame(NSRect(x: max(v.minX + 8, min(v.maxX - w - 8, mid - w / 2)), y: y, width: w, height: 52), display: true); panel.orderFrontRegardless()
    }
    private func toggle(_ t: String, _ s: String, _ on: Bool, _ w: CGFloat, _ f: @escaping () -> Void) -> Button {
        let b = Button("\(t) \(on ? "an" : "aus")", on ? s : s + ".slash", .normal, width: w, run: f); b.on = on; return b
    }
    private func microphone() {
        if Settings.microphone { Settings.microphone = false; build(); return }
        AVCaptureDevice.requestAccess(for: .audio) { ok in
            DispatchQueue.main.async {
                if ok { Settings.microphone = true; self.build(); return }
                if alert("Das Mikrofon ist für snppr gesperrt", "Freigeben unter Systemeinstellungen, Datenschutz & Sicherheit, Mikrofon.", ["Einstellungen öffnen", "Abbrechen"]) == 0 { Capture.openSettings("Privacy_Microphone") }
            }
        }
    }

    func toggle() { switch phase { case .ready: begin(); case .running, .paused: stop(); case .counting: abort(); default: break } }
    func togglePause() {
        if phase == .running { recorder?.pause(); phase = .paused } else if phase == .paused { recorder?.resume(); phase = .running }
        tick()
    }
    private func begin() {
        phase = .preparing; let r = Recorder(); recorder = r; r.ended = { [weak self] in self?.stop() }
        let hide = [panel, frame].filter { $0.isVisible }.map { CGWindowID($0.windowNumber) }
        Task { @MainActor in
            do {
                try await r.prepare(source, systemAudio: Settings.systemAudio, microphone: Settings.microphone, hide: hide)
                guard recorder === r, phase == .preparing else { return }
                if Settings.countdown { count = 3; time.stringValue = "Start in 3"; phase = .counting; timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in self?.down() } } else { go() }
            } catch {
                await r.cancel(); if recorder !== r { return }
                recorder = nil; close(); done(nil); App.shared.failed(error)
            }
        }
    }
    private func down() { count -= 1; if count > 0 { time.stringValue = "Start in \(count)" } else { timer?.invalidate(); go() } }
    private func go() {
        recorder?.start(); time.stringValue = "0:00"; phase = .running
        timer = Timer.scheduledTimer(withTimeInterval: 0.2, repeats: true) { [weak self] _ in self?.tick() }
    }
    private func tick() { if let s = recorder?.seconds { let i = Int(s); time.stringValue = String(format: "%d:%02d", i / 60, i % 60) } }
    func stop() {
        guard phase == .running || phase == .paused, let r = recorder else { return }
        timer?.invalidate(); phase = .finishing
        Task { @MainActor in
            do { let x = try await r.finish(); close(); done(x) } catch { close(); done(nil); App.shared.failed(error) }
        }
    }
    private func abort() {
        timer?.invalidate(); let r = recorder; recorder = nil; close(); done(nil)
        if let r = r { Task { await r.cancel() } }
    }
    private func close() { panel.orderOut(nil); frame.orderOut(nil) }

    final class EdgeView: NSView {
        override func draw(_ dirtyRect: NSRect) { let p = NSBezierPath(rect: bounds.insetBy(dx: 2, dy: 2)); p.lineWidth = 3; Theme.red.setStroke(); p.stroke() }
    }
}
