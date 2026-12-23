# 参与轻截 · Contributing to LumiSnap

欢迎用中文或英文[分享体验](https://github.com/1997zql/LumiSnap/issues/new/choose)。遇到长截图接不上、标注错位等问题时，请附上可复现的操作、系统版本、显示缩放和应用名称。用虚构数据演示即可，公开讨论里请勿粘贴真实剪贴板记录或敏感截图。

## 从哪里开始

| 想改进的部分 | 相关源码 |
| --- | --- |
| 托盘、快捷键和剪贴板面板 | `Program.cs`、`Hotkey.cs`、`ClipboardHistory.cs` |
| 框选与工具栏 | `Overlay.cs`、`WindowTargets.cs`、`ToolShelf.cs` |
| 标注和重新编辑 | `Canvas.cs`、`Edit.cs`、`History.cs` |
| 长图采集与拼接 | `Scrolling.cs`、`Stitcher.cs`、`DocumentView.cs` |
| 文字识别和贴图 | `Ocr.cs`、`PinWindow.cs` |

1. Fork 仓库并新建分支。源码位于 `src/`，测试位于 `tests/`。
2. 参考[构建说明](README.md#从源码构建)编译并运行测试。改动界面时，可用合成样图展示效果。
3. 提交 Pull Request，说明使用场景、修改内容、已验证的操作和未覆盖的环境。请保留单文件运行和本机处理截图的特性。

## In English

Issues and pull requests are welcome in English or Chinese. Share reproduction steps, the app and Windows version, and display scaling. Use mock data in public examples. For a code change, fork the repository, create a branch and follow the [build and test instructions](README.en.md#build-and-test). Describe the change and your test results. Please keep the single-file build and on-device image processing intact.
