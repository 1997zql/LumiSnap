import Cocoa
import Vision

func copyImage(_ image: CGImage) {
  NSPasteboard.general.clearContents()
  NSPasteboard.general.writeObjects([NSImage(cgImage: image, size: .zero)])
}
func saveImage(_ image: CGImage) -> Bool {
  let panel = NSSavePanel()
  panel.allowedContentTypes = [.png]
  panel.nameFieldStringValue = "轻截-\(Int(Date().timeIntervalSince1970)).png"
  guard panel.runModal() == .OK, let url = panel.url else { return false }
  do {
    guard let data = NSBitmapImageRep(cgImage: image).representation(using: .png, properties: [:])
    else { throw CocoaError(.fileWriteUnknown) }
    try data.write(to: url, options: .atomic)
    return true
  } catch {
    NSApp.presentError(error)
    return false
  }
}

final class Pin: NSImageView {
  override var acceptsFirstResponder: Bool { true }
  let original: CGImage
  init(_ img: CGImage, _ size: CGSize) {
    original = img
    super.init(frame: CGRect(origin: .zero, size: size))
    image = NSImage(cgImage: img, size: size)
    imageScaling = .scaleProportionallyUpOrDown
  }
  required init?(coder: NSCoder) { fatalError() }
  override func mouseDown(with e: NSEvent) {
    if e.clickCount == 2 { window?.close() } else { window?.performDrag(with: e) }
  }
  override func scrollWheel(with e: NSEvent) {
    guard let w = window else { return }
    let factor = exp(max(-0.15, min(0.15, e.scrollingDeltaY * 0.012)))
    let size = CGSize(width: bounds.width * factor, height: bounds.height * factor)
    if max(size.width, size.height) > 48 && max(size.width, size.height) < 8000 {
      w.setFrame(
        CGRect(
          x: w.frame.midX - size.width / 2, y: w.frame.midY - size.height / 2, width: size.width,
          height: size.height), display: true)
    }
  }
  override func keyDown(with e: NSEvent) {
    if e.keyCode == 53 { window?.close() }
    if e.modifierFlags.contains(.command) {
      if e.keyCode == 8 { copyImage(original) }
      if e.keyCode == 1 { _ = saveImage(original) }
    }
  }
}

func recognize(_ image: CGImage) throws -> String {
  let request = VNRecognizeTextRequest()
  request.recognitionLanguages = ["zh-Hans", "en-US"]
  request.recognitionLevel = .accurate
  request.usesLanguageCorrection = false
  try VNImageRequestHandler(cgImage: image).perform([request])
  return (request.results ?? []).compactMap { $0.topCandidates(1).first?.string }.joined(
    separator: "\n")
}

