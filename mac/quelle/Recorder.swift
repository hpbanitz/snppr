import Cocoa
import AVFoundation
import ScreenCaptureKit

/// Video und Ton als MP4 (H.264, AAC).
/// Zwei Schritte: prepare() öffnet Aufnahme, Datei und Ton und wartet auf das erste Bild. Erst start() legt den Nullpunkt
/// fest und schreibt dieses Bild sofort. So kann der Anfang nicht fehlen.
final class Recorder: NSObject, SCStreamOutput, SCStreamDelegate, AVCaptureAudioDataOutputSampleBufferDelegate {
    enum Source { case screen(NSScreen); case rect(NSScreen, CGRect); case window(OpenWindow) }
    struct Result { var url: URL; var note: String? }
    /// Laufender Abschnitt: ab `from` (Systemuhr) entspricht die Zeit im Film `out`. Pausen liegen zwischen den Abschnitten.
    private struct Part { var from: CMTime; var to: CMTime?; var out: CMTime }

    private let q = DispatchQueue(label: "snppr.aufnahme", qos: .userInteractive)
    private var stream: SCStream?, sound: SCStream?, mic: AVCaptureSession?, writer: AVAssetWriter!, video: AVAssetWriterInput!, audio: AVAssetWriterInput?, adaptor: AVAssetWriterInputPixelBufferAdaptor!
    private var latest: CVPixelBuffer?, parts: [Part] = [], lastOut = CMTime.invalid, timer: DispatchSourceTimer?, mixer = Mixer(), wantSystem = false, wantMic = false
    private var first: CheckedContinuation<Void, Error>?, broken: Error?, closing = false
    private(set) var url: URL!
    /// Aufgerufen auf dem Hauptfaden, wenn die Aufnahme von außen endet (Fenster geschlossen, Bildschirm abgezogen).
    var ended: (() -> Void)?

    private static func clock() -> CMTime { CMClockGetTime(CMClockGetHostTimeClock()) }

