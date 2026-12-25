# Jietu Screenshot Tool

A native Windows screenshot utility built with .NET 8 and WPF. Read the [Chinese guide](README.md).

![Jietu screenshot and editing workflow diagram](docs/screenshot-workflow.svg)

> This is a feature-flow illustration, not a screenshot of the running application.

## Features

- Press `Alt+A` to open capture. The app also attempts to take over `Win+Shift+S`; if Windows will not register the shortcut, it falls back to a low-level keyboard hook.
- Hovering a window outlines it in sky blue and dims the area outside it. Click to capture the window, or hold and drag to make a freeform rectangular selection.
- After selecting, drag inside the selection to move it, or drag an edge or corner to resize it. Resize previews reveal the underlying desktop at the new bounds.
- The capture toolbar provides arrow, rectangle, ellipse, pixel-mosaic brush, local text recognition, translation, copy, save, and cancel.
- The mosaic brush paints continuously. Its diameter is adjustable from 4 to 100 pixels, with a default of 24 pixels. The circular cursor preview follows the selected diameter.
- OCR runs locally. The text window shows the screenshot on the left and editable recognized text, copy, and translation results on the right.
- Copy places the finished image on the clipboard. A file is written only after choosing Save and selecting a path, in PNG or JPEG format. Exported images include annotations and mosaic marks, but not the dimming overlay, selection frame, or toolbar.
- Press `Esc` or right-click to cancel the current capture.

## Requirements

- Windows 10 version 2004 (build 19041) or later.
- .NET 8 SDK. Visual Studio is not required. The project can be edited and run in VS Code.
- OCR depends on Windows OCR language components installed on the machine. Results vary with image quality, fonts, and available language components.
- Translation requires an internet connection and uses the public MyMemory service. Only recognized text is sent; the screenshot image is not uploaded. Each request is limited to 500 UTF-8 bytes. The public service may rate-limit requests or be temporarily unavailable. Chinese text defaults to English, and other languages default to Simplified Chinese.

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

- Capture currently uses the primary display.
- `Win+Shift+S` takeover may vary by Windows version and other hotkey utilities. `Alt+A` may also conflict with other apps.
- OCR and translation quality or availability depend on Windows language components and the MyMemory public service.
- This repository does not currently include a software license.
