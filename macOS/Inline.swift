import Cocoa

private let mint = NSColor(srgbRed: 0.35, green: 0.9, blue: 0.77, alpha: 1)
private let navy = NSColor(srgbRed: 0.105, green: 0.15, blue: 0.19, alpha: 1)

func shelfFrame(_ area: CGRect, in screen: CGRect, width: CGFloat) -> CGRect {
  let w = min(width, screen.width - 8)
  let x = min(screen.maxX - w - 4, max(screen.minX + 4, area.maxX - w))
  var y = area.maxY + 10
  if y + 50 > screen.maxY { y = area.minY - 56 }
  if y < screen.minY + 4 { y = min(area.maxY, screen.maxY) - 58 }
  return CGRect(x: x, y: max(screen.minY + 4, min(y, screen.maxY - 50)), width: w, height: 46)
}

extension Mark {
  func translated(_ dx: CGFloat, _ dy: CGFloat) -> Mark {
    var m = self
    m.points = points.map { CGPoint(x: $0.x + dx, y: $0.y + dy) }
    return m
  }
}

final class Inline: NSView {
  override var isFlipped: Bool { true }
  let canvas: Canvas, image: CGImage
  let shelf = NSView()
  var accept: (() -> Void)?
  var area: CGRect { canvas.frame }
  var pixels: CGRect { area.applying(.init(scaleX: canvas.doc.scale, y: canvas.doc.scale)) }
  private var origin = CGPoint.zero, initial = CGRect.zero
  private var left = false, right = false, top = false, bottom = false, moving = false
  private var width: CGFloat = 12
  private var adjusting = false

