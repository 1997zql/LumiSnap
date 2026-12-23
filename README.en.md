# LumiSnap · 轻截

A portable screenshot tool for Windows 10 and 11 x64. One executable of about **95 KB** handles scrolling capture, editable annotations, pinned screenshots and offline OCR. The interface is in Simplified Chinese.

**[Download for Windows x64](https://github.com/1997zql/LumiSnap/releases/latest)** · [Report a problem or suggest a feature](https://github.com/1997zql/LumiSnap/issues/new/choose) · [简体中文](README.md)

![Two steps highlighted on a sample form with numbered callouts, a note and a solid redaction](docs/标注预览.png)

## Take a screenshot

1. Under **Assets**, download `LumiSnap.exe` and run it. The binary is unsigned. You can also build it locally. The first launch opens hotkey settings. Click **收起到托盘** to minimize to the tray.
2. Press **Alt + A**, then drag to capture a region or click to select a visible window.
3. Press **R** to draw multiple boxes, **N** to number steps or **T** to type. Press **Enter** to finish typing.
4. Press **Enter** to copy the screenshot or **Ctrl + S** to save a PNG. Press **Esc** to cancel.

Right-click the tray icon to change either global shortcut, take a delayed screenshot, reopen the last capture or exit.

| Action | Shortcut |
| --- | --- |
| Open the Windows clipboard history panel | **Alt + V** (global) |
| Move or resize the selection | **V** |
| Edit an annotation or change its text | **E**, then select it or double-click the text |
| Draw an arrow or write freehand | **A** or **P** |
| Cover sensitive content with a solid block | **M** |
| Undo or redo | **Ctrl + Z** or **Ctrl + Y** |
| Recognize text locally and copy it | **O**, then **Ctrl + Enter** |
| Pin the image above other windows | **F**, then scroll to zoom or double-click to close |
| Capture a scrolling page | **L**, slowly scroll down in the original app, then press the capture hotkey again |

For scrolling captures, exclude sidebars, animations and scrollbars. Keep at least one third of the previous frame visible between scrolls. Repeated rows and flat areas can confuse matching. Images are limited to 24 million pixels and 30,000 pixels in height.

## Local data

OCR uses the Windows OCR component, preferring Simplified Chinese when available. LumiSnap does not upload screenshots. It opens the native Windows clipboard history panel without reading or storing the history. Windows controls history retention and sync.

**The last capture remains editable in memory for five minutes, including the original pixels beneath redactions.** Right-click the tray icon and choose **清除上一张** to discard that copy immediately. This leaves exported files and the Windows clipboard untouched. Check coverage before sharing. Exported screenshots have flattened annotations and OCR skips solid redactions.

## Build and test

Use 64-bit Windows PowerShell 5.1 or PowerShell 7 on Windows with .NET Framework 4.8 or later. Run `.\build.ps1` from the repository root to create `dist\轻截.exe`. The build uses the system C# compiler and Windows metadata. The test suite requires Simplified Chinese OCR and an interactive desktop.

```powershell
.\build.ps1 -Tests
.\obj\LumiSnap.Tests.exe
.\obj\LumiSnap.Tests.exe --tray .\dist\轻截.exe
```

Feedback on scrolling capture and mixed-DPI displays is especially welcome. You can write in English or Chinese. Please use sample data in public screenshots.

[Contributing](CONTRIBUTING.md) · [MIT License](LICENSE)