final class Editor: NSWindowController {
  let canvas: Canvas
  var finish: ((Document, String, CGImage) -> Void)?
  var inline: Inline?
  var startLong: ((Document, CGRect) -> Void)?
  var buttons = [String: NSButton]()
  let colors: [NSColor] = [.systemRed, .systemBlue, .systemGreen, .systemYellow, .white, .black]
  var colorIndex = 0
  init(
    _ d: Document, allowLong: Bool, overlay: NSWindow? = nil, frozen: CGImage? = nil,
    area: CGRect = .zero
  ) {
    canvas = Canvas(d)
    let avail = NSScreen.main!.visibleFrame
    let size = CGSize(
      width: min(avail.width - 40, max(830, d.size.width + 30)),
      height: min(avail.height - 60, max(320, d.size.height + 90)))
    let w =
      overlay
      ?? NSWindow(
        contentRect: CGRect(origin: .zero, size: size),
        styleMask: [.titled, .closable, .resizable],
        backing: .buffered, defer: false)
    super.init(window: w)
    w.title = "轻截    ·    \(d.image.width) × \(d.image.height) px"
    if overlay == nil { w.minSize = CGSize(width: 830, height: 250) }
    w.isReleasedWhenClosed = false
    let scroll = NSScrollView()
    scroll.hasVerticalScroller = true
    scroll.hasHorizontalScroller = true
    scroll.drawsBackground = false
    if overlay == nil { scroll.documentView = canvas }
    scroll.allowsMagnification = true
    scroll.minMagnification = 0.1
    scroll.maxMagnification = 5
    let bar = NSStackView()
    bar.spacing = 4
    var tools = [NSButton]()
    for (key, name, symbol) in [
      ("v", "移动选区", "arrow.up.and.down.and.arrow.left.and.right"), ("e", "选择、移动或删除", "cursorarrow"),
      ("r", "矩形", "rectangle"), ("a", "箭头", "arrow.up.right"),
      ("p", "画笔", "pencil.tip"), ("t", "文字", "textformat"), ("n", "编号", "number.circle"),
      ("m", "实心遮挡", "rectangle.fill"), ("b", "马赛克", "checkerboard.rectangle"),
      ("color", "切换颜色", "circle.fill"), ("width", "切换粗细与颗粒", "lineweight"),
      ("z", "撤销", "arrow.uturn.backward"), ("y", "重做", "arrow.uturn.forward"),
      ("l", "长截图", ""), ("o", "识字", ""), ("f", "贴图", ""), ("s", "保存", ""), ("x", "取消", "xmark"),
      ("c", "复制", ""),
    ] {
      if key == "l" && !allowLong { continue }
      if overlay == nil && ["v", "x"].contains(key) { continue }
      let symbol =
        overlay == nil
        ? symbol
        : (["l": "arrow.up.and.down.square", "f": "pin", "s": "arrow.down.to.line"][key] ?? symbol)
      let b = NSButton(title: name, target: self, action: #selector(tap(_:)))
      b.identifier = NSUserInterfaceItemIdentifier(key)
      b.toolTip = name + (key.count == 1 ? "  " + key.uppercased() : "")
      b.bezelStyle = .rounded
      if !symbol.isEmpty {
        b.image = NSImage(systemSymbolName: symbol, accessibilityDescription: name)
        b.imagePosition = .imageOnly
        b.isBordered = false
        if overlay == nil {
          b.widthAnchor.constraint(equalToConstant: 31).isActive = true
          b.heightAnchor.constraint(equalToConstant: 30).isActive = true
        }
      }

      buttons[key] = b
      if overlay == nil { bar.addArrangedSubview(b) } else { tools.append(b) }
    }
    if let overlay, let frozen {
      let stage = Inline(canvas, image: frozen, area: area, size: overlay.frame.size, tools: tools)
      inline = stage
      stage.accept = { [weak self] in self?.run("c") }
      overlay.contentView = stage
      overlay.level = NSWindow.Level(rawValue: NSWindow.Level.statusBar.rawValue + 1)
    } else {
      let root = w.contentView!
      for v in [scroll, bar] {
        v.translatesAutoresizingMaskIntoConstraints = false
        root.addSubview(v)
      }
      NSLayoutConstraint.activate([
        scroll.topAnchor.constraint(equalTo: root.topAnchor),
        scroll.leadingAnchor.constraint(equalTo: root.leadingAnchor),
        scroll.trailingAnchor.constraint(equalTo: root.trailingAnchor),
        scroll.bottomAnchor.constraint(equalTo: bar.topAnchor, constant: -10),
        bar.bottomAnchor.constraint(equalTo: root.bottomAnchor, constant: -10),
        bar.centerXAnchor.constraint(equalTo: root.centerXAnchor),
      ])
    }
    canvas.command = { [weak self] e in
      if e.keyCode == 36 || e.keyCode == 76 {
        self?.run("c")
        return
      }
      if let stage = self?.inline {
        if e.keyCode == 48 {
          stage.shelf.isHidden.toggle()
          stage.layoutShelf()
          return
        }
        if e.keyCode == 0 && e.modifierFlags.contains(.command) {
          stage.change(stage.bounds)
          return
        }
        if e.charactersIgnoringModifiers?.lowercased() == "v" && !e.modifierFlags.contains(.command)
        {
          self?.run("v")
          return
        }
      }
      if e.keyCode == 53 {
        self?.close()
        return
      }
      let cmd = e.modifierFlags.contains(.command)
      let k = e.charactersIgnoringModifiers?.lowercased() ?? ""
      if cmd && k == "z" && e.modifierFlags.contains(.shift) {
        self?.run("y")
      } else if cmd
        ? ["z", "y", "s", "c"].contains(k)
        : ["r", "e", "a", "p", "t", "n", "m", "b", "o", "l", "f"].contains(k)
      {
        self?.run(k)
      }
    }
    updateBar()
    if overlay == nil { w.center() }
    w.makeFirstResponder(canvas)
    scroll.contentView.scroll(to: .zero)
  }
  required init?(coder: NSCoder) { fatalError() }
  func updateBar() {
    for (k, b) in buttons where b.image != nil {
      b.contentTintColor =
        k == "color" ? canvas.ink : (k == canvas.tool ? .controlAccentColor : .labelColor)
    }
    if let inline {
      for (key, b) in buttons {
        let selected = key == canvas.tool
        if key != "c" {
          b.layer?.backgroundColor =
            selected ? NSColor.systemMint.withAlphaComponent(0.23).cgColor : nil
        }
        b.contentTintColor =
          key == "color" ? canvas.ink : key == "c" ? NSColor.black : selected ? .systemMint : .white
      }
      inline.layoutShelf()
    }
    buttons["width"]?.toolTip = "粗细 \(Int(canvas.thickness)) px · 点击切换"
  }
  @objc func tap(_ b: NSButton) { run(b.identifier!.rawValue) }
  func run(_ k: String) {
    canvas.finishText(k != "x")
    window?.makeFirstResponder(canvas)
    switch k {
    case "x":
      close()
      return
    case "color", "width":
      let menu = NSMenu()
      let color = k == "color"
      let pixel = canvas.selected.map { canvas.doc.marks[$0].kind == "b" } ?? (canvas.tool == "b")
      let names =
        color
        ? ["红色", "蓝色", "绿色", "黄色", "白色", "黑色"]
        : pixel ? ["细颗粒", "中颗粒", "粗颗粒"] : ["细线", "标准", "粗线"]
      for (i, name) in names.enumerated() {
        let item = menu.addItem(withTitle: name, action: #selector(style(_:)), keyEquivalent: "")
        item.target = self
        item.tag = color ? i : i + 10
        if color {
          item.image = NSImage(size: CGSize(width: 16, height: 16), flipped: false) {
            [colors] rect in
            colors[i].setFill()
            NSBezierPath(ovalIn: rect.insetBy(dx: 1, dy: 1)).fill()
            return true
          }
        }
      }
      let b = buttons[k]!
      menu.popUp(positioning: nil, at: CGPoint(x: 0, y: b.bounds.maxY), in: b)
    case "z", "y": canvas.undo(k == "y")
    case "l":
      if canvas.doc.marks.isEmpty {
        if let inline { startLong?(canvas.doc, inline.pixels) }
      } else {
        let level = window?.level
        window?.level = .normal
        defer { if let level { window?.level = level } }
        let a = NSAlert()
        a.messageText = "请先撤销标注，再开始长截图"
        a.runModal()
      }
    case "o": ocr()
    case "f", "s", "c":
      let image = canvas.doc.output()
      if k == "s" {
        let level = window?.level
        window?.level = .normal
        let saved = saveImage(image)
        if let level { window?.level = level }
        if !saved { return }
      }
      if k == "c" { copyImage(image) }
      finish?(canvas.doc, k, image)
      close()
    default:
      canvas.tool = k
      canvas.selected = nil
      canvas.needsDisplay = true
    }
    updateBar()
  }
  @objc func style(_ item: NSMenuItem) {
    let color = item.tag < 10
    if color {
      colorIndex = item.tag
      canvas.ink = colors[item.tag]
    } else {
      canvas.thickness = [CGFloat(1), 3, 5][item.tag - 10]
    }
    if let i = canvas.selected {
      canvas.record()
      if color {
        canvas.doc.marks[i].color = canvas.ink
      } else {
        canvas.doc.marks[i].width = canvas.thickness
      }
      canvas.needsDisplay = true
    }
    updateBar()
  }
  func ocr() {
    guard buttons["o"]?.isEnabled == true else { return }
    buttons["o"]?.isEnabled = false
    let img = canvas.doc.output(ocr: true)
    DispatchQueue.global(qos: .userInitiated).async { [weak self] in
      let result = Result { try recognize(img) }
      DispatchQueue.main.async { [weak self] in
        guard let self, self.window?.isVisible == true else { return }
        self.buttons["o"]?.isEnabled = true
        let level = self.window?.level
        self.window?.level = .normal
        defer { if let level { self.window?.level = level } }
        let alert = NSAlert()
        alert.messageText = "识别结果 · 可修改后复制"
        let scroll = NSScrollView(frame: NSRect(x: 0, y: 0, width: 440, height: 220))
        let text = NSTextView(frame: scroll.bounds)
        text.isRichText = false
        text.font = .systemFont(ofSize: 15)
        text.autoresizingMask = [.width]
        text.textContainer?.widthTracksTextView = true
        scroll.hasVerticalScroller = true
        scroll.documentView = text
        do { text.string = try result.get() } catch {
          NSApp.presentError(error)
          return
        }
        if text.string.isEmpty { alert.messageText = "未识别出文字" }
        alert.accessoryView = scroll
        let copy = alert.addButton(withTitle: "复制文字")
        copy.keyEquivalent = "\r"
        copy.keyEquivalentModifierMask = [.command]
        alert.addButton(withTitle: "返回")
        alert.window.initialFirstResponder = text
        if alert.runModal() == .alertFirstButtonReturn && !text.string.isEmpty {
          NSPasteboard.general.clearContents()
          NSPasteboard.general.setString(text.string, forType: .string)
        }
      }
    }
  }
}