    func prepare(_ src: Source, systemAudio: Bool, microphone: Bool, hide: [CGWindowID]) async throws {
        wantSystem = systemAudio; wantMic = microphone
        let c = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
        let conf = SCStreamConfiguration(); let filter: SCContentFilter; var size: CGSize, scale: CGFloat
        switch src {
        case .screen(let s), .rect(let s, _):
            guard let d = c.displays.first(where: { $0.displayID == s.displayID }) else { throw Problem("Der Bildschirm ist nicht mehr angeschlossen.") }
            filter = SCContentFilter(display: d, excludingWindows: c.windows.filter { hide.contains($0.windowID) }); scale = s.backingScaleFactor; size = s.frame.size
            if case .rect(_, let r) = src { conf.sourceRect = r; size = r.size }
        case .window(let w):
            guard let sw = c.windows.first(where: { $0.windowID == w.id }) else { throw Problem("Das Fenster ist nicht mehr da.") }
            filter = SCContentFilter(desktopIndependentWindow: sw); size = sw.frame.size
            scale = NSScreen.screens.first { $0.top.intersects(sw.frame) }?.backingScaleFactor ?? 1
            if #available(macOS 14.0, *) { scale = CGFloat(filter.pointPixelScale); conf.ignoreShadowsSingleWindow = true }
        }
        // H.264 endet bei 4096 x 2304 Bildpunkten; größere Bildschirme werden verkleinert.
        var w = size.width * scale, h = size.height * scale; let k = min(1, 4096 / max(w, h), 2304 / min(w, h)); w *= k; h *= k
        let pw = max(16, Int(w.rounded()) / 2 * 2), ph = max(16, Int(h.rounded()) / 2 * 2)
        conf.width = pw; conf.height = ph; conf.scalesToFit = true; conf.showsCursor = true; conf.queueDepth = 6; conf.minimumFrameInterval = CMTime(value: 1, timescale: 30)
        conf.pixelFormat = kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange; conf.colorMatrix = CGDisplayStream.yCbCrMatrix_ITU_R_709_2; conf.colorSpaceName = CGColorSpace.sRGB; conf.backgroundColor = .black

        let dir = Settings.videoFolder
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        let base = "snppr " + History.name(Date()); var f = dir.appendingPathComponent(base + ".mp4"), i = 2
        while FileManager.default.fileExists(atPath: f.path) { f = dir.appendingPathComponent("\(base) (\(i)).mp4"); i += 1 }
        url = f
        writer = try AVAssetWriter(outputURL: f, fileType: .mp4); writer.shouldOptimizeForNetworkUse = true
        let rate = min(40_000_000, max(3_000_000, pw * ph * 4))
        video = AVAssetWriterInput(mediaType: .video, outputSettings: [
            AVVideoCodecKey: AVVideoCodecType.h264, AVVideoWidthKey: pw, AVVideoHeightKey: ph,
            AVVideoColorPropertiesKey: [AVVideoColorPrimariesKey: AVVideoColorPrimaries_ITU_R_709_2, AVVideoTransferFunctionKey: AVVideoTransferFunction_ITU_R_709_2, AVVideoYCbCrMatrixKey: AVVideoYCbCrMatrix_ITU_R_709_2],
            AVVideoCompressionPropertiesKey: [AVVideoAverageBitRateKey: rate, AVVideoMaxKeyFrameIntervalDurationKey: 2, AVVideoAllowFrameReorderingKey: false, AVVideoProfileLevelKey: AVVideoProfileLevelH264HighAutoLevel]])
        video.expectsMediaDataInRealTime = true; writer.add(video)
        adaptor = AVAssetWriterInputPixelBufferAdaptor(assetWriterInput: video, sourcePixelBufferAttributes: nil)
        if systemAudio || microphone {
            let a = AVAssetWriterInput(mediaType: .audio, outputSettings: [AVFormatIDKey: kAudioFormatMPEG4AAC, AVSampleRateKey: 48000, AVNumberOfChannelsKey: 2, AVEncoderBitRateKey: 160_000])
            a.expectsMediaDataInRealTime = true; writer.add(a); audio = a
        }
        guard writer.startWriting() else { throw writer.error ?? Problem("Die Videodatei ließ sich nicht anlegen.") }
        writer.startSession(atSourceTime: .zero)

        if microphone { try openMic() }
        let s = SCStream(filter: filter, configuration: conf, delegate: self); stream = s
        try s.addStreamOutput(self, type: .screen, sampleHandlerQueue: q)
        // Der Ton läuft über einen eigenen Strom: So kommt auch bei Fensteraufnahmen der ganze Ton des Macs mit.
        if systemAudio, let d = c.displays.first {
            let ac = SCStreamConfiguration(); ac.width = 16; ac.height = 16; ac.minimumFrameInterval = CMTime(value: 1, timescale: 1); ac.capturesAudio = true; ac.sampleRate = 48000; ac.channelCount = 2; // Nicht den eigenen Ton ausnehmen (excludesCurrentProcessAudio): Damit bleibt auch stumm, was vor der Aufnahme schon spielte.
            let a = SCStream(filter: SCContentFilter(display: d, excludingWindows: []), configuration: ac, delegate: nil); sound = a
            try a.addStreamOutput(self, type: .audio, sampleHandlerQueue: q); try a.addStreamOutput(self, type: .screen, sampleHandlerQueue: q); try await a.startCapture()
        }
        try await s.startCapture()
        try await withCheckedThrowingContinuation { (k: CheckedContinuation<Void, Error>) in
            q.async {
                if let e = self.broken { k.resume(throwing: e) } else if self.latest != nil { k.resume() } else { self.first = k }
            }
            q.asyncAfter(deadline: .now() + 8) { self.first?.resume(throwing: Problem("macOS liefert kein Bild von dieser Quelle.")); self.first = nil }
        }
    }

    private func openMic() throws {
        guard let d = AVCaptureDevice.default(for: .audio) else { throw Problem("Es ist kein Mikrofon angeschlossen.") }
        let s = AVCaptureSession(), i = try AVCaptureDeviceInput(device: d), o = AVCaptureAudioDataOutput()
        o.audioSettings = [AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: 48000, AVNumberOfChannelsKey: 1, AVLinearPCMBitDepthKey: 32, AVLinearPCMIsFloatKey: true, AVLinearPCMIsBigEndianKey: false, AVLinearPCMIsNonInterleaved: false]
        o.setSampleBufferDelegate(self, queue: q)
        guard s.canAddInput(i), s.canAddOutput(o) else { throw Problem("Das Mikrofon ließ sich nicht öffnen.") }
        s.addInput(i); s.addOutput(o); s.startRunning(); mic = s
    }

