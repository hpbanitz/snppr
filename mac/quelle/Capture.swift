import Cocoa
import ScreenCaptureKit

/// Aufgenommenes Bild; scale = Bildpunkte je Punkt (2 auf Retina-Bildschirmen).
struct Shot { var image: CGImage; var scale: CGFloat }

extension NSScreen {
    var displayID: CGDirectDisplayID { (deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value ?? CGMainDisplayID() }
    /// Bleibt anders als displayID auch nach Neustart und Grafikwechsel gleich.
    var uuid: String { CGDisplayCreateUUIDFromDisplayID(displayID).map { CFUUIDCreateString(nil, $0.takeRetainedValue()) as String } ?? "" }
    static var underMouse: NSScreen { let p = NSEvent.mouseLocation; return screens.first { NSMouseInRect(p, $0.frame, false) } ?? main ?? screens[0] }
    /// Lage in den Koordinaten der Aufnahme: Ursprung oben links am Hauptbildschirm.
    var top: CGRect { NSScreen.flip(frame) }
    static func flip(_ r: CGRect) -> CGRect { CGRect(x: r.minX, y: (screens.first?.frame.maxY ?? 0) - r.maxY, width: r.width, height: r.height) }
}

struct OpenWindow { var id: CGWindowID; var frame: CGRect; var layer: Int; var owner: String; var pid: pid_t }

enum Capture {
    static var allowed: Bool { CGPreflightScreenCaptureAccess() }

    static func openSettings(_ pane: String) {
        if let u = URL(string: "x-apple.systempreferences:com.apple.preference.security?" + pane) { NSWorkspace.shared.open(u) }
    }

    /// Fenster von vorn nach hinten, ohne Dock, Menüleiste und Schreibtisch.
    static func windows() -> [OpenWindow] {
        let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
        return list.compactMap { w in
            guard let id = w[kCGWindowNumber as String] as? CGWindowID, let b = w[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: b) else { return nil }
            let layer = w[kCGWindowLayer as String] as? Int ?? 0, alpha = w[kCGWindowAlpha as String] as? Double ?? 1
            guard [0, 3, 8, 101].contains(layer), alpha > 0.05, r.width >= 24, r.height >= 20 else { return nil }
            return OpenWindow(id: id, frame: r, layer: layer, owner: w[kCGWindowOwnerName as String] as? String ?? "", pid: w[kCGWindowOwnerPID as String] as? pid_t ?? 0)
        }
    }

    static func screen(_ s: NSScreen) async throws -> Shot {
        let id = s.displayID, k = s.backingScaleFactor, f = s.frame
        if #available(macOS 14.0, *) {
            let c = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
            guard let d = c.displays.first(where: { $0.displayID == id }) else { throw Problem("Der Bildschirm ist nicht mehr angeschlossen.") }
            let conf = SCStreamConfiguration(); conf.width = Int(f.width * k); conf.height = Int(f.height * k); conf.showsCursor = false; conf.captureResolution = .best; conf.colorSpaceName = CGColorSpace.sRGB
            return Shot(image: try await SCScreenshotManager.captureImage(contentFilter: SCContentFilter(display: d, excludingWindows: []), configuration: conf), scale: k)
        }
        guard let i = CGDisplayCreateImage(id) else { throw Problem("macOS hat kein Bild geliefert.") }
        return Shot(image: ImageOut.srgb(i), scale: CGFloat(i.width) / f.width)
    }

    /// Das Fenster allein, auch wenn etwas davor liegt, mit durchsichtigen Ecken und ohne Schatten.
    static func window(_ w: OpenWindow) async throws -> Shot {
        if #available(macOS 14.0, *) {
            let c = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
            guard let sw = c.windows.first(where: { $0.windowID == w.id }) else { throw Problem("Das Fenster ist nicht mehr da.") }
            let filter = SCContentFilter(desktopIndependentWindow: sw), k = CGFloat(filter.pointPixelScale), conf = SCStreamConfiguration()
            conf.width = Int(filter.contentRect.width * k); conf.height = Int(filter.contentRect.height * k); conf.showsCursor = false; conf.ignoreShadowsSingleWindow = true; conf.captureResolution = .best; conf.colorSpaceName = CGColorSpace.sRGB
            return Shot(image: try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: conf), scale: k)
        }
        guard let i = CGWindowListCreateImage(.null, .optionIncludingWindow, w.id, [.boundsIgnoreFraming, .bestResolution]) else { throw Problem("macOS hat kein Bild geliefert.") }
        return Shot(image: ImageOut.srgb(i), scale: CGFloat(i.width) / w.frame.width)
    }
}

struct Problem: LocalizedError { let text: String; init(_ t: String) { text = t }; var errorDescription: String? { text } }
