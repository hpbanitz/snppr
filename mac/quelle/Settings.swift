import Cocoa
import Carbon.HIToolbox
import ServiceManagement

enum Command: Int, CaseIterable {
    case region = 1, screen, text, video, pause, shelf
    var title: String { ["Bereich oder Fenster", "Ganzer Bildschirm", "Text kopieren", "Video", "Video: Pause/Weiter", "Letzte Aufnahmen"][rawValue - 1] }
    var key: String { ["Bereich", "Bildschirm", "Text", "Video", "VideoPause", "Verlauf"][rawValue - 1] }
    var hint: String { ["Rechteck aufziehen oder ein Fenster anklicken", "Der Bildschirm, auf dem der Mauszeiger steht", "Bereich aufziehen, Schrift im Bild wird zu Text", "Bereich, Fenster oder Bildschirm als MP4", "", ""][rawValue - 1] }
    var symbol: String { ["viewfinder", "display", "text.viewfinder", "video", "pause", "clock.arrow.circlepath"][rawValue - 1] }
    /// Befehle, die als Kachel und Menüpunkt für eine neue Aufnahme erscheinen.
    static let starters: [Command] = [.region, .screen, .text, .video]
    /// Ctrl+Umschalt+Ziffer: frei bei Apple (Cmd+Umschalt+3/4/5) und bei der Browsererweiterung (Alt+Umschalt+Buchstabe).
    var standard: Hotkey {
        let m: NSEvent.ModifierFlags = [.control, .shift]
        switch self {
        case .region: return Hotkey(code: kVK_ANSI_1, mods: m)
        case .screen: return Hotkey(code: kVK_ANSI_2, mods: m)
        case .text: return Hotkey(code: kVK_ANSI_3, mods: m)
        case .video: return Hotkey(code: kVK_ANSI_4, mods: m)
        case .shelf: return Hotkey(code: kVK_ANSI_5, mods: m)
        case .pause: return .none
        }
    }
    var hotkey: Hotkey {
        get { Settings.string("Kürzel." + key).map { Hotkey(saved: $0) } ?? standard }
        nonmutating set { Settings.set("Kürzel." + key, newValue.saved) }
    }
}

struct Hotkey: Equatable {
    var code: Int, mods: NSEvent.ModifierFlags
    static let none = Hotkey(code: -1, mods: [])
    static let relevant: NSEvent.ModifierFlags = [.command, .option, .control, .shift]
    init(code: Int, mods: NSEvent.ModifierFlags) { self.code = code; self.mods = mods.intersection(Hotkey.relevant) }
    init(saved: String) {
        let p = saved.split(separator: ",").compactMap { Int($0) }
        if p.count == 2 { self.init(code: p[0], mods: NSEvent.ModifierFlags(rawValue: UInt(max(0, p[1])))) } else { self = .none }
    }
    var saved: String { code < 0 ? "" : "\(code),\(mods.rawValue)" }
    static func == (a: Hotkey, b: Hotkey) -> Bool { a.code == b.code && a.mods.rawValue == b.mods.rawValue }

    private static let functionKeys = [kVK_F1, kVK_F2, kVK_F3, kVK_F4, kVK_F5, kVK_F6, kVK_F7, kVK_F8, kVK_F9, kVK_F10, kVK_F11, kVK_F12, kVK_F13, kVK_F14, kVK_F15, kVK_F16, kVK_F17, kVK_F18, kVK_F19, kVK_F20]
    /// Kürzel gelten überall, deshalb nur Kombinationen, die beim Schreiben nicht stören.
    var allowed: Bool { Hotkey.functionKeys.contains(code) || !mods.intersection([.command, .control]).isEmpty }

