import Cocoa

final class App: NSObject, NSApplicationDelegate, NSMenuDelegate {
    static let shared = App()
    private var item: NSStatusItem!, main: MainWindow!, settings: SettingsWindow?, shelf: Shelf?, bar: RecorderBar?, busy = false

    func applicationDidFinishLaunching(_ n: Notification) {
        replaceOld(); Window.policy(); NSApp.mainMenu = appMenu()
        item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        let i = NSImage(named: "leiste"); i?.isTemplate = true; item.button?.image = i; item.button?.toolTip = "snppr"; item.button?.setAccessibilityLabel("snppr")
        let m = NSMenu(); m.delegate = self; m.autoenablesItems = false; item.menu = m
        Hotkeys.shared.pressed = { [weak self] in self?.run($0, fromUI: false) }; Hotkeys.shared.register()
        main = MainWindow()
        // Beim automatischen Start nach der Anmeldung kein Fenster zeigen.
        let e = NSAppleEventManager.shared().currentAppleEvent, login = e?.eventID == kAEOpenApplication && e?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
        if !login || !Capture.allowed { main.window.present() }
        if Bundle.main.bundlePath.contains("/AppTranslocation/") { _ = alert("snppr bitte zuerst verschieben", "Ziehe snppr in den Ordner „Programme“ und starte es dort. Sonst vergisst macOS die Freigabe für die Bildschirmaufnahme.") }
    }
    /// Läuft noch eine ältere Fassung aus einem anderen Ordner, löst die neue sie ab.
    private func replaceOld() {
        let me = NSRunningApplication.current; guard let id = Bundle.main.bundleIdentifier else { return }
        for a in NSRunningApplication.runningApplications(withBundleIdentifier: id) where a.processIdentifier != me.processIdentifier { a.terminate() }
    }
    func applicationShouldHandleReopen(_ s: NSApplication, hasVisibleWindows f: Bool) -> Bool { if !f { main.window.present() }; return true }
    func applicationShouldTerminate(_ s: NSApplication) -> NSApplication.TerminateReply {
        if let b = bar, b.phase != .ready { _ = alert("Es läuft noch eine Videoaufnahme", "Bitte zuerst beenden."); return .terminateCancel }
        Preview.all.forEach { $0.window.close() }; History.flush(); return .terminateNow
    }
    func restart() {
        let c = NSWorkspace.OpenConfiguration(); c.createsNewApplicationInstance = true
        NSWorkspace.shared.openApplication(at: Bundle.main.bundleURL, configuration: c) { _, _ in DispatchQueue.main.async { NSApp.terminate(nil) } }
    }

    // MARK: Menüs

