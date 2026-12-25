# 截图工具 Jietu

一款基于 .NET 8 和 WPF 的原生 Windows 截图工具。查看 [English guide](README.en.md)。

![Jietu 截图与编辑流程示意图](docs/screenshot-workflow.svg)

> 上图是功能流程示意，不是程序真实截图。

## 功能

- 按 `Alt+A` 唤起截图。程序也会尝试接管 `Win+Shift+S`，如果系统不允许注册该组合键，会改用键盘钩子拦截。
- 鼠标悬停时以天蓝色边框标出窗口，并压暗窗口外区域。单击可选中窗口，按住左键拖动可自由框选。
- 框选后可拖动选区整体移动，也可拖动四条边或四个角调整范围。拖动预览会显示新范围下的原屏幕画面。
- 截图工具栏提供箭头、矩形、椭圆、像素马赛克画笔、本机文字识别、翻译、复制、保存和取消。
- 马赛克画笔可连续涂抹，直径可从 4 到 100 像素连续调节，默认 24 像素。圆形光标会随画笔直径变化。
- OCR 在本机运行。识别窗口左侧显示截图，右侧显示可编辑文字、复制全文和翻译结果。
- 复制会把最终图片放入剪贴板。点击保存后才选择路径并写入 PNG 或 JPEG 文件。截图成品包含标注和马赛克，不包含编辑遮罩、边框或工具栏。
- 按 `Esc` 或鼠标右键取消当前截图。

## 环境要求

- Windows 10 版本 2004（内部版本 19041）或更高版本。
- .NET 8 SDK。无需完整安装 Visual Studio，可在 VS Code 中编辑和运行。
- 文字识别依赖 Windows 已安装的 OCR 语言组件。识别效果会受图片清晰度、字体和系统语言组件影响。
- 翻译需要联网，使用 MyMemory 公共服务。程序只发送识别到的文字，不发送截图图片。单次请求最多 500 个 UTF-8 字节，公共服务可能限流或暂时不可用。中文默认翻译成英语，其他语言默认翻译成简体中文。

## 构建和检查

在仓库根目录运行：

```powershell
dotnet build Jietu/Jietu.csproj -c Release
dotnet run --project Checks/Checks.csproj -c Release
```

可用固定示例句额外测试在线翻译：

```powershell
dotnet run --project Checks/Checks.csproj -c Release -- --online
```

运行程序：

```powershell
dotnet run --project Jietu/Jietu.csproj -c Release
```

只运行一个版本，避免不同版本同时占用全局快捷键。程序启动时会把当前 `Jietu.exe` 写入当前 Windows 用户的开机启动项。临时测试工作区版本时，注意它可能会把开机启动目标切换到工作区构建目录。

## 管理员部署

部署脚本会先结束名为 `Jietu.exe` 的进程，再将发布构建复制到 `C:\Windows\Jietu`、更新当前用户开机启动项并启动新版本。它需要管理员 PowerShell，并且会影响当前所有名为 `Jietu.exe` 的运行实例。

```powershell
dotnet build Jietu/Jietu.csproj -c Release
.\deploy-to-c-windows.ps1
```

脚本不会移除 Windows 自带的截图工具。若 `Alt+A` 无法注册，通常是被其他程序占用。该应用没有托盘图标，结束后台进程可在任务管理器的“详细信息”页结束 `Jietu.exe`。开机启动可在任务管理器的“启动应用”页禁用。

## 当前范围与限制

- 目前截图范围基于主显示器。
- `Win+Shift+S` 的接管效果可能受 Windows 版本和其他快捷键工具影响。`Alt+A` 也可能与其他程序冲突。
- OCR 和翻译质量、可用性取决于 Windows 语言组件及 MyMemory 公共服务。
- 仓库目前没有附加软件许可证。
