import Cocoa
import ScreenCaptureKit
import AVFoundation
setbuf(stdout, nil)
let rate = 48000.0
func wav() -> URL { let u = URL(fileURLWithPath: "/tmp/ton.wav"); let f = AVAudioFormat(standardFormatWithSampleRate: rate, channels: 2)!; let b = AVAudioPCMBuffer(pcmFormat: f, frameCapacity: 960000)!; b.frameLength = 960000; for i in 0..<960000 { b.floatChannelData![0][i] = Float(0.3 * sin(2 * .pi * 440 * Double(i) / rate)); b.floatChannelData![1][i] = Float(0.3 * sin(2 * .pi * 880 * Double(i) / rate)) }; let a = try! AVAudioFile(forWriting: u, settings: f.settings); try! a.write(from: b); return u }
final class O: NSObject, SCStreamOutput, AVCaptureAudioDataOutputSampleBufferDelegate { var peak: Float = 0, n = 0
  func eat(_ s: CMSampleBuffer) { n += 1; try? s.withAudioBufferList { l, _ in for b in l { let p = UnsafeBufferPointer(start: b.mData!.assumingMemoryBound(to: Float.self), count: Int(b.mDataByteSize) / 4); peak = max(peak, p.map(abs).max() ?? 0) } } }
  func stream(_ st: SCStream, didOutputSampleBuffer s: CMSampleBuffer, of t: SCStreamOutputType) { if t == .audio { eat(s) } }
  func captureOutput(_ o: AVCaptureOutput, didOutput s: CMSampleBuffer, from c: AVCaptureConnection) { eat(s) } }
func sck(_ label: String, own: Bool = false, rect: Bool = false) async { do {
  let c = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true), conf = SCStreamConfiguration(); conf.capturesAudio = true; conf.sampleRate = 48000; conf.channelCount = 2; conf.width = 64; conf.height = 64; conf.excludesCurrentProcessAudio = own; if rect { conf.sourceRect = CGRect(x: 100, y: 100, width: 300, height: 40) }
  let o = O(), q = DispatchQueue(label: "x"), s = SCStream(filter: SCContentFilter(display: c.displays[0], excludingWindows: []), configuration: conf, delegate: nil)
  try s.addStreamOutput(o, type: .audio, sampleHandlerQueue: q); try s.addStreamOutput(o, type: .screen, sampleHandlerQueue: q); try await s.startCapture(); try await Task.sleep(nanoseconds: 2_500_000_000); try await s.stopCapture(); print("SCK \(label): \(o.n) Stücke, Spitze \(o.peak)") } catch { print("SCK \(label): \(error)") } }
let mode = CommandLine.arguments[1]
if mode == "ton" {
  Task { let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/afplay"); p.arguments = [wav().path]; try! p.run(); try! await Task.sleep(nanoseconds: 1_000_000_000)
    await sck("afplay"); await sck("ohne eigenen Ton", own: true); await sck("Ausschnitt", rect: true); print("Mikrofonrecht", AVCaptureDevice.authorizationStatus(for: .audio).rawValue)
    if let d = AVCaptureDevice.default(for: .audio), let i = try? AVCaptureDeviceInput(device: d) { let s = AVCaptureSession(), o = AVCaptureAudioDataOutput(), g = O(); o.audioSettings = [AVFormatIDKey: kAudioFormatLinearPCM, AVLinearPCMBitDepthKey: 32, AVLinearPCMIsFloatKey: true]; o.setSampleBufferDelegate(g, queue: DispatchQueue(label: "m")); s.addInput(i); s.addOutput(o); s.startRunning(); try! await Task.sleep(nanoseconds: 2_000_000_000); print("Eingang \(d.localizedName): \(g.n) Stücke, Spitze \(g.peak)") }
    p.terminate(); exit(0) }
  dispatchMain()
} else {
  let a = NSApplication.shared; a.setActivationPolicy(.regular); let t = Date()
  DispatchQueue.main.asyncAfter(deadline: .now() + 1) { let p = NSSavePanel(); print("Panel angelegt", Date().timeIntervalSince(t)); p.begin { _ in }; print("begin zurück", Date().timeIntervalSince(t)); DispatchQueue.main.asyncAfter(deadline: .now() + 1) { print("sichtbar", p.isVisible, Date().timeIntervalSince(t)); exit(0) } }
  a.run()
}