    var label: String {
        if code < 0 { return "" }
        return (mods.contains(.control) ? "⌃" : "") + (mods.contains(.option) ? "⌥" : "") + (mods.contains(.shift) ? "⇧" : "") + (mods.contains(.command) ? "⌘" : "") + Hotkey.name(code)
    }
    static func name(_ code: Int) -> String {
        if let i = functionKeys.firstIndex(of: code) { return "F\(i + 1)" }
        let fixed = [kVK_Space: "Leertaste", kVK_Return: "↩", kVK_Tab: "⇥", kVK_Delete: "⌫", kVK_ForwardDelete: "⌦", kVK_Escape: "⎋", kVK_LeftArrow: "←", kVK_RightArrow: "→", kVK_UpArrow: "↑", kVK_DownArrow: "↓", kVK_Home: "↖", kVK_End: "↘", kVK_PageUp: "⇞", kVK_PageDown: "⇟", kVK_ANSI_KeypadEnter: "⌅"]
        if let s = fixed[code] { return s }
        // Beschriftung nach der eingestellten Tastatur, damit Z und Y auf deutschen Tastaturen stimmen.
        guard let src = TISCopyCurrentASCIICapableKeyboardLayoutInputSource()?.takeRetainedValue(), let p = TISGetInputSourceProperty(src, kTISPropertyUnicodeKeyLayoutData) else { return "Taste \(code)" }
        let data = Unmanaged<CFData>.fromOpaque(p).takeUnretainedValue() as Data
        var dead: UInt32 = 0, n = 0, chars = [UniChar](repeating: 0, count: 4)
        let ok = data.withUnsafeBytes { b in UCKeyTranslate(b.bindMemory(to: UCKeyboardLayout.self).baseAddress!, UInt16(code), UInt16(kUCKeyActionDisplay), 0, UInt32(LMGetKbdType()), OptionBits(kUCKeyTranslateNoDeadKeysMask), &dead, 4, &n, &chars) }
        return ok == noErr && n > 0 ? String(utf16CodeUnits: chars, count: n).uppercased() : "Taste \(code)"
    }
}

enum Settings {
    private static let d = UserDefaults.standard
    static func string(_ k: String) -> String? { d.string(forKey: k) }
    static func set(_ k: String, _ v: Any?) { d.set(v, forKey: k) }
    static func bool(_ k: String, _ def: Bool) -> Bool { d.object(forKey: k) == nil ? def : d.bool(forKey: k) }
    static func data(_ k: String) -> Data? { d.data(forKey: k) }

    /// Systemton ist von Haus aus an, das Mikrofon schaltet nur der Nutzer ein.
    static var systemAudio: Bool { get { bool("Systemton", true) } set { set("Systemton", newValue) } }
    static var microphone: Bool { get { bool("Mikrofon", false) } set { set("Mikrofon", newValue) } }
    static var countdown: Bool { get { bool("Countdown", true) } set { set("Countdown", newValue) } }
    static var dock: Bool { get { bool("Dock", true) } set { set("Dock", newValue) } }
    static var autoCopy: Bool { get { bool("Autokopie", false) } set { set("Autokopie", newValue) } }

    private static func folder(_ key: String, _ dir: FileManager.SearchPathDirectory) -> URL {
        if let s = string(key), !s.isEmpty { return URL(fileURLWithPath: s) }
        return FileManager.default.urls(for: dir, in: .userDomainMask)[0].appendingPathComponent("snppr")
    }
    static var imageFolder: URL { get { folder("Bilderordner", .picturesDirectory) } set { set("Bilderordner", newValue.path) } }
    static var videoFolder: URL { get { folder("Videoordner", .moviesDirectory) } set { set("Videoordner", newValue.path) } }

    static var autostart: Bool { SMAppService.mainApp.status == .enabled }
    static func setAutostart(_ on: Bool) throws { if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } }
}

/// Systemweite Kürzel. Dieser Weg braucht keine Freigabe durch macOS.
final class Hotkeys {
    static let shared = Hotkeys()
    var pressed: ((Command) -> Void)?
    private(set) var conflicts = Set<Command>()
    private var refs: [EventHotKeyRef] = []
    private init() {
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, event, _ in
            var id = EventHotKeyID()
            GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil, MemoryLayout<EventHotKeyID>.size, nil, &id)
            if let c = Command(rawValue: Int(id.id)) { DispatchQueue.main.async { Hotkeys.shared.pressed?(c) } }
            return noErr
        }, 1, &spec, nil, nil)
    }
    func register() {
        unregister(); conflicts = []
        for c in Command.allCases {
            let h = c.hotkey; if h.code < 0 { continue }
            var m = 0
            if h.mods.contains(.command) { m |= cmdKey }; if h.mods.contains(.option) { m |= optionKey }
            if h.mods.contains(.control) { m |= controlKey }; if h.mods.contains(.shift) { m |= shiftKey }
            var ref: EventHotKeyRef?
            let r = RegisterEventHotKey(UInt32(h.code), UInt32(m), EventHotKeyID(signature: 0x736E7070, id: UInt32(c.rawValue)), GetApplicationEventTarget(), 0, &ref)
            if r == noErr, let ref = ref { refs.append(ref) } else { conflicts.insert(c) }
        }
    }
    func unregister() { refs.forEach { UnregisterEventHotKey($0) }; refs = [] }
}