    /// Beginnt sofort: Das bereitliegende Bild ist das erste im Film.
    func start() {
        q.sync {
            parts = [Part(from: Recorder.clock(), to: nil, out: .zero)]; if let b = latest { write(b, .zero) }
            let t = DispatchSource.makeTimerSource(queue: q); t.schedule(deadline: .now() + 0.1, repeating: 0.1); t.setEventHandler { [weak self] in self?.beat() }; t.resume(); timer = t
        }
    }
    func pause() { q.sync { if !parts.isEmpty, parts[parts.count - 1].to == nil { parts[parts.count - 1].to = Recorder.clock() } } }
    func resume() {
        q.sync {
            guard let p = parts.last, let e = p.to else { return }
            let o = p.out + (e - p.from); parts.append(Part(from: Recorder.clock(), to: nil, out: o)); if let b = latest { write(b, o) }
        }
    }
    var seconds: Double { q.sync { elapsed(Recorder.clock()).seconds } }
    private func elapsed(_ t: CMTime) -> CMTime { guard let p = parts.last else { return .zero }; return p.out + ((p.to ?? t) - p.from) }
    private func map(_ t: CMTime) -> CMTime? { parts.last { t >= $0.from && ($0.to == nil || t <= $0.to!) }.map { $0.out + (t - $0.from) } }

    private func write(_ b: CVPixelBuffer, _ t: CMTime) {
        let t = CMTimeConvertScale(t, timescale: 60000, method: .roundHalfAwayFromZero)
        guard writer.status == .writing, video.isReadyForMoreMediaData, !lastOut.isValid || t > lastOut else { return }
        if adaptor.append(b, withPresentationTime: t) { lastOut = t }
    }
    /// Steht das Bild still, liefert macOS nichts. Dann das letzte wiederholen, damit Bild und Ton gleichmäßig weiterlaufen.
    private func beat() {
        guard !closing, let p = parts.last else { return }; let now = Recorder.clock()
        if p.to == nil, let b = latest, let o = map(now), !lastOut.isValid || (o - lastOut).seconds > 0.25 { write(b, o) }
        let e = elapsed(now).seconds; flushAudio(to: max(e - 2.5, min(e - 0.4, arrived)))
    }
    /// Bis hierhin haben alle Tonquellen geliefert. Auf einem ausgelasteten Mac kommt der Ton deutlich verspätet an; wer dann
    /// schon Stille geschrieben hat, verliert ihn ganz. Deshalb wird bis zu 2,5 Sekunden gewartet.
    private var arrived: Double { sources.map { mixer.end($0) ?? 0 }.min() ?? 0 }
    private var sources: [Mixer.Source] { (wantSystem ? [.system] : []) + (wantMic ? [.microphone] : []) }
    private func flushAudio(to s: Double) {
        guard let a = audio else { return }
        while a.isReadyForMoreMediaData, let b = mixer.take(upTo: s) { if !a.append(b) { break } }
    }

    // MARK: Lieferungen von macOS (alle auf q)

