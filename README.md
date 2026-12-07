<div align="center">
  <img src="website/assets/icon.png" alt="SlidePanel Logo" width="96" height="96" />
  <h1>SlidePanel</h1>
  <p><strong>A lightweight, edge-docked desktop browser panel that slides out on hover — without stealing focus.</strong></p>
  <p>
    <a href="README.md">English</a> ·
    <a href="README.zh-CN.md">简体中文</a>
  </p>
  <p>
    <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20(x64)-2E5985?style=flat-square&logo=windows" alt="Windows 10/11" />
    <img src="https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square&logo=dotnet" alt=".NET 10" />
    <img src="https://img.shields.io/badge/Engine-WebView2-0078D7?style=flat-square&logo=microsoftedge" alt="WebView2" />
    <a href="https://github.com/anyaoqi/SlidePanel/actions/workflows/ci.yml">
      <img src="https://github.com/anyaoqi/SlidePanel/actions/workflows/ci.yml/badge.svg" alt="Windows CI" />
    </a>
  </p>
</div>

---

## ✨ Why SlidePanel?

Switching back and forth with `Alt + Tab` breaks your flow when you only want to ask an AI assistant, translate a phrase, or glance at documentation.

**SlidePanel** stays quietly tucked at the edge of your screen. Move your cursor to the screen edge (or press `Ctrl + Shift + Space`) to slide it out for instant preview — **your active editor, terminal, or game keeps keyboard focus**. Click inside the panel to interact, and move away to let it slide back out of sight.

---

## Preview

| Quick-access home | Interaction settings |
| :---: | :---: |
| [![SlidePanel home in dark mode with a search bar and website shortcuts](imgs/home-blank.png)](imgs/home-blank.png) | [![SlidePanel settings for mouse-edge and global hotkey triggers](imgs/setting.png)](imgs/setting.png) |

| ChatGPT | DeepSeek |
| :---: | :---: |
| [![ChatGPT open in SlidePanel](imgs/chatgpt.png)](imgs/chatgpt.png) | [![DeepSeek open in SlidePanel](imgs/deepseek.png)](imgs/deepseek.png) |

| Google | Baidu Translate |
| :---: | :---: |
| [![Google Search open in SlidePanel](imgs/google.png)](imgs/google.png) | [![Baidu Translate open in SlidePanel](imgs/fanyi.png)](imgs/fanyi.png) |

---

## 🌟 Features

- 🎯 **Non-Intrusive Edge Peek**
  - In **Settings → Interaction → Trigger method**, choose both mouse and hotkey (default), hotkey only, or mouse only. The system tray can always show or hide the panel.
  - When mouse triggering is enabled, hovering at the selected edge or corner opens the docked panel without stealing focus. The optional edge launcher also opens it. The panel collapses when the cursor leaves unless pinned. Hotkey-only mode keeps the panel open when the cursor leaves.
- ⚡ **Precision Timing & Smooth Motion**
  - Customize **Show Delay** and **Hide Delay** (`0 – 2000 ms`) with sliders — sync both with one toggle or tune them independently.
  - Supports multi-monitor seams, taskbar work-area avoidance, per-monitor DPI, and fullscreen foreground suppression.
- 🤖 **Quick Access Home & Built-in Tools**
  - Preloaded Quick Access tiles: **Google**, **Baidu**, **ChatGpt**, **DeepSeek**, **Gemini**, **Doubao**, **Baidu Translate**, **Google Translate**, and **GitHub**.
  - Add custom favorites, star any page into the left rail, switch search engines (Bing / Google / Baidu), open **local PDFs**, jot notes in the offline **Draft** pad, or read the built-in **Guide**.
- 🪟 **Native Windows 11 Acrylic & Flexible Layout**
  - System / Light / Dark themes with live **Acrylic glass transparency** adjustment and optional daily Bing wallpaper on the home view.
  - Dock on the **Left** or **Right**, drag the title grip to **Float** anywhere, resize any edge/corner, and auto-hide or pin the header bar.
- 🔄 **Automatic Update Checks**
  - Checks GitHub Releases shortly after launch and every 24 hours; new versions appear in **Settings → About** and as a tray notification.
- 🔒 **Lightweight & Local-First**
  - Powered by the built-in **Microsoft Edge WebView2 Runtime** — no bloated bundled browser binary.
  - All workspace settings, tabs, drafts, and browser profiles are stored locally under `%LOCALAPPDATA%\SlidePanel`.

