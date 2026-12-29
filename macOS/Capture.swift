import Cocoa
import ScreenCaptureKit

struct Source {
  let screen: NSScreen, display: SCDisplay, targets: [CGRect]
  static func current() async throws -> Source {
    let pointer = NSEvent.mouseLocation
    let screen = NSScreen.screens.first { $0.frame.contains(pointer) } ?? NSScreen.main!
    let id = screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as! UInt32
    let content = try await SCShareableContent.excludingDesktopWindows(
      true, onScreenWindowsOnly: true)
    guard let display = content.displays.first(where: { $0.displayID == id }) else {
      throw CocoaError(.fileReadUnknown)
    }
    let frames = content.windows.filter {
      $0.windowLayer == 0 && $0.frame.width > 40 && $0.frame.height > 30
    }
    .map { $0.frame.offsetBy(dx: -display.frame.minX, dy: -display.frame.minY) }
    return Source(screen: screen, display: display, targets: frames)
  }
  func grab() async throws -> CGImage {
    let config = SCStreamConfiguration()
    config.width = Int(screen.frame.width * screen.backingScaleFactor)
    config.height = Int(screen.frame.height * screen.backingScaleFactor)
    config.showsCursor = false
    let filter = SCContentFilter(display: display, excludingWindows: [])
    return try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: config)
  }
}

final class KeyWindow: NSWindow {
  override var canBecomeKey: Bool { true }
}
final class Selection: NSView {
  let source: Source, image: CGImage
  var pick: ((CGRect?) -> Void)?
  var start: CGPoint?, area = CGRect.zero
  override var isFlipped: Bool { true }
  override var acceptsFirstResponder: Bool { true }
  init(_ s: Source, _ img: CGImage) {
    source = s
    image = img
    super.init(frame: CGRect(origin: .zero, size: s.screen.frame.size))
  }
  required init?(coder: NSCoder) { fatalError() }
  override func resetCursorRects() { addCursorRect(bounds, cursor: .crosshair) }
  override func draw(_ dirtyRect: NSRect) {
    paint(image, in: bounds)
    let shade = NSBezierPath(rect: bounds)
    shade.appendRect(area)
    shade.windingRule = .evenOdd
    NSColor.black.withAlphaComponent(0.43).setFill()
    shade.fill()
    NSColor.systemMint.setStroke()
    let line = NSBezierPath(rect: area)
    line.lineWidth = 2
    line.stroke()
    let label =
      start == nil
      ? "拖动框选   ·   点选窗口   ·   ⌘A 全屏   ·   Esc 取消"
      : "\(Int(area.width*source.screen.backingScaleFactor)) × \(Int(area.height*source.screen.backingScaleFactor))"
    let r = CGRect(x: bounds.midX - 175, y: 45, width: 350, height: 34)
    NSColor.black.withAlphaComponent(0.82).setFill()
    NSBezierPath(roundedRect: r, xRadius: 10, yRadius: 10).fill()
    let style = NSMutableParagraphStyle()
    style.alignment = .center
    (label as NSString).draw(
      in: r.offsetBy(dx: 0, dy: 8),
      withAttributes: [
        .paragraphStyle: style, .foregroundColor: NSColor.white,
        .font: NSFont.systemFont(ofSize: 13, weight: .medium),
      ])
  }
  override func mouseMoved(with e: NSEvent) {
    let p = convert(e.locationInWindow, from: nil)
    area = source.targets.first { $0.contains(p) }?.intersection(bounds) ?? .zero
    needsDisplay = true
  }
  override func mouseDown(with e: NSEvent) {
    mouseMoved(with: e)
    start = convert(e.locationInWindow, from: nil)
  }
  override func mouseDragged(with e: NSEvent) {
    if let start {
      area = box(start, convert(e.locationInWindow, from: nil)).intersection(bounds)
      needsDisplay = true
    }
  }
  override func mouseUp(with e: NSEvent) {
    start = nil
    if area.width > 3 && area.height > 3 { pick?(area.integral) }
  }
  override func rightMouseDown(with e: NSEvent) { pick?(nil) }
  override func keyDown(with e: NSEvent) {
    if e.keyCode == 53 { pick?(nil) }
    if e.modifierFlags.contains(.command), e.keyCode == 0 { pick?(bounds) }
  }
}

// Compare sparse luminance samples at integer pixel offsets, rejecting ambiguous matches.
func signature(_ image: CGImage) -> [UInt8] {
  var data = [UInt8](repeating: 0, count: 32 * image.height)
  data.withUnsafeMutableBytes { ptr in
    let c = CGContext(
      data: ptr.baseAddress, width: 32, height: image.height, bitsPerComponent: 8, bytesPerRow: 32,
      space: CGColorSpaceCreateDeviceGray(), bitmapInfo: 0)!
    c.interpolationQuality = .medium
    c.draw(image, in: CGRect(x: 0, y: 0, width: 32, height: image.height))
  }
  return data
}
func shift(_ old: [UInt8], _ new: [UInt8]) -> Int? {
  let h = old.count / 32
  guard h >= 48, old.count == new.count else { return nil }
  var scores = [Double]()
  for d in 0...h * 2 / 3 {
    var sum = 0
    var count = 0
    for row in stride(from: 0, to: h - d, by: max(1, (h - d) / 70)) {
      for x in 1..<31 {
        sum += abs(Int(old[(row + d) * 32 + x]) - Int(new[row * 32 + x]))
        count += 1
      }
    }
    scores.append(Double(sum) / Double(count))
  }
  guard let best = scores.min(), best < 4, let d = scores.firstIndex(of: best), d > 1,
    !scores.indices.contains(where: { abs($0 - d) > 2 && scores[$0] < best + 0.35 })
  else { return nil }
  return d
}
func appendRows(_ whole: CGImage, _ next: CGImage, _ n: Int) -> CGImage {
  bitmap(whole.width, whole.height + n) {
    paint(whole, in: CGRect(x: 0, y: 0, width: whole.width, height: whole.height))
    let strip = next.cropping(to: CGRect(x: 0, y: next.height - n, width: next.width, height: n))!
    paint(strip, in: CGRect(x: 0, y: whole.height, width: whole.width, height: n))
  }
}