    func stream(_ stream: SCStream, didOutputSampleBuffer s: CMSampleBuffer, of type: SCStreamOutputType) {
        guard s.isValid, !closing else { return }
        if type == .screen {
            guard stream === self.stream else { return }
            guard let a = (CMSampleBufferGetSampleAttachmentsArray(s, createIfNecessary: false) as? [[SCStreamFrameInfo: Any]])?.first, let r = a[.status] as? Int, r == SCFrameStatus.complete.rawValue, let b = s.imageBuffer else { return }
            latest = b; first?.resume(); first = nil
            if let o = map(s.presentationTimeStamp) { write(b, o) }
        } else if type == .audio {
            #if TONVERZUG       // nur für den Test: Ton kommt eine Sekunde zu spät
            q.asyncAfter(deadline: .now() + 1) { if !self.closing { self.mix(s, .system, s.presentationTimeStamp) } }
            #else
            mix(s, .system, s.presentationTimeStamp)
            #endif
        }
    }
    func captureOutput(_ output: AVCaptureOutput, didOutput s: CMSampleBuffer, from connection: AVCaptureConnection) {
        let host = CMClockGetHostTimeClock(), t = mic?.synchronizationClock.map { CMSyncConvertTime(s.presentationTimeStamp, from: $0, to: host) } ?? s.presentationTimeStamp
        mix(s, .microphone, t)
    }
    private var dn = 0, dnil = 0, dlo = 1e9, dhi = -1e9, dpk: Float = 0, dlast = ""
    private func dbg(_ m: String) { FileHandle.standardError.write(("DBG " + m + "\n").data(using: .utf8)!) }
    private func mix(_ s: CMSampleBuffer, _ from: Mixer.Source, _ t: CMTime) {
        do { let d = (t - Recorder.clock()).seconds; dn += 1; dlo = min(dlo, d); dhi = max(dhi, d); if map(t) == nil { dnil += 1 }
            var pk: Float = 0; try? s.withAudioBufferList { l, _ in for b in l { if let p = b.mData?.assumingMemoryBound(to: Float.self) { for i in 0..<Int(b.mDataByteSize) / 4 { pk = max(pk, abs(p[i])) } } } }; dpk = max(dpk, pk)
            if dn % 25 == 1 { dbg("\(from) n=\(dn) samples=\(s.numSamples) versatz=\(String(format: "%.3f", d)) map=\(map(t)?.seconds ?? -1) peak=\(pk) peakmax=\(dpk) ende=\(mixer.end(from) ?? -1) geschrieben=\(mixer.written) fl=\(s.formatDescription?.audioStreamBasicDescription?.mFormatFlags ?? 0) ch=\(s.formatDescription?.audioStreamBasicDescription?.mChannelsPerFrame ?? 0)") } }
        guard let o = map(t), let f = s.formatDescription?.audioStreamBasicDescription, f.mFormatFlags & kAudioFormatFlagIsFloat != 0 else { return }
        let n = s.numSamples, inter = f.mFormatFlags & kAudioFormatFlagIsNonInterleaved == 0, ch = Int(f.mChannelsPerFrame)
        try? s.withAudioBufferList { l, _ in
            func channel(_ c: Int) -> [Float] {
                let c = min(c, ch - 1)
                guard let p = l[inter ? 0 : min(c, l.count - 1)].mData?.assumingMemoryBound(to: Float.self) else { return [] }
                return inter ? (0..<n).map { p[$0 * ch + c] } : Array(UnsafeBufferPointer(start: p, count: n))
            }
            let left = channel(0); mixer.add(from, at: o.seconds, left, ch > 1 ? channel(1) : left)
        }
    }
    func stream(_ stream: SCStream, didStopWithError error: Error) {
        q.async {
            if self.closing { return }; self.broken = error; self.first?.resume(throwing: error); self.first = nil
            if !self.parts.isEmpty { DispatchQueue.main.async { self.ended?() } }
        }
    }

    // MARK: Ende

    func finish() async throws -> Result {
        let end: Double = q.sync { let n = Recorder.clock(); if !parts.isEmpty, parts[parts.count - 1].to == nil { parts[parts.count - 1].to = n }; return elapsed(n).seconds }
        // Der Ton der letzten Zehntelsekunden ist noch unterwegs.
        if audio != nil {
            for k in 0..<50 {
                try? await Task.sleep(nanoseconds: 50_000_000)
                if k >= 7, q.sync(execute: { sources.allSatisfy { s in mixer.end(s).map { $0 > end - 0.03 } ?? (k >= 20) } }) { break }
            }
        }
        try? await stream?.stopCapture(); try? await sound?.stopCapture()
        q.sync {
            closing = true; timer?.cancel(); mic?.stopRunning(); let t = CMTime(seconds: end, preferredTimescale: 60000)
            if let b = latest { write(b, t) }
        }
        for _ in 0..<200 {      // Rest des Tons, notfalls etwas warten, bis der Schreiber wieder annimmt
            let left: Bool = q.sync { flushAudio(to: end); return audio != nil && mixer.written < end - 0.03 }
            if !left { break }; try? await Task.sleep(nanoseconds: 10_000_000)
        }
        q.sync { dbg("FERTIG end=\(end) n=\(dn) nil=\(dnil) versatz \(dlo)..\(dhi) peak=\(dpk) mixpeak=\(mixer.peak) ende=\(mixer.end(.system) ?? -1) geschrieben=\(mixer.written)") }
        video.markAsFinished(); audio?.markAsFinished(); writer.endSession(atSourceTime: CMTime(seconds: end, preferredTimescale: 60000)); await writer.finishWriting()
        guard writer.status == .completed else { throw writer.error ?? Problem("Das Video ließ sich nicht abschließen.") }
        return Result(url: url, note: silence())
    }
    /// Sagt, warum ein Video ohne Ton blieb.
    private func silence() -> String? {
        if !wantSystem && !wantMic { return "Ohne Ton: Systemton und Mikrofon waren ausgeschaltet." }
        var l: [String] = []
        if wantSystem && mixer.peak[.system, default: 0] < 0.0005 { l.append("Vom Mac kam kein Ton.") }
        if wantMic && mixer.peak[.microphone, default: 0] < 0.0005 { l.append("Das Mikrofon blieb stumm.") }
        return l.isEmpty ? nil : l.joined(separator: " ")
    }
    func cancel() async {
        q.sync { closing = true; timer?.cancel(); mic?.stopRunning() }
        try? await stream?.stopCapture(); try? await sound?.stopCapture()
        if writer?.status == .writing { writer.cancelWriting() }
        if let u = url { try? FileManager.default.removeItem(at: u) }
    }
}