    func menuNeedsUpdate(_ m: NSMenu) {
        m.removeAllItems()
        if let b = bar { m.addItem(MenuItem(b.phase == .ready ? "Aufnahme starten" : "Aufnahme beenden") { b.toggle() }); m.addItem(.separator()) }
        for c in Command.starters { let i = MenuItem(c.title, c.hotkey) { self.run(c, fromUI: true) }; i.image = NSImage(systemSymbolName: c.symbol, accessibilityDescription: nil); i.isEnabled = bar == nil; m.addItem(i)
            if c == .region, let l = LastArea.saved { let a = MenuItem("Letzten wiederholen: " + l.size, Command.again.hotkey) { self.run(.again, fromUI: true) }; a.indentationLevel = 1; a.isEnabled = bar == nil; m.addItem(a) }
        }
        m.addItem(.separator()); m.addItem(MenuItem("Letzte Aufnahmen", Command.shelf.hotkey) { self.showShelf() }); m.addItem(MenuItem("snppr öffnen") { self.main.window.present() }); m.addItem(MenuItem("Einstellungen …") { self.showSettings() })
        m.addItem(MenuItem("Webseite snppr.de") { NSWorkspace.shared.open(Theme.website) }); m.addItem(.separator()); m.addItem(MenuItem("snppr beenden") { NSApp.terminate(nil) })
    }
    private func appMenu() -> NSMenu {
        let bar = NSMenu(); func sub(_ t: String, _ l: [NSMenuItem]) { let i = NSMenuItem(), m = NSMenu(title: t); l.forEach(m.addItem); i.submenu = m; bar.addItem(i) }
        func std(_ t: String, _ a: Selector, _ k: String, _ mods: NSEvent.ModifierFlags = .command) -> NSMenuItem { let i = NSMenuItem(title: t, action: a, keyEquivalent: k); i.keyEquivalentModifierMask = mods; return i }
        let set = NSMenuItem(title: "Einstellungen …", action: #selector(showSettings), keyEquivalent: ","); set.target = self
        let web = NSMenuItem(title: "Webseite snppr.de", action: #selector(website), keyEquivalent: ""); web.target = self
        sub("snppr", [std("Über snppr", #selector(NSApplication.orderFrontStandardAboutPanel(_:)), ""), set, web, .separator(), std("snppr ausblenden", #selector(NSApplication.hide(_:)), "h"), .separator(), std("snppr beenden", #selector(NSApplication.terminate(_:)), "q")])
        sub("Ablage", [std("Speichern …", #selector(Canvas.saveDocument(_:)), "s"), std("Fenster schließen", #selector(NSWindow.performClose(_:)), "w")])
        sub("Bearbeiten", [std("Rückgängig", #selector(Canvas.undo(_:)), "z"), std("Wiederholen", #selector(Canvas.redo(_:)), "z", [.command, .shift]), .separator(), std("Ausschneiden", #selector(NSText.cut(_:)), "x"), std("Kopieren", #selector(NSText.copy(_:)), "c"), std("Einsetzen", #selector(NSText.paste(_:)), "v"), std("Verdoppeln", #selector(Canvas.duplicate(_:)), "d"), std("Alles auswählen", #selector(NSText.selectAll(_:)), "a")])
        sub("Fenster", [std("Im Dock ablegen", #selector(NSWindow.performMiniaturize(_:)), "m")])
        return bar
    }
    @objc private func website() { NSWorkspace.shared.open(Theme.website) }
    @objc func showSettings() { if settings == nil { settings = SettingsWindow() }; settings!.build(); settings!.window.present() }
    func showShelf() { if shelf == nil { shelf = Shelf() }; shelf!.show() }
    func keysChanged() { main?.build() }

    // MARK: Ablauf der Aufnahmen

    func run(_ c: Command, fromUI: Bool) {
        if c == .video, let b = bar { b.toggle(); return }
        if c == .pause { bar?.togglePause(); return }
        if busy || Overlay.active || bar != nil { return }
        if c == .shelf { showShelf(); return }
        if !Capture.allowed { CGRequestScreenCaptureAccess(); main.window.present(); return }
        busy = true; Toast.hide(); let active = NSApp.isActive, hidden = [main.window, settings?.window, shelf?.window].compactMap { $0 }.filter { $0.isVisible }
        // Je Fenster merken, welches direkt davor lag, damit es nach einem Abbruch wieder an derselben Stelle steht.
        let ids = Capture.windows().map { Int($0.id) }, above = hidden.map { w in ids.firstIndex(of: w.windowNumber).flatMap { $0 > 0 ? ids[$0 - 1] : nil } }
        hidden.forEach { $0.orderOut(nil) }
        if active && !hidden.isEmpty && Preview.all.isEmpty { yield() }
        DispatchQueue.main.asyncAfter(deadline: .now() + (fromUI || !hidden.isEmpty ? 0.3 : 0)) { self.take(c) { got in
            // Abgebrochen: alles wieder so hinstellen wie vorher. Nach einer Aufnahme bleibt das Hauptfenster weg.
            for (w, a) in zip(hidden, above) where !got || w !== self.main.window { if let a = a, !active { w.order(.below, relativeTo: a) } else { w.orderFront(nil) } }
            if !got && active && !hidden.isEmpty { NSApp.activate(ignoringOtherApps: true); hidden[0].makeKey() }
            Window.open.removeAll { !$0.isVisible && !$0.isMiniaturized }; Window.policy(); self.busy = false
        } }
    }
    /// Von snppr aus gestartet: das Programm nach vorn lassen, dessen Fenster ohnehin oben liegt. NSApp.hide taugt dafür nicht:
    /// macOS holt dann die zuletzt benutzte normale App mit allen Fenstern nach vorn, etwa vor „Über diesen Mac“.
    private func yield() {
        let me = NSRunningApplication.current
        guard let w = Capture.windows().first(where: { $0.layer == 0 && $0.pid != me.processIdentifier }), let a = NSRunningApplication(processIdentifier: w.pid) else { return }
        if #available(macOS 14.0, *) { NSApp.yieldActivation(to: a); a.activate(from: me, options: []) } else { a.activate(options: [.activateIgnoringOtherApps]) }
    }
    private func take(_ c: Command, _ after: @escaping (Bool) -> Void) {
        switch c {
        case .screen:
            Task { @MainActor in do { taken(try await Capture.screen(NSScreen.underMouse)); after(true) } catch { failed(error); after(false) } }
        case .again:
            guard let l = LastArea.saved else { failed(Problem("Es gibt noch keinen letzten Bereich. Bitte einmal einen auswählen.")); after(false); return }
            let s = NSScreen.screens.first { $0.uuid == l.screen } ?? NSScreen.underMouse
            Task { @MainActor in
                do { let i = try await Capture.screen(s); guard let r = l.rect(s.frame.size, i.scale) else { throw Problem(LastArea.problem(l.w, l.h, s.frame.size, i.scale) ?? "") }; self.taken(try self.cut(i, r)); after(true) } catch { self.failed(error); after(false) }
            }
        case .region, .text:
            Overlay.pick(c == .text ? .text : .region) { p in
                guard let p = p else { after(false); return }
                Task { @MainActor in
                    do { let s = try await self.shot(p); if c == .text { Ocr.copy(s.image) } else { self.taken(s) }; after(true) } catch { self.failed(error); after(false) }
                }
            }
        case .video:
            Overlay.pick(.video) { p in
                guard let p = p else { after(false); return }
                self.bar = RecorderBar(p) { r in self.bar = nil; if let r = r { _ = VideoDone(r); NotificationCenter.default.post(name: History.changed, object: nil) }; after(r != nil) }
                self.busy = false
            }
        default: after(false)
        }
    }
    private func shot(_ p: Pick) async throws -> Shot {
        switch p {
        case .screen(_, let s): return s
        case .rect(_, let r, let s): return try cut(s, r)
        case .window(let w, let scr, let s):
            // Menüs verschwinden beim Auswählen, sie kommen deshalb aus dem eingefrorenen Bild.
            if w.layer == 0, let one = try? await Capture.window(w) { return one }
            return try cut(s, w.frame.offsetBy(dx: -scr.top.minX, dy: -scr.top.minY))
        }
    }
    private func cut(_ s: Shot, _ r: CGRect) throws -> Shot {
        let k = s.scale, x = (r.minX * k).rounded(), y = (r.minY * k).rounded(), q = CGRect(x: x, y: y, width: (r.maxX * k).rounded() - x, height: (r.maxY * k).rounded() - y)
        guard let i = s.image.cropping(to: q) else { throw Problem("Der Ausschnitt liegt außerhalb des Bildschirms.") }
        return Shot(image: i, scale: k)
    }
    private func taken(_ s: Shot) { let e = History.add(s); if Settings.autoCopy { Clip.image(s) }; Preview.show(s, e) }
    func failed(_ e: Error) { NSLog("snppr: %@", "\(e)"); _ = alert("Das hat nicht geklappt", e.localizedDescription) }
}

let app = NSApplication.shared
app.delegate = App.shared
app.run()
