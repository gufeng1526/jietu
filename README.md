# 截图工具 Jietu

[English guide](README.en.md) · [操作流程图](docs/screenshot-workflow.svg)

Jietu 是一款用 .NET 8 和 WPF 开发的 Windows 截图工具。启动后它在后台运行，没有主窗口或托盘图标。按 **`Alt+A`** 就能在主屏幕上截图。

![在车票上圈出登车口，用箭头标注并用 40 像素马赛克画笔涂抹预订号](docs/capture.png)

*配图用 Jietu 的实际界面控件和虚构的车票生成。图中的蓝色圆圈表示画笔范围。*

## 截图和标注

1. **选范围。** 鼠标悬停时，天蓝色边框标出窗口，外部变暗。单击选中整个窗口，或按住左键跨窗口拖选。自由拖选时全屏恢复原亮度，松开后选区外变暗。
2. **调位置和大小。** 选标注工具前，拖动选区内部可以平移，拖动四边或四角可以缩放。框内实时显示新位置的画面。
3. **标注或打码。** 点 `▦`，拖动滑块设置画笔直径（4–100 像素，默认 24），再按住左键涂抹。圆形光标跟着大小变化。
4. **复制或保存。** 点 `✓` 复制图片后即可粘贴。点 `↓` 选择路径，保存为 PNG 或 JPEG。成品保留标注和马赛克，边框、遮罩、画笔光标和工具栏只在编辑时显示。

| 工具栏从左到右 | 用途 |
| --- | --- |
| `↗`　`▭`　`○`　`▦` | 箭头、矩形、椭圆、马赛克画笔 |
| `Aa`　`文` | 提取文字、直接翻译 |
| `↓`　`✓`　`×` | 保存图片、复制图片、取消截图。右键或 `Esc` 也能取消 |

## 提取文字与翻译

- **先校对再翻译。** 点 `Aa` 在本机提取文字。对照顶部截图修改原文，点「翻译原文」查看译文。原图可收起，原文和译文可分别复制。
- **直接翻译。** 点工具栏的 `文`，程序识别后立即发送文字并在应用内显示译文。修改原文后可点「重新翻译」。点「返回截图」继续编辑图片。

![顶部预览截图，下方对照原文与译文](docs/review-layout.png)

*图中的原文和译文为演示样例。*

> **隐私提示**　只提取文字时，OCR 在本机完成。翻译会将当前原文发送给 MyMemory 公共服务，截图图片留在本机。涉及敏感信息时，先用 `Aa` 校对并删除敏感文字。长文自动按每段最多 500 个 UTF-8 字节依次翻译并合并。

## 环境要求

- Windows 10 版本 2004（内部版本 19041）或更高版本。
- 从源码构建需要 .NET 8 SDK，可使用 VS Code，无需完整安装 Visual Studio。
- 本机识别使用 [SimdPaddleOCR](https://github.com/sdcb/SimdPaddleOCR) 和内嵌的 [PP-OCRv6 Medium](https://github.com/PaddlePaddle/PaddleOCR) 模型（Apache-2.0）。请保留输出目录内的依赖文件。模型不可用时回退到 Windows OCR，需要对应语言组件。
- 翻译需要联网。中文默认译为英语，其他语言默认译为简体中文。混排判断有误时，在译文旁指定方向后再点翻译，切换方向本身不会发送文字。公共服务可能限流或暂时不可用。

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

- 程序也会尝试注册 `Win+Shift+S`，注册失败时改用键盘钩子拦截。实际效果受 Windows 版本和其他快捷键工具影响。
- 仓库目前没有附加软件许可证。