/// Legt Systemton und Mikrofon auf einer gemeinsamen Zeitachse zu einer Spur zusammen; Lücken werden zu Stille.
struct Mixer {
    enum Source: Hashable { case system, microphone }
    private var buf: [Float] = [], base = 0, next: [Source: Int] = [:]
    private(set) var peak: [Source: Float] = [:]
    static let rate = 48000, block = 1024
    var written: Double { Double(base) / Double(Mixer.rate) }

    func end(_ s: Source) -> Double? { next[s].map { Double($0) / Double(Mixer.rate) } }

    mutating func add(_ s: Source, at t: Double, _ l: [Float], _ r: [Float]) {
        guard !l.isEmpty, l.count == r.count else { return }
        var i = Int((t * Double(Mixer.rate)).rounded()); if let n = next[s], abs(n - i) < Mixer.rate / 40 { i = n }      // kleine Schwankungen der Zeitstempel nicht hörbar machen
        next[s] = i + l.count
        let need = (i + l.count - base) * 2; if need > buf.count { buf.append(contentsOf: repeatElement(0, count: need - buf.count)) }
        var p = peak[s] ?? 0
        for k in 0..<l.count { let o = (i + k - base) * 2; if o < 0 { continue }; p = max(p, abs(l[k]), abs(r[k])); buf[o] += l[k]; buf[o + 1] += r[k] }
        peak[s] = p
    }
    mutating func take(upTo t: Double) -> CMSampleBuffer? {
        let n = Mixer.block; guard Double(base + n) / Double(Mixer.rate) <= t else { return nil }
        if buf.count < n * 2 { buf.append(contentsOf: repeatElement(0, count: n * 2 - buf.count)) }
        let part = buf[0..<n * 2].map { max(-1, min(1, $0)) }; buf.removeFirst(n * 2); defer { base += n }
        var f = AudioStreamBasicDescription(mSampleRate: Double(Mixer.rate), mFormatID: kAudioFormatLinearPCM, mFormatFlags: kAudioFormatFlagIsFloat | kAudioFormatFlagIsPacked, mBytesPerPacket: 8, mFramesPerPacket: 1, mBytesPerFrame: 8, mChannelsPerFrame: 2, mBitsPerChannel: 32, mReserved: 0)
        var d: CMAudioFormatDescription?, b: CMBlockBuffer?, out: CMSampleBuffer?; let size = n * 8
        guard CMAudioFormatDescriptionCreate(allocator: nil, asbd: &f, layoutSize: 0, layout: nil, magicCookieSize: 0, magicCookie: nil, extensions: nil, formatDescriptionOut: &d) == noErr,
              CMBlockBufferCreateWithMemoryBlock(allocator: nil, memoryBlock: nil, blockLength: size, blockAllocator: nil, customBlockSource: nil, offsetToData: 0, dataLength: size, flags: kCMBlockBufferAssureMemoryNowFlag, blockBufferOut: &b) == noErr, let bb = b, let fd = d,
              part.withUnsafeBytes({ CMBlockBufferReplaceDataBytes(with: $0.baseAddress!, blockBuffer: bb, offsetIntoDestination: 0, dataLength: size) }) == noErr,
              CMAudioSampleBufferCreateReadyWithPacketDescriptions(allocator: nil, dataBuffer: bb, formatDescription: fd, sampleCount: n, presentationTimeStamp: CMTime(value: CMTimeValue(base), timescale: CMTimeScale(Mixer.rate)), packetDescriptions: nil, sampleBufferOut: &out) == noErr else { return nil }
        return out
    }
}
