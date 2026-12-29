import Cocoa

func tests() throws {
  let img = sample()
  let d = Document(image: img, scale: 2)
  let raw = signature(img)
  precondition(signature(d.output()) == raw, "orientation")
  var masked = d
  masked.marks = [
    Mark(kind: "m", points: [CGPoint(x: 0, y: 0), CGPoint(x: 750, y: 380)], color: .red, width: 3)
  ]
  precondition(signature(masked.output()).allSatisfy { $0 == 0 }, "mask")
  precondition(signature(masked.output(ocr: true)).allSatisfy { $0 == 0 }, "ocr mask")
  let a = img.cropping(to: CGRect(x: 0, y: 0, width: 1500, height: 600))!
  let b = img.cropping(to: CGRect(x: 0, y: 160, width: 1500, height: 600))!
  precondition(shift(signature(a), signature(b)) == 160, "shift")
  precondition(shift(raw, raw) == nil)
  precondition(
    shift([UInt8](repeating: 255, count: 6400), [UInt8](repeating: 255, count: 6400)) == nil)
  precondition(signature(appendRows(a, b, 160)) == raw, "stitch")
  print("PASS render, mask, overlap, stitch")
  let text = try recognize(img)
  print(text)
  precondition(text.contains("2026"))
  print("PASS OCR")
}

func iconSet(_ directory: String) throws {
  for n in [16, 32, 128, 256, 512] {
    for scale in 1...2 {
      let size = n * scale
      let img = bitmap(size, size) {
        let ctx = NSGraphicsContext.current!.cgContext
        ctx.scaleBy(x: CGFloat(size) / 1024, y: CGFloat(size) / 1024)
        let tile = NSBezierPath(
          roundedRect: CGRect(x: 80, y: 80, width: 864, height: 864), xRadius: 194, yRadius: 194)
        NSGradient(
          starting: NSColor(srgbRed: 0.07, green: 0.78, blue: 0.71, alpha: 1),
          ending: NSColor(srgbRed: 0.02, green: 0.24, blue: 0.51, alpha: 1))!.draw(
            in: tile, angle: 65)
        NSColor.white.setStroke()
        for _ in 0..<4 {
          let path = NSBezierPath()
          path.lineWidth = 64
          path.lineCapStyle = .round
          path.move(to: CGPoint(x: 400, y: 262))
          path.line(to: CGPoint(x: 330, y: 262))
          path.curve(
            to: CGPoint(x: 262, y: 330), controlPoint1: CGPoint(x: 288, y: 262),
            controlPoint2: CGPoint(x: 262, y: 288))
          path.line(to: CGPoint(x: 262, y: 400))
          path.stroke()
          ctx.translateBy(x: 1024, y: 0)
          ctx.rotate(by: .pi / 2)
        }
        NSColor.white.setFill()
        NSBezierPath(ovalIn: CGRect(x: 410, y: 410, width: 204, height: 204)).fill()
      }
      let file = "icon_\(n)x\(n)" + (scale == 2 ? "@2x" : "") + ".png"
      try NSBitmapImageRep(cgImage: img).representation(using: .png, properties: [:])!.write(
        to: URL(fileURLWithPath: directory).appendingPathComponent(file))
    }
  }
}

