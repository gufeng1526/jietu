# Jietu Screenshot Tool

[中文说明](README.md) · [Workflow diagram](docs/screenshot-workflow.svg)

Jietu is a Windows screenshot utility built with .NET 8 and WPF. It runs in the background without a main window or a tray icon. Press **`Alt+A`** to capture the primary display. The interface is in Chinese.

![A trip pass with an arrow pointing to the circled gate and a 40-pixel mosaic brush over the booking ID](docs/capture.png)

*This example uses Jietu’s actual controls and a fictional ticket. The blue circle shows the brush footprint.*

## Capture and annotate

1. **Select an area.** Hover over a window to see a sky-blue outline and a dimmed background. Click to select that window, or drag across windows to draw a rectangle. The screen returns to full brightness while you drag. Release to dim the area outside your selection.
2. **Adjust the crop.** Before choosing a drawing tool, drag inside the selection to move it or drag an edge or corner to resize it. The preview shows the screen content under the new bounds as you drag.
3. **Mark up the image.** Choose `▦` and drag the slider to set the brush diameter from 4 to 100 pixels (default 24). Hold the left mouse button and paint to pixelate. The circular cursor follows the brush size.
4. **Copy or save.** Choose `✓` to copy the image for pasting, or `↓` to save a PNG or JPEG file. The image includes your annotations and mosaic strokes. The border, shading, brush cursor and toolbar appear only in the editor.

| Toolbar, left to right | Actions |
| --- | --- |
| `↗`　`▭`　`○`　`▦` | Arrow, rectangle, ellipse, mosaic brush |
| `Aa`　`翻` | Extract text, translate directly |
| `↓`　`✓`　`×` | Save image, copy image, cancel. Right-click or press `Esc` to cancel |

## Extract and translate text

- **Extract text.** Choose `Aa` to recognize text locally. Review, edit and copy the text below the collapsible screenshot preview.
- **Translate in place.** Choose `翻` to replace text in the capture, wrapping each paragraph within its original area. Click again to cancel, or choose **原文** to restore the original. Copy and save include the visible translation.

![Collapsible screenshot preview above the editable text](docs/extract.png)

*The text shown here is an example.*

> **Privacy**　Text recognition runs locally. Translation sends the current source text to the public MyMemory service. The image stays on your device. For sensitive material, use only `Aa` and avoid `翻`. Long text is automatically split into requests of at most 500 UTF-8 bytes and reassembled in order.

## Requirements

- Windows 10 version 2004 (build 19041) or later.
- Building from source requires the .NET 8 SDK. You can use VS Code without installing Visual Studio.
- Local OCR uses [SimdPaddleOCR](https://github.com/sdcb/SimdPaddleOCR) with bundled [PP-OCRv6 Medium](https://github.com/PaddlePaddle/PaddleOCR) models (Apache-2.0). Keep the output directory together. Only the Windows OCR fallback needs installed language components.
- Translation requires internet access. Chinese defaults to English and other languages default to Simplified Chinese. The public service may rate-limit requests or be temporarily unavailable.

## Build and test

Run these commands from the repository root:

```powershell
dotnet build Jietu/Jietu.csproj -c Release
dotnet run --project Checks/Checks.csproj -c Release
```

To test online translation with fixed sample phrases:

```powershell
dotnet run --project Checks/Checks.csproj -c Release -- --online
```

Run the app:

```powershell
dotnet run --project Jietu/Jietu.csproj -c Release
```

Run only one instance at a time to avoid global hotkey conflicts. On startup, the app writes the current `Jietu.exe` path to the current user's Windows startup entry. When temporarily testing a workspace build, be aware that this may change the startup target to the workspace build directory.

## Administrator deployment

The deployment script stops running processes named `Jietu.exe`, copies the Release build to `C:\Windows\Jietu`, updates the current user's startup entry, and starts the new version. It requires an elevated PowerShell session and affects all running processes named `Jietu.exe`.

```powershell
dotnet build Jietu/Jietu.csproj -c Release
.\deploy-to-c-windows.ps1
```

The script does not remove the built-in Windows screenshot tool. `Alt+A` may fail to register if another app already uses it. Jietu has no notification-area icon. To stop it, end `Jietu.exe` from the Details tab in Task Manager. Its startup entry can be disabled from Task Manager's Startup apps page.

## Scope and limitations

- Jietu also tries to register `Win+Shift+S` and falls back to a keyboard hook if registration fails. Behavior depends on your Windows version and other hotkey utilities.
- This repository does not currently include a software license.
