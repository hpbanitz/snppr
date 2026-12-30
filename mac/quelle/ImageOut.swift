import Cocoa
import UniformTypeIdentifiers

enum ImageOut {
    static let rgb = CGColorSpace(name: CGColorSpace.sRGB)!

    /// Zeichnet in ein neues Bild, Ursprung oben links.
    static func draw(_ w: Int, _ h: Int, opaque: Bool = false, _ paint: (CGContext) -> Void) -> CGImage? {
        guard let c = CGContext(data: nil, width: max(1, w), height: max(1, h), bitsPerComponent: 8, bytesPerRow: 0, space: rgb, bitmapInfo: (opaque ? CGImageAlphaInfo.noneSkipLast : .premultipliedLast).rawValue) else { return nil }
        if opaque { c.setFillColor(.white); c.fill(CGRect(x: 0, y: 0, width: w, height: h)) }
        c.translateBy(x: 0, y: CGFloat(h)); c.scaleBy(x: 1, y: -1)
        NSGraphicsContext.saveGraphicsState(); NSGraphicsContext.current = NSGraphicsContext(cgContext: c, flipped: true)
        paint(c); NSGraphicsContext.restoreGraphicsState()
        return c.makeImage()
    }
    /// Bild aufrecht in eine Fläche mit Ursprung oben links zeichnen.
    static func put(_ i: CGImage, _ r: CGRect, _ c: CGContext) {
        c.saveGState(); c.translateBy(x: r.minX, y: r.maxY); c.scaleBy(x: 1, y: -1); c.draw(i, in: CGRect(origin: .zero, size: r.size)); c.restoreGState()
    }
    /// Bilder immer in sRGB weitergeben: In den Farben des eigenen Bildschirms sähen sie anderswo verfälscht aus.
    static func srgb(_ i: CGImage) -> CGImage { draw(i.width, i.height) { put(i, CGRect(x: 0, y: 0, width: i.width, height: i.height), $0) } ?? i }
    static func render(_ i: CGImage, _ notes: [Note], opaque: Bool = false) -> CGImage {
        if notes.isEmpty && !opaque { return i }
        return draw(i.width, i.height, opaque: opaque) { c in put(i, CGRect(x: 0, y: 0, width: i.width, height: i.height), c); notes.forEach { $0.paint(c, i) } } ?? i
    }

    static func data(_ i: CGImage, _ type: UTType, scale: CGFloat, quality: CGFloat = 0.92) -> Data? {
        let d = NSMutableData(); guard let t = CGImageDestinationCreateWithData(d, type.identifier as CFString, 1, nil) else { return nil }
        CGImageDestinationAddImage(t, i, [kCGImagePropertyDPIWidth: 72 * scale, kCGImagePropertyDPIHeight: 72 * scale, kCGImageDestinationLossyCompressionQuality: quality] as CFDictionary)
        return CGImageDestinationFinalize(t) ? d as Data : nil
    }
    static func write(_ s: Shot, _ url: URL, _ format: Format) throws {
        let d: Data?
        switch format {
        case .png: d = data(s.image, .png, scale: s.scale)
        case .jpg: d = data(render(s.image, [], opaque: true), .jpeg, scale: s.scale)
        case .pdf: d = pdf(s, a4: false)
        case .a4: d = pdf(s, a4: true)
        }
        guard let out = d else { throw Problem("Das Bild ließ sich nicht umwandeln.") }
        try out.write(to: url, options: .atomic)
    }
    enum Format: Int, CaseIterable {
        case png, jpg, pdf, a4
        var title: String { ["PNG-Bild", "JPG-Bild", "PDF, eine Seite", "PDF auf A4-Seiten"][rawValue] }
        var ext: String { ["png", "jpg", "pdf", "pdf"][rawValue] }
        var type: UTType { [UTType.png, .jpeg, .pdf, .pdf][rawValue] }
    }

    static func pdf(_ s: Shot, a4: Bool) -> Data? {
        let d = NSMutableData(), img = render(s.image, [], opaque: true); let w = CGFloat(img.width), h = CGFloat(img.height)
        var page = a4 ? CGRect(x: 0, y: 0, width: 595, height: 842) : CGRect(x: 0, y: 0, width: w / s.scale, height: h / s.scale)
        guard let con = CGDataConsumer(data: d as CFMutableData), let c = CGContext(consumer: con, mediaBox: &page, nil) else { return nil }
        if !a4 { c.beginPDFPage(nil); c.draw(img, in: page); c.endPDFPage() } else {
            let m: CGFloat = 28, k = min(1 / s.scale, (page.width - 2 * m) / w), rows = floor((page.height - 2 * m) / k); var y: CGFloat = 0
            while y < h {
                let n = min(rows, h - y); guard let part = img.cropping(to: CGRect(x: 0, y: y, width: w, height: n)) else { break }
                c.beginPDFPage(nil); c.draw(part, in: CGRect(x: (page.width - w * k) / 2, y: page.height - m - n * k, width: w * k, height: n * k)); c.endPDFPage(); y += n
            }
        }
        c.closePDF(); return d as Data
    }

    static func load(_ url: URL) -> Shot? {
        guard let s = CGImageSourceCreateWithURL(url as CFURL, nil), let i = CGImageSourceCreateImageAtIndex(s, 0, [kCGImageSourceShouldCacheImmediately: true] as CFDictionary) else { return nil }
        let p = CGImageSourceCopyPropertiesAtIndex(s, 0, nil) as? [CFString: Any], dpi = p?[kCGImagePropertyDPIWidth] as? Double ?? 72
        return Shot(image: i, scale: max(1, CGFloat((dpi / 72).rounded())))
    }
}

enum Clip {
    static func image(_ s: Shot, file: URL? = nil) {
        let p = NSPasteboard.general; p.clearContents()
        let item = NSPasteboardItem()
        if let d = ImageOut.data(s.image, .png, scale: s.scale) { item.setData(d, forType: .png) }
        // TIFF für ältere Programme, die kein PNG annehmen
        let rep = NSBitmapImageRep(cgImage: s.image); rep.size = NSSize(width: CGFloat(s.image.width) / s.scale, height: CGFloat(s.image.height) / s.scale)
        if let t = rep.tiffRepresentation(using: .lzw, factor: 0) { item.setData(t, forType: .tiff) }
        p.writeObjects([item])
    }
    static func text(_ s: String) { let p = NSPasteboard.general; p.clearContents(); p.setString(s, forType: .string) }
}