---

## 🚀 Quick Start (Windows)

### Requirements
- **OS**: Windows 11 (x64) recommended. Windows 10 (x64) requires at least version 2004 (build 19041). Check [.NET's Windows support matrix](https://learn.microsoft.com/dotnet/core/install/windows#supported-versions) for currently serviced editions. Native ARM64, macOS, and Linux packages are planned.
- **WebView2**: [Microsoft Edge WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (preinstalled on most Windows 10/11 systems)

### Installation Options
Download the latest build from [GitHub Releases](https://github.com/anyaoqi/SlidePanel/releases):

| Package | Description | Best For |
| :--- | :--- | :--- |
| `SlidePanel-v*-win-x64.exe` | Standalone single-file executable (`.NET 10` self-contained) | Zero install — double-click and run |
| `SlidePanel-v*-win-x64-portable.zip` | Self-contained portable folder archive | Fastest cold start without self-extraction |
| `SlidePanel-v*-win-x64.msi` | Windows Installer (Start Menu shortcut + WebView2 check) | Standard desktop installation |

> **Note:** On normal launch, SlidePanel opens the panel right away; re-launching while already running wakes the existing panel. Pass `--background` to start silently in the system tray (used automatically for Windows logon startup).

---

## ⌨️ Keyboard Shortcuts

| Shortcut | Action |
| :--- | :--- |
| `Ctrl` + `Shift` + `Space` | Show or hide the panel when the global hotkey is enabled *(customizable in Settings)* |
| `Ctrl` + `L` | Focus address / search bar |
| `Ctrl` + `T` | Open a new temporary tab |
| `Ctrl` + `W` | Close current temporary tab |
| `Ctrl` + `Tab` | Switch between tabs |
| `Ctrl` + `1` – `9` | Jump directly to tab 1–9 |
| `Ctrl` + `,` | Open Settings |
| `F5` / `Ctrl` + `R` | Reload current page |
| `Alt` + `←` / `→` | Navigate back / forward |
| `Ctrl` + `J` | Open browser downloads |
| `Esc` | Dismiss menu / exit address edit / collapse panel |

---

## 🛠️ Build & Package from Source

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download)

### Run & Test (Debug)
```powershell
# Build and run the Windows app
dotnet build windows/src/SlidePanel/SlidePanel.csproj -m:1
dotnet windows/src/SlidePanel/bin/Debug/net10.0-windows10.0.19041.0/SlidePanel.dll --show

# Run geometry & motion checks
dotnet run --project windows/tests/SlidePanel.GeometryChecks/SlidePanel.GeometryChecks.csproj
```

### Package for Release
```powershell
# 1. Single-file standalone EXE
dotnet publish windows/src/SlidePanel/SlidePanel.csproj -c Release -r win-x64 --self-contained true -m:1 `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
  -p:DebugType=None -p:DebugSymbols=false -o publish/single

# 2. Portable folder + MSI installer
dotnet publish windows/src/SlidePanel/SlidePanel.csproj -c Release -r win-x64 --self-contained true -m:1 `
  -p:DebugType=None -p:DebugSymbols=false -o windows/src/SlidePanel/bin/Prototype/win-x64
dotnet build windows/installer/SlidePanel.Setup.wixproj -c Release -m:1
```

---

## 📁 Repository Structure

```text
SlidePanel/
├── .github/workflows/      # Windows CI, auto-versioned Release CD, and Pages deployment
├── website/                # Static product landing page with interactive edge-peek demo
├── windows/
│   ├── src/SlidePanel/     # .NET 10 + WPF + WebView2 desktop application
│   ├── tests/              # Multi-monitor geometry & animation continuity checks
│   └── installer/          # WiX v5 MSI setup project
├── macos/                  # Planned macOS native client (AppKit + WKWebView)
└── linux/                  # Planned Linux client (X11 / Wayland)
```

---

## 🗺️ Cross-Platform Roadmap

- [x] **Windows 10 / 11 (x64)** — `.NET 10 + WPF + WebView2`
- [ ] **macOS** — Native `Swift / AppKit + WKWebView` (`macos/`)
- [ ] **Linux** — `X11 / Wayland` edge-panel & WebKit integration (`linux/`)
