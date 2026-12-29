import Cocoa

extension Mark {
  var handles: [CGPoint] {
    if kind == "a" { return points }
    guard ["r", "b", "m"].contains(kind) else { return [] }
    return [
      CGPoint(x: rect.minX, y: rect.minY), CGPoint(x: rect.maxX, y: rect.minY),
      CGPoint(x: rect.minX, y: rect.maxY), CGPoint(x: rect.maxX, y: rect.maxY),
    ]
  }
  func handle(at p: CGPoint) -> Int? {
    handles.firstIndex { hypot(p.x - $0.x, p.y - $0.y) <= 7 }
  }
  func hits(_ p: CGPoint) -> Bool {
    let margin = 4 + width / 2
    guard bounds.insetBy(dx: -margin, dy: -margin).contains(p) else { return false }
    if kind == "r" { return !rect.insetBy(dx: margin, dy: margin).contains(p) }
    if kind == "p" || kind == "a" {
      for (a, b) in zip(points, points.dropFirst()) {
        let dx = b.x - a.x
        let dy = b.y - a.y
        let t = max(
          0, min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / max(0.001, dx * dx + dy * dy)))
        if hypot(p.x - a.x - t * dx, p.y - a.y - t * dy) <= margin { return true }
      }
      return false
    }
    return true
  }
}

final class TextEntry: NSTextView {
  var end: ((Bool) -> Void)?
  override func keyDown(with e: NSEvent) {
    if !hasMarkedText() {
      if e.keyCode == 53 {
        end?(false)
        return
      }
      if e.keyCode == 36 || e.keyCode == 76 {
        if e.modifierFlags.contains(.shift) { insertNewline(nil) } else { end?(true) }
        return
      }
      if e.modifierFlags.contains(.command) {
        switch e.keyCode {
        case 0:
          selectAll(nil)
          return
        case 8:
          copy(nil)
          return
        case 9:
          pasteAsPlainText(nil)
          return
        case 7:
          cut(nil)
          return
        default: break
        }
      }
    }
    super.keyDown(with: e)
  }
}
extension Canvas {
  func hit(_ p: CGPoint) -> Int? {
    if let selected, doc.marks[selected].handle(at: p) != nil { return selected }
    return doc.marks.lastIndex { $0.hits(p) }
  }
  func beginText(_ m: Mark, at index: Int? = nil) {
    let input = TextEntry()
    let x = max(0, min(bounds.width - 85, m.points[0].x - 5))
    let y = max(0, min(bounds.height - 36, m.points[0].y - 3))
    input.frame = CGRect(
      x: x, y: y, width: min(bounds.width - x, 520), height: min(bounds.height - y, 96))
    input.isRichText = false
    input.drawsBackground = true
    input.backgroundColor = NSColor.textBackgroundColor.withAlphaComponent(0.94)
    input.font = m.font
    input.textColor = m.color
    input.insertionPointColor = m.color
    input.isVerticallyResizable = false
    input.textContainer?.widthTracksTextView = true
    input.string = m.text
    input.end = { [weak self] accept in self?.finishText(accept) }
    entry = input
    draft = m
    replacing = index
    addSubview(input)
    window?.makeFirstResponder(input)
    input.selectAll(nil)
    needsDisplay = true
  }
  func finishText(_ accept: Bool = true) {
    guard let input = entry, var m = draft else { return }
    let index = replacing
    entry = nil
    draft = nil
    replacing = nil
    window?.makeFirstResponder(self)
    input.removeFromSuperview()
    if accept && !input.string.isEmpty && m.text != input.string {
      record()
      m.text = input.string
      if let index { doc.marks[index] = m } else { doc.marks.append(m) }
    }
    selected = nil
    needsDisplay = true
  }
}