  init(_ canvas: Canvas, image: CGImage, area: CGRect, size: CGSize, tools: [NSButton]) {
    self.image = image
    self.canvas = canvas
    super.init(frame: CGRect(origin: .zero, size: size))
    canvas.tool = "v"
    canvas.frame = area
    canvas.clipsToBounds = true
    addSubview(canvas)
    shelf.wantsLayer = true
    shelf.layer?.backgroundColor = navy.cgColor
    shelf.layer?.cornerRadius = 10
    shelf.appearance = NSAppearance(named: .darkAqua)
    addSubview(shelf)
    var x: CGFloat = 6
    for b in tools {
      let id = b.identifier!.rawValue
      if ["color", "z", "l", "x"].contains(id) {
        let rule = NSView(frame: CGRect(x: x + 4, y: 12, width: 1, height: 22))
        rule.wantsLayer = true
        rule.layer?.backgroundColor = NSColor.white.withAlphaComponent(0.22).cgColor
        shelf.addSubview(rule)
        x += 10
      }
      let w: CGFloat = id == "c" ? 82 : id == "o" ? 51 : 38
      b.translatesAutoresizingMaskIntoConstraints = true
      b.frame = CGRect(x: x, y: 5, width: w, height: 36)
      b.isBordered = false
      b.wantsLayer = true
      b.layer?.cornerRadius = 7
      b.focusRingType = .none
      b.image = b.image?.withSymbolConfiguration(.init(pointSize: 16, weight: .medium))
      if id == "c" {
        b.title = "✓  复制"
        b.layer?.backgroundColor = mint.cgColor
      }
      if id == "o" { b.title = "OCR" }
      b.font = .systemFont(ofSize: 14, weight: .semibold)
      shelf.addSubview(b)
      x += w
    }
    width = x + 6
    layoutShelf()
  }
  required init?(coder: NSCoder) { fatalError() }
  func layoutShelf() {
    shelf.frame = shelfFrame(area, in: bounds, width: width)
    shelf.bounds = CGRect(x: 0, y: 0, width: width, height: 46)
    needsDisplay = true
    window?.invalidateCursorRects(for: self)
  }
  override func resetCursorRects() {
    addCursorRect(bounds, cursor: .crosshair)
    if canvas.tool == "v" {
      addCursorRect(area, cursor: .openHand)
      for x in [area.minX, area.maxX] {
        addCursorRect(
          CGRect(x: x - 5, y: area.minY, width: 10, height: area.height), cursor: .resizeLeftRight)
      }
      for y in [area.minY, area.maxY] {
        addCursorRect(
          CGRect(x: area.minX, y: y - 5, width: area.width, height: 10), cursor: .resizeUpDown)
      }
    }
    if !shelf.isHidden { addCursorRect(shelf.frame, cursor: .arrow) }
  }
  override func draw(_ dirtyRect: NSRect) {
    paint(image, in: bounds)
    NSColor.black.withAlphaComponent(0.42).setFill()
    bounds.fill()
    mint.setStroke()
    NSBezierPath(rect: area.insetBy(dx: -0.5, dy: -0.5)).stroke()
    if canvas.tool == "v" {
      for x in [area.minX, area.midX, area.maxX] {
        for y in [area.minY, area.midY, area.maxY] where x != area.midX || y != area.midY {
          let dot = CGRect(x: x - 4, y: y - 4, width: 8, height: 8)
          NSColor.white.setFill()
          dot.fill()
          NSBezierPath(rect: dot).stroke()
        }
      }
    }
    let label = "\(Int(pixels.width)) × \(Int(pixels.height))" as NSString
    let attrs: [NSAttributedString.Key: Any] = [
      .font: NSFont.monospacedDigitSystemFont(ofSize: 12, weight: .semibold),
      .foregroundColor: NSColor.white,
    ]
    let w = label.size(withAttributes: attrs).width + 20
    let badge = CGRect(
      x: min(bounds.width - w - 4, max(4, area.minX)), y: area.minY - 32, width: w, height: 24)
    if badge.minY > 0 && (shelf.isHidden || !badge.intersects(shelf.frame)) {
      navy.setFill()
      NSBezierPath(roundedRect: badge, xRadius: 5, yRadius: 5).fill()
      label.draw(at: CGPoint(x: badge.minX + 10, y: badge.minY + 4), withAttributes: attrs)
    }
  }
  override func hitTest(_ point: NSPoint) -> NSView? {
    let hit = super.hitTest(point)
    if hit === canvas && canvas.tool == "v" {
      let p = canvas.convert(point, from: superview)
      if NSApp.currentEvent?.modifierFlags.contains(.shift) == true || canvas.hit(p) == nil {
        return self
      }
    }
    return hit
  }
  override func mouseDown(with e: NSEvent) {
    canvas.finishText()
    canvas.selected = nil
    canvas.needsDisplay = true
    window?.makeFirstResponder(canvas)
    origin = convert(e.locationInWindow, from: nil)
    initial = area
    let near = area.insetBy(dx: -6, dy: -6).contains(origin)
    left = near && abs(origin.x - area.minX) <= 6
    right = near && !left && abs(origin.x - area.maxX) <= 6
    top = near && abs(origin.y - area.minY) <= 6
    bottom = near && !top && abs(origin.y - area.maxY) <= 6
    moving = area.contains(origin) && !(left || right || top || bottom)
    if moving && e.clickCount == 2 {
      accept?()
      return
    }
    adjusting = true
  }
  override func mouseDragged(with e: NSEvent) {
    guard adjusting else { return }
    let p = convert(e.locationInWindow, from: nil)
    var r = initial
    if moving {
      r.origin.x = max(0, min(bounds.width - r.width, initial.minX + p.x - origin.x))
      r.origin.y = max(0, min(bounds.height - r.height, initial.minY + p.y - origin.y))
    } else if left || right || top || bottom {
      let a = CGPoint(x: left ? p.x : initial.minX, y: top ? p.y : initial.minY)
      let b = CGPoint(x: right ? p.x : initial.maxX, y: bottom ? p.y : initial.maxY)
      r = box(a, b)
    } else {
      r = box(origin, p)
    }
    change(r.integral.intersection(bounds))
  }
  override func mouseUp(with e: NSEvent) { adjusting = false }
  override func rightMouseDown(with e: NSEvent) { window?.close() }
  func change(_ r: CGRect) {
    guard r.width >= 4, r.height >= 4, r != area else { return }
    let scale = canvas.doc.scale
    guard let part = image.cropping(to: r.applying(.init(scaleX: scale, y: scale))) else { return }
    // Keep marks and undo history anchored to the same pixels in the frozen screen.
    let dx = area.minX - r.minX
    let dy = area.minY - r.minY
    func shiftMarks(_ marks: [Mark]) -> [Mark] { marks.map { $0.translated(dx, dy) } }
    canvas.doc = Document(image: part, scale: scale, marks: shiftMarks(canvas.doc.marks))
    canvas.past = canvas.past.map(shiftMarks)
    canvas.future = canvas.future.map(shiftMarks)
    canvas.frame = r
    canvas.needsDisplay = true
    layoutShelf()
  }
}
