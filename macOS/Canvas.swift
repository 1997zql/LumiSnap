import Cocoa

func box(_ a: CGPoint, _ b: CGPoint) -> CGRect {
  CGRect(x: min(a.x, b.x), y: min(a.y, b.y), width: abs(a.x - b.x), height: abs(a.y - b.y))
}

func paint(_ image: CGImage, in rect: CGRect) {
  NSImage(cgImage: image, size: rect.size).draw(
    in: rect, from: .zero, operation: .copy, fraction: 1, respectFlipped: true, hints: nil)
}

func bitmap(_ w: Int, _ h: Int, _ draw: () -> Void) -> CGImage {
  let ctx = CGContext(
    data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0,
    space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
  NSGraphicsContext.saveGraphicsState()
  ctx.translateBy(x: 0, y: CGFloat(h))
  ctx.scaleBy(x: 1, y: -1)
  NSGraphicsContext.current = NSGraphicsContext(cgContext: ctx, flipped: true)
  draw()
  NSGraphicsContext.restoreGraphicsState()
  return ctx.makeImage()!
}

struct Mark {
  var kind: String, points: [CGPoint], color: NSColor, width: CGFloat
  var text = ""
  var rect: CGRect { box(points[0], points.last!) }
  var font: NSFont { .systemFont(ofSize: 14 + width * 2, weight: .semibold) }
  var attrs: [NSAttributedString.Key: Any] {
    [.font: font, .foregroundColor: kind == "n" ? NSColor.white : color]
  }
  var labelRect: CGRect {
    let s = (text as NSString).size(withAttributes: attrs)
    return kind == "n"
      ? CGRect(
        x: points[0].x - s.width / 2, y: points[0].y - s.height / 2, width: s.width,
        height: s.height) : CGRect(origin: points[0], size: s)
  }
  var bounds: CGRect {
    if kind == "t" { return labelRect }
    if kind == "n" { return rect.insetBy(dx: -16, dy: -16) }
    return points.reduce(rect) { $0.union(CGRect(origin: $1, size: .zero)) }
  }
  func draw(on image: CGImage, scale: CGFloat, ocr: Bool) {
    let r = rect
    let a = points[0]
    let b = points.last!
    if kind == "m" || kind == "b" {
      if kind == "m" || ocr {
        NSColor.black.setFill()
        r.integral.fill()
        return
      }
      let crop = r.applying(.init(scaleX: scale, y: scale)).integral.intersection(
        CGRect(x: 0, y: 0, width: image.width, height: image.height))
      guard let part = image.cropping(to: crop) else { return }
      let block = max(4, Int(width * 4 * scale))
      let small = bitmap(max(1, part.width / block), max(1, part.height / block)) {
        paint(
          part,
          in: CGRect(
            x: 0, y: 0, width: max(1, part.width / block), height: max(1, part.height / block)))
      }
      NSGraphicsContext.saveGraphicsState()
      NSGraphicsContext.current?.imageInterpolation = .none
      paint(small, in: crop.applying(.init(scaleX: 1 / scale, y: 1 / scale)))
      NSGraphicsContext.restoreGraphicsState()
      return
    }
    if ocr { return }
    color.set()
    let path = NSBezierPath()
    path.lineWidth = width
    path.lineJoinStyle = .round
    path.lineCapStyle = .round
    switch kind {
    case "r": path.appendRect(r)
    case "p":
      path.move(to: a)
      points.dropFirst().forEach { path.line(to: $0) }
    case "a":
      path.move(to: a)
      path.line(to: b)
      let theta = atan2(b.y - a.y, b.x - a.x)
      for d in [-0.46, 0.46] {
        path.move(to: b)
        path.line(
          to: CGPoint(
            x: b.x - (10 + 2 * width) * cos(theta + d), y: b.y - (10 + 2 * width) * sin(theta + d)))
      }
    case "n", "t":
      if kind == "n" { NSBezierPath(ovalIn: bounds).fill() }
      (text as NSString).draw(at: labelRect.origin, withAttributes: attrs)
    default: break
    }
    path.stroke()
  }
}

struct Document {
  let image: CGImage, scale: CGFloat
  var marks = [Mark]()
  var size: CGSize {
    CGSize(width: CGFloat(image.width) / scale, height: CGFloat(image.height) / scale)
  }
  func draw(ocr: Bool = false) {
    paint(image, in: CGRect(origin: .zero, size: size))
    for m in marks.filter({ $0.kind == "b" }) + marks.filter({ $0.kind != "b" }) {
      m.draw(on: image, scale: scale, ocr: ocr)
    }
  }
  func output(ocr: Bool = false) -> CGImage {
    bitmap(image.width, image.height) {
      NSGraphicsContext.current!.cgContext.scaleBy(x: scale, y: scale)
      draw(ocr: ocr)
    }
  }
}

final class Canvas: NSView {
  override var isFlipped: Bool { true }
  override var acceptsFirstResponder: Bool { true }
  var doc: Document
  var tool = "r", ink = NSColor.systemRed, thickness: CGFloat = 3
  var past = [[Mark]](), future = [[Mark]]()
  var selected: Int?, anchor = CGPoint.zero, dragging = false
  var entry: TextEntry?, draft: Mark?, replacing: Int?
  var original: Mark?, grip: Int?, moved = false
  var command: ((NSEvent) -> Void)?
  init(_ d: Document) {
    doc = d
    super.init(frame: CGRect(origin: .zero, size: d.size))
  }
  required init?(coder: NSCoder) { fatalError() }
  override func draw(_ dirtyRect: NSRect) {
    if let replacing {
      var preview = doc
      preview.marks.remove(at: replacing)
      preview.draw()
    } else {
      doc.draw()
    }
    if let i = selected {
      NSColor.systemTeal.setStroke()
      let m = doc.marks[i]
      NSBezierPath(rect: m.bounds.insetBy(dx: -3, dy: -3)).stroke()
      for p in m.handles {
        let r = CGRect(x: p.x - 4, y: p.y - 4, width: 8, height: 8)
        NSColor.white.setFill()
        r.fill()
        NSBezierPath(rect: r).stroke()
      }
    }
  }
  func record() {
    past.append(doc.marks)
    if past.count > 60 { past.removeFirst() }
    future = []
  }
  func undo(_ redo: Bool = false) {
    if redo, let m = future.popLast() {
      past.append(doc.marks)
      doc.marks = m
    } else if !redo, let m = past.popLast() {
      future.append(doc.marks)
      doc.marks = m
    }
    selected = nil
    needsDisplay = true
  }
  override func mouseDown(with e: NSEvent) {
    finishText()
    window?.makeFirstResponder(self)
    anchor = convert(e.locationInWindow, from: nil)
    original = nil
    grip = nil
    dragging = false
    moved = false
    needsDisplay = true
    if !e.modifierFlags.contains(.shift) || tool == "e", let i = hit(anchor) {
      let m = doc.marks[i]
      selected = i
      if m.kind == "t" && e.clickCount >= 2 {
        beginText(m, at: i)
        return
      }
      original = m
      grip = m.handle(at: anchor)
      return
    }
    selected = nil
    if tool == "e" || tool == "v" { return }
    var m = Mark(kind: tool, points: [anchor], color: ink, width: thickness)
    if tool == "t" {
      beginText(m)
      return
    } else if tool == "n" {
      m.text = String(1 + doc.marks.filter { $0.kind == "n" }.count)
    } else {
      m.points.append(anchor)
      dragging = true
    }
    record()
    doc.marks.append(m)
  }
  override func mouseDragged(with e: NSEvent) {
    let p = convert(e.locationInWindow, from: nil)
    if let i = selected, var m = original {
      if !moved {
        record()
        moved = true
      }
      if let grip {
        if m.kind == "a" { m.points[grip] = p } else { m.points = [m.handles[3 - grip], p] }
      } else {
        m = m.translated(p.x - anchor.x, p.y - anchor.y)
      }
      doc.marks[i] = m
    } else if dragging {
      let i = doc.marks.count - 1
      if tool == "p" { doc.marks[i].points.append(p) } else { doc.marks[i].points[1] = p }
    }
    needsDisplay = true
  }
  override func mouseUp(with e: NSEvent) { dragging = false }
  override func rightMouseDown(with e: NSEvent) { window?.close() }
  override func keyDown(with e: NSEvent) {
    if e.keyCode == 120, let i = selected, doc.marks[i].kind == "t" {
      beginText(doc.marks[i], at: i)
      return
    }
    if e.keyCode == 51, let i = selected {
      record()
      doc.marks.remove(at: i)
      selected = nil
      needsDisplay = true
    } else {
      command?(e)
    }
  }
}
