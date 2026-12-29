import Carbon
import Cocoa

final class App: NSObject, NSApplicationDelegate, NSWindowDelegate {
  let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
  var hot: EventHotKeyRef?
  var editor: Editor?, overlay: NSWindow?, welcome: NSWindow?
  var pins = [NSWindow]()
  var recent: Document?, expire: Timer?, delayed: Timer?
  var busy = false
  var previous: NSRunningApplication?
  var rolling: Task<Void, Never>?
  var combo = 0
  let combos = ["⌥ A", "⌥ ⇧ A", "⌃ ⌥ A"]
  let modifiers = [optionKey, optionKey | shiftKey, controlKey | optionKey]
  func applicationDidFinishLaunching(_ notification: Notification) {
    if CommandLine.arguments.contains("--screen-test") {
      Task { @MainActor in
        do {
          try await screenTest()
          exit(0)
        } catch {
          print("FAIL screen test", error.localizedDescription)
          exit(1)
        }
      }
      return
    }
    item.button?.image = NSImage(systemSymbolName: "viewfinder", accessibilityDescription: "轻截")
    item.button?.toolTip = "轻截 LumiSnap"
    InstallEventHandler(
      GetApplicationEventTarget(),
      { _, _, _ in
        app.trigger()
        return noErr
      }, 1,
      [
        EventTypeSpec(
          eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
      ], nil, nil)
    let index = UserDefaults.standard.integer(forKey: "combo")
    register(index)
    menu()
    if !UserDefaults.standard.bool(forKey: "seen") || hot == nil { showWelcome() }
  }
  func register(_ i: Int) {
    if hot != nil && i == combo { return }
    var ref: EventHotKeyRef?
    if RegisterEventHotKey(
      UInt32(kVK_ANSI_A), UInt32(modifiers[i]),
      EventHotKeyID(signature: 0x4C55_4D49, id: UInt32(i + 1)), GetApplicationEventTarget(), 0, &ref
    ) == noErr {
      if let hot { UnregisterEventHotKey(hot) }
      hot = ref
      combo = i
      UserDefaults.standard.set(i, forKey: "combo")
    } else {
      let a = NSAlert()
      a.messageText = "快捷键 \(combos[i]) 已被占用"
      a.informativeText = "请从轻截菜单选择其他组合键。"
      a.runModal()
    }
  }
  func menu() {
    let m = NSMenu()
    func add(_ title: String, _ action: Selector) -> NSMenuItem {
      let entry = m.addItem(withTitle: title, action: action, keyEquivalent: "")
      entry.target = self
      return entry
    }
    _ = add(
      rolling != nil ? "完成长截图" : "开始截图    " + (hot == nil ? "" : combos[combo]), #selector(trigger))
    if rolling == nil {
      _ = add(delayed == nil ? "3 秒后截图" : "取消倒计时", #selector(delay))
      m.addItem(.separator())
      add("重新编辑上一张", #selector(reopen)).isEnabled = recent != nil
      add("清除上一张", #selector(clear)).isEnabled = recent != nil
      m.addItem(.separator())
      let sub = NSMenu()
      for (i, name) in combos.enumerated() {
        let entry = sub.addItem(withTitle: name, action: #selector(change(_:)), keyEquivalent: "")
        entry.tag = i
        entry.target = self
        entry.state = (hot != nil && i == combo) ? .on : .off
      }
      let parent = NSMenuItem()
      parent.title = "截图快捷键"
      parent.submenu = sub
      m.addItem(parent)
      _ = add("使用说明", #selector(showWelcome))
    }
    m.addItem(.separator())
    _ = add("退出轻截", #selector(quit))
    item.menu = m
  }
  @objc func quit() { NSApp.terminate(nil) }
  @objc func change(_ sender: NSMenuItem) {
    register(sender.tag)
    menu()
  }
  @objc func showWelcome() {
    let w = NSWindow(
      contentRect: NSRect(x: 0, y: 0, width: 448, height: 306), styleMask: [.titled, .closable],
      backing: .buffered, defer: false)
    w.title = "轻截 · LumiSnap"
    w.isReleasedWhenClosed = false
    let root = w.contentView!
    func label(_ title: String, _ y: Int, _ size: CGFloat, _ bold: Bool = false) {
      let l = NSTextField(labelWithString: title)
      l.font = .systemFont(ofSize: size, weight: bold ? .semibold : .regular)
      l.frame = NSRect(x: 28, y: y, width: 400, height: 34)
      root.addSubview(l)
    }
    label("按 " + (hot == nil ? "菜单栏截图按钮" : combos[combo]) + " 开始截图", 244, 24, true)
    label("拖动框选，按 V 调整选区，双击复制，Tab 隐藏工具栏。", 205, 14)
    label("R 画框     A 箭头     T 文字     N 编号     M 遮挡     B 马赛克", 170, 13)
    label("O 识字     F 贴图     L 长截图     ↩ 复制     ⌘ S 保存", 143, 13)
    label("首次截图请允许屏幕录制。关闭此窗口后，轻截留在菜单栏。", 100, 12)
    let demo = NSButton(title: "试用标注", target: self, action: #selector(example))
    let go = NSButton(title: "开始截图", target: self, action: #selector(trigger))
    go.keyEquivalent = "\r"
    for (i, b) in [demo, go].enumerated() {
      b.frame = NSRect(x: 196 + i * 112, y: 30, width: 108, height: 38)
      root.addSubview(b)
    }
    welcome?.close()
    welcome = w
    w.center()
    NSApp.activate()
    w.makeKeyAndOrderFront(nil)
    UserDefaults.standard.set(true, forKey: "seen")
  }
  func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool
  {
    if !busy && overlay == nil && editor == nil && rolling == nil { showWelcome() }
    return true
  }
  @objc func example() {
    welcome?.close()
    guard let screen = NSScreen.main else { return }
    let frame = screen.frame
    let scale = screen.backingScaleFactor
    let area = CGRect(
      x: floor((frame.width - 750) / 2), y: floor((frame.height - 380) / 2), width: 750, height: 380
    ).intersection(CGRect(origin: .zero, size: frame.size))
    let pixels = area.applying(.init(scaleX: scale, y: scale))
    let frozen = bitmap(Int(frame.width * scale), Int(frame.height * scale)) {
      NSColor.windowBackgroundColor.setFill()
      CGRect(x: 0, y: 0, width: frame.width * scale, height: frame.height * scale).fill()
      paint(sample(), in: pixels)
    }
    let w = KeyWindow(contentRect: frame, styleMask: .borderless, backing: .buffered, defer: false)
    edit(
      Document(image: frozen.cropping(to: pixels)!, scale: scale), region: area, overlay: w,
      frozen: frozen)
  }
  @objc func clear() {
    recent = nil
    expire?.invalidate()
    menu()
  }
  @objc func reopen() { if let recent { edit(recent) } }
  @objc func delay() {
    if let delayed {
      delayed.invalidate()
      self.delayed = nil
    } else {
      welcome?.close()
      delayed = Timer.scheduledTimer(withTimeInterval: 3, repeats: false) { _ in app.trigger() }
    }
    menu()
  }
  @objc func trigger() {
    if let rolling {
      rolling.cancel()
      return
    }
    guard !busy, overlay == nil, NSApp.modalWindow == nil else { return }
    if editor?.window?.isVisible == true {
      editor?.showWindow(nil)
      NSApp.activate()
      return
    }
    delayed?.invalidate()
    delayed = nil
    menu()
    welcome?.orderOut(nil)
    welcome = nil
    busy = true
    // Ask macOS once, before starting ScreenCaptureKit. Avoid a second modal over
    // the system prompt, and distinguish capture failures from permission errors.
    if !CGPreflightScreenCaptureAccess() && !CGRequestScreenCaptureAccess() {
      busy = false
      NSWorkspace.shared.open(
        URL(
          string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture")!)
      return
    }
    previous = NSWorkspace.shared.frontmostApplication
    Task { @MainActor [self] in
      defer { busy = false }
      do {
        try await Task.sleep(nanoseconds: 200_000_000)
        let s = try await Source.current()
        let img = try await s.grab()
        let v = Selection(s, img)
        let w = KeyWindow(
          contentRect: s.screen.frame, styleMask: .borderless, backing: .buffered, defer: false)
        w.isReleasedWhenClosed = false
        w.level = .screenSaver
        w.acceptsMouseMovedEvents = true
        w.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        w.contentView = v
        overlay = w
        v.pick = { [weak self] rect in
          guard let self else { return }
          let overlay = self.overlay
          self.overlay = nil
          let scale = s.screen.backingScaleFactor
          guard let rect, let part = img.cropping(to: rect.applying(.init(scaleX: scale, y: scale)))
          else {
            overlay?.close()
            self.previous?.activate()
            return
          }
          self.edit(
            Document(image: part, scale: scale), source: s, region: rect, overlay: overlay,
            frozen: img)
        }
        NSApp.activate()
        w.makeKeyAndOrderFront(nil)
        w.makeFirstResponder(v)
      } catch {
        let a = NSAlert()
        a.messageText = "无法截取屏幕"
        a.informativeText = error.localizedDescription
        a.addButton(withTitle: "好")
        a.runModal()
      }
    }
  }
  func edit(
    _ doc: Document, source: Source? = nil, region: CGRect = .zero, overlay: NSWindow? = nil,
    frozen: CGImage? = nil
  ) {
    editor?.close()
    let ed = Editor(doc, allowLong: source != nil, overlay: overlay, frozen: frozen, area: region)
    editor = ed
    ed.window?.delegate = self
    if let source { ed.startLong = { [weak self] d, pixels in self?.start(d, source, pixels) } }
    ed.finish = { [weak self] d, k, img in
      guard let self else { return }
      self.clear()
      self.recent = d
      self.menu()
      self.expire = Timer.scheduledTimer(withTimeInterval: 300, repeats: false) { _ in app.clear() }
      if k == "f" {
        let size = d.size
        let w = KeyWindow(
          contentRect: CGRect(origin: .zero, size: size), styleMask: .borderless,
          backing: .buffered, defer: false)
        let v = Pin(img, size)
        w.isReleasedWhenClosed = false
        w.delegate = self
        w.level = .floating
        w.hasShadow = true
        w.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        w.contentView = v
        if let stage = self.editor?.inline, let win = stage.window {
          w.setFrame(win.convertToScreen(stage.convert(stage.area, to: nil)), display: false)
        } else {
          w.center()
        }
        self.pins.append(w)
        w.makeKeyAndOrderFront(nil)
        w.makeFirstResponder(v)
      } else {
        self.previous?.activate()
      }
    }
    NSApp.activate()
    ed.showWindow(nil)
  }
  func windowWillClose(_ notification: Notification) {
    guard let w = notification.object as? NSWindow else { return }
    pins.removeAll { $0 === w }
    if editor?.window === w { editor = nil }
  }
  func start(_ doc: Document, _ source: Source, _ rect: CGRect) {
    editor?.close()
    previous?.activate()
    item.button?.title = " 滚动中"
    rolling = Task { @MainActor [self] in
      var whole = doc.image
      var last = signature(doc.image)
      var deadline = Date().addingTimeInterval(120)
      while !Task.isCancelled && Date() < deadline {
        do {
          try await Task.sleep(nanoseconds: 400_000_000)
          if let previous, previous.processIdentifier != ProcessInfo.processInfo.processIdentifier,
            previous.processIdentifier != NSWorkspace.shared.frontmostApplication?.processIdentifier
          {
            continue
          }
          guard let next = try await source.grab().cropping(to: rect),
            next.width == doc.image.width, next.height == doc.image.height
          else { break }
          let sig = signature(next)
          guard let n = shift(last, sig) else {
            if sig != last { item.button?.title = " 请缓慢滚动" }
            continue
          }
          guard whole.height + n <= 30000, (whole.height + n) * whole.width <= 24_000_000 else {
            break
          }
          whole = appendRows(whole, next, n)
          last = sig
          deadline = Date().addingTimeInterval(120)
          item.button?.title = " \(whole.height) px"
        } catch { break }
      }
      item.button?.title = ""
      rolling = nil
      menu()
      edit(Document(image: whole, scale: doc.scale))
    }
    menu()
  }
}

func sample() -> CGImage {
  bitmap(1500, 760) {
    NSColor(calibratedRed: 0.92, green: 0.96, blue: 0.98, alpha: 1).setFill()
    CGRect(x: 0, y: 0, width: 1500, height: 760).fill()
    NSColor.white.setFill()
    NSBezierPath(
      roundedRect: CGRect(x: 80, y: 72, width: 1340, height: 616), xRadius: 36, yRadius: 36
    ).fill()
    for (i, line) in ["LumiSnap   /   标注练习", "设备编号      LS-2026-1234", "用 R 框选编号，按 M 遮挡，再按回车复制。"]
      .enumerated()
    {
      (line as NSString).draw(
        at: CGPoint(x: 155, y: 160 + 155 * i),
        withAttributes: [
          .font: NSFont.systemFont(ofSize: i == 1 ? 62 : 44, weight: .medium),
          .foregroundColor: i == 0 ? NSColor.systemTeal : NSColor.darkGray,
        ])
    }
  }
}
let application = NSApplication.shared
if CommandLine.arguments.contains("--icon") {
  try iconSet(CommandLine.arguments.last!)
  exit(0)
}
let app = App()
application.delegate = app
if CommandLine.arguments.contains("--inline-test") {
  try inlineTests()
  exit(0)
}
if CommandLine.arguments.contains("--test") {
  try tests()
  exit(0)
}
application.run()
