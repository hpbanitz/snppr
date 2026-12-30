import Foundation

/// Übliche Bildschirmgrößen zum Einrasten beim Aufziehen, in Bildpunkten, jeweils auch hochkant.
/// Liste und Regeln sind dieselben wie in der Browsererweiterung (snppr/picker.js).
struct Format {
    let w: Double, h: Double, ratio: String
    /// Nach Fläche sortiert, bei gleicher Fläche in der Reihenfolge der Liste.
    static let all: [Format] = {
        let l: [(String, [(Double, Double)])] = [
            ("4:3", [(320, 240), (400, 300), (640, 480), (800, 600), (1024, 768), (1280, 960), (1600, 1200)]),
            ("3:2", [(480, 320), (720, 480), (960, 640), (1200, 800), (1500, 1000), (2160, 1440), (2256, 1504), (3000, 2000)]),
            ("16:10", [(640, 400), (960, 600), (1280, 800), (1440, 900), (1680, 1050), (1920, 1200), (2560, 1600)]),
            ("16:9", [(320, 180), (480, 270), (640, 360), (854, 480), (960, 540), (1280, 720), (1366, 768), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160)]),
            ("21:9", [(1280, 540), (1720, 720), (2560, 1080), (3440, 1440)]),
        ]
        return l.flatMap { f in f.1.map { Format(w: $0.0, h: $0.1, ratio: f.0) } }.enumerated().sorted { ($0.element.w * $0.element.h, $0.offset) < ($1.element.w * $1.element.h, $1.offset) }.map { $0.element }
    }()
    var flipped: Format { Format(w: h, h: w, ratio: ratio.split(separator: ":").reversed().joined(separator: ":")) }
    var text: String { "\(Int(w)) × \(Int(h))" }

    struct Fit { var size: CGSize, index: Int, list: [(format: Format, fits: Bool)]; var label: String { list[index].format.text + " · " + list[index].format.ratio } }

    /// Die Größe, deren Ecke dem Mauszeiger am nächsten liegt. Was vom Startpunkt aus nicht auf den Bildschirm passt, scheidet aus;
    /// passt in dieser Ausrichtung nichts, gilt die andere. drag und room in Punkten, scale = Bildpunkte je Punkt.
    static func fit(_ drag: CGSize, room: CGSize, scale k: Double) -> Fit? {
        let tall = drag.height > drag.width
        for up in [tall, !tall] {
            let list = all.map { f -> (format: Format, fits: Bool) in let f = up ? f.flipped : f; return (f, f.w / k <= room.width + 0.01 && f.h / k <= room.height + 0.01) }
            func off(_ i: Int) -> Double { hypot(list[i].format.w / k - drag.width, list[i].format.h / k - drag.height) }
            if let i = list.indices.filter({ list[$0].fits }).min(by: { off($0) < off($1) }) { return Fit(size: CGSize(width: list[i].format.w / k, height: list[i].format.h / k), index: i, list: list) }
        }
        return nil
    }
}
