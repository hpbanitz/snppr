import Foundation

/// Übliche Bildschirmformate zum Einrasten beim Aufziehen. Liste und Regeln sind dieselben wie in der Browsererweiterung (snppr/picker.js).
struct Format {
    let name: String, a: Double, b: Double, sizes: [(Double, Double)]
    static let all = [
        Format(name: "4:3", a: 4, b: 3, sizes: [(640, 480), (800, 600), (1024, 768), (1280, 960), (1600, 1200)]),
        Format(name: "3:2", a: 3, b: 2, sizes: [(1500, 1000), (2160, 1440), (2256, 1504), (3000, 2000)]),
        Format(name: "16:10", a: 16, b: 10, sizes: [(1280, 800), (1440, 900), (1680, 1050), (1920, 1200), (2560, 1600)]),
        Format(name: "16:9", a: 16, b: 9, sizes: [(1280, 720), (1366, 768), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160)]),
        Format(name: "21:9", a: 21, b: 9, sizes: [(2560, 1080), (3440, 1440)]),
    ]
    static let reach = 16.0     // Fangweite einer üblichen Größe, in Punkten auf dem Schirm

    struct Fit { var size: CGSize, label: String }

    /// Größter Rahmen im nächstliegenden Format, der in das aufgezogene Rechteck passt; liegt eine übliche Größe nahe, genau diese.
    /// size und room in Punkten, scale = Bildpunkte je Punkt: Auf Retina ist 1920 × 1080 also 960 × 540 Punkte groß.
    static func fit(_ size: CGSize, room: CGSize, scale k: Double) -> Fit? {
        let tall = size.height > size.width, long = Double(max(size.width, size.height)), short = Double(min(size.width, size.height)); guard short >= 8 else { return nil }
        func off(_ f: Format) -> Double { abs(log(long / short / (f.a / f.b))) }
        let f = all.min { off($0) < off($1) }!, l = min(long, short * f.a / f.b), name = tall ? f.name.split(separator: ":").reversed().joined(separator: ":") : f.name
        func turn(_ a: Double, _ b: Double) -> CGSize { tall ? CGSize(width: b, height: a) : CGSize(width: a, height: b) }
        let near = f.sizes.filter { let s = turn($0.0 / k, $0.1 / k); return abs($0.0 / k - l) <= reach && s.width <= room.width && s.height <= room.height }.min { abs($0.0 / k - l) < abs($1.0 / k - l) }
        let px = near ?? ((l * k).rounded(), (l * k * f.b / f.a).rounded()), s = turn(px.0, px.1)
        return Fit(size: turn(px.0 / k, px.1 / k), label: "\(Int(s.width)) × \(Int(s.height)) · \(name)" + (near == nil ? "" : " · Standardgröße"))
    }
}