func inlineTests() throws {
  let img = sample()
  let area = CGRect(x: 110, y: 115, width: 1280, height: 540)
  let frame = CGRect(x: 0, y: 0, width: 1500, height: 760)
  let window = KeyWindow(
    contentRect: frame, styleMask: .borderless, backing: .buffered, defer: false)
  let doc = Document(image: img.cropping(to: area)!, scale: 1)
  let editor = Editor(doc, allowLong: true, overlay: window, frozen: img, area: area)
  let stage = editor.inline!
  precondition(window.contentView === stage && stage.area == area)
  precondition(stage.shelf.frame.maxX == area.maxX && stage.shelf.frame.minY == area.maxY + 10)
  func event(_ type: NSEvent.EventType, _ x: CGFloat, _ y: CGFloat) -> NSEvent {
    NSEvent.mouseEvent(
      with: type, location: CGPoint(x: x, y: frame.height - y), modifierFlags: [], timestamp: 0,
      windowNumber: window.windowNumber, context: nil, eventNumber: 1, clickCount: 1, pressure: 1)!
  }
  func drag(_ x: CGFloat, _ y: CGFloat, _ x1: CGFloat, _ y1: CGFloat) {
    let start = event(.leftMouseDown, x, y)
    let target = stage.hitTest(start.locationInWindow)!
    target.mouseDown(with: start)
    target.mouseDragged(with: event(.leftMouseDragged, x1, y1))
    target.mouseUp(with: event(.leftMouseUp, x1, y1))
  }
  drag(200, 200, 230, 270)
  precondition(stage.area == area.offsetBy(dx: 30, dy: 70))
  precondition(stage.shelf.frame.maxY < stage.area.minY)
  drag(1420, 725, 1320, 625)
  precondition(stage.area.size == CGSize(width: 1180, height: 440))
  editor.run("r")
  drag(430, 300, 930, 410)
  precondition(editor.canvas.doc.marks.count == 1)
  editor.run("v")
  stage.change(area)
  precondition(editor.canvas.doc.marks[0].points[0] == CGPoint(x: 320, y: 185))
  precondition(editor.canvas.doc.output().width == 1280)
  let rep = stage.bitmapImageRepForCachingDisplay(in: stage.bounds)!
  stage.cacheDisplay(in: stage.bounds, to: rep)
  try rep.representation(using: .png, properties: [:])!.write(
    to: URL(fileURLWithPath: "inline-preview.png"))
  stage.change(frame)
  precondition(frame.contains(stage.shelf.frame))
  precondition(editor.canvas.doc.image.height == 760)
  editor.canvas.undo()
  precondition(signature(editor.canvas.doc.output()) == signature(img))
  editor.canvas.undo(true)
  precondition(editor.canvas.doc.marks.first?.points.first == CGPoint(x: 430, y: 300))
  editor.run("r")
  drag(430, 300, 390, 275)
  precondition(editor.canvas.doc.marks.count == 1 && editor.canvas.doc.marks[0].rect.minX == 390)
  drag(600, 275, 620, 290)
  precondition(editor.canvas.doc.marks[0].rect.minX == 410)
  editor.run("a")
  drag(330, 500, 580, 600)
  drag(580, 600, 590, 630)
  precondition(
    editor.canvas.doc.marks.count == 2
      && editor.canvas.doc.marks[1].points[1] == CGPoint(x: 590, y: 630))
  editor.run("t")
  editor.canvas.mouseDown(with: event(.leftMouseDown, 280, 480))
  precondition(editor.canvas.entry != nil)
  editor.canvas.entry?.string = "文字 1"
  editor.canvas.finishText()
  editor.canvas.beginText(editor.canvas.doc.marks[2], at: 2)
  editor.canvas.entry?.string = "文字 2"
  editor.canvas.finishText()
  precondition(editor.canvas.doc.marks.count == 3 && editor.canvas.doc.marks[2].text == "文字 2")
  editor.canvas.undo()
  precondition(editor.canvas.doc.marks[2].text == "文字 1")
  print("PASS direct mark dragging, rectangle and arrow resize, inline text and undo")
  print("PASS overlay, drag, resize, toolbar flip, annotation alignment, export, undo/redo")
}

// Launch explicitly with --screen-test. Only check a visible calibration window;
// never save desktop pixels or replace anything on the user's clipboard.
@MainActor func screenTest() async throws {
  guard CGPreflightScreenCaptureAccess() else { throw CocoaError(.fileReadNoPermission) }
  let source = try await Source.current()
  let frame = source.screen.frame
  let rect = CGRect(x: floor(frame.midX - 240), y: floor(frame.midY - 120), width: 480, height: 240)
  let window = NSWindow(contentRect: rect, styleMask: .borderless, backing: .buffered, defer: false)
  window.isReleasedWhenClosed = false
  window.level = .floating
  window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
  let marker = bitmap(480, 240) {
    NSColor.white.setFill()
    CGRect(x: 0, y: 0, width: 480, height: 240).fill()
    NSColor.black.setFill()
    CGRect(x: 0, y: 0, width: 120, height: 240).fill()
    ("LumiSnap  2468" as NSString).draw(
      at: CGPoint(x: 148, y: 92),
      withAttributes: [.font: NSFont.systemFont(ofSize: 36), .foregroundColor: NSColor.black])
  }
  window.contentView = NSImageView(image: NSImage(cgImage: marker, size: rect.size))
  window.orderFrontRegardless()
  defer { window.close() }
  try await Task.sleep(nanoseconds: 600_000_000)
  let scale = source.screen.backingScaleFactor
  let area = CGRect(
    x: rect.minX - frame.minX, y: frame.maxY - rect.maxY, width: rect.width, height: rect.height)
  let full = try await source.grab()
  guard let crop = full.cropping(to: area.applying(.init(scaleX: scale, y: scale))) else {
    throw CocoaError(.fileReadUnknown)
  }
  let sig = signature(crop)
  guard sig[3] < 40 && sig[20] > 210 && sig[32 * crop.height / 2 + 2] < 40 else {
    throw CocoaError(.fileReadCorruptFile)
  }
  var doc = Document(image: crop, scale: scale)
  doc.marks = [
    Mark(
      kind: "m", points: [CGPoint(x: 130, y: 60), CGPoint(x: 475, y: 190)], color: .red, width: 3)
  ]
  let board = NSPasteboard.withUniqueName()
  defer { board.releaseGlobally() }
  let result = doc.output()
  guard board.writeObjects([NSImage(cgImage: result, size: .zero)]),
    let copy = NSImage(pasteboard: board),
    let pixels = copy.cgImage(forProposedRect: nil, context: nil, hints: nil),
    pixels.width == crop.width, signature(pixels)[32 * crop.height / 2 + 18] < 30
  else { throw CocoaError(.fileWriteUnknown) }
  print(
    "PASS ScreenCaptureKit real display, marker crop, mask, private pasteboard roundtrip, \(crop.width)x\(crop.height)"
  )
}
