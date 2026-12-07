<div align="center">
  <img src="website/assets/icon.png" alt="SlidePanel Logo" width="96" height="96" />
  <h1>SlidePanel</h1>
  <p><strong>贴在屏幕边缘的轻量桌面侧滑面板——鼠标轻触即看，移开自动收起，不打断原有焦点。</strong></p>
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

## ✨ 为什么做 SlidePanel？

写代码、写文档或玩全屏应用时，只是想顺手问一句 AI、查个单词或看一眼文档，频繁 `Alt + Tab` 切换窗口非常打断思路。

**SlidePanel** 安静地停驻在屏幕边缘。将鼠标移到屏幕侧边（或按 `Ctrl + Shift + Space`）即可滑出预览——**原来的窗口依然保持键盘输入焦点**；需要操作网页时点一下即可激活，移开鼠标或切回其他应用后自动收起。

---

## 效果预览

| 首页快捷访问 | 交互设置 |
| :---: | :---: |
| [![SlidePanel 深色首页的搜索框和网站快捷入口](imgs/home-blank.png)](imgs/home-blank.png) | [![SlidePanel 交互设置中的鼠标触边和全局快捷键选项](imgs/setting.png)](imgs/setting.png) |

| ChatGPT | DeepSeek |
| :---: | :---: |
| [![在 SlidePanel 中打开 ChatGPT](imgs/chatgpt.png)](imgs/chatgpt.png) | [![在 SlidePanel 中打开 DeepSeek](imgs/deepseek.png)](imgs/deepseek.png) |

| Google | 百度翻译 |
| :---: | :---: |
| [![在 SlidePanel 中打开 Google 搜索](imgs/google.png)](imgs/google.png) | [![在 SlidePanel 中打开百度翻译](imgs/fanyi.png)](imgs/fanyi.png) |

---

## 🌟 核心特性

- 🎯 **触边无焦点预览，用完即收**
  - 在「设置 → 交互 → 触发方式」可选择「鼠标触边和快捷键」（默认）、「仅快捷键」或「仅鼠标触边」。系统托盘始终可以手动显示或收起面板。
  - 启用鼠标触边时，悬停在指定屏幕边缘或热角即可无焦点预览停靠面板，也可点击桌面边缘小箭头展开。移出后自动收起（可点击图钉固定）。「仅快捷键」模式下，鼠标移出时面板保持展开。
- ⚡ **精细延迟控制与多屏避让**
  - 设置页提供 `0 ~ 2000 ms` 范围滑块，分别调节**显示延迟**与**隐藏延迟**，并支持一键**同步设置**。
  - 自动避开相邻屏幕接缝、任务栏保留区域与全屏前台窗口，完整支持负坐标多屏与每屏独立 DPI。
- 🤖 **高频快捷访问与内置工具**
  - 首页预置 **谷歌、百度、ChatGpt、DeepSeek、Gemini、豆包、百度翻译、谷歌翻译、GitHub** 快捷入口。
  - 支持自由添加/收藏常用网站、切换搜索引擎（必应 / 谷歌 / 百度）、打开**本地 PDF**、使用离线**草稿本**与内置**使用指南**。
- 🪟 **Windows 11 亚克力磨砂与自由停靠**
  - 支持跟随系统、浅色和深色主题，可实时调节玻璃透明度，首页支持必应每日壁纸。
  - 支持左侧停靠、右侧停靠或拖动标题栏转为**浮动窗口**，可自由调整宽高、自动隐藏或固定顶部地址栏。
- 🔄 **自动检查更新**
  - 启动后自动检查 GitHub Releases，并每 24 小时检查一次；新版本会在「设置 → 关于」和托盘通知中提示。
- 🔒 **轻量、本地优先**
  - 直接复用系统自带 **Microsoft Edge WebView2 Runtime**，无需捆绑庞大浏览器内核。
  - 所有配置、页签状态、草稿与浏览数据均保存在本机 `%LOCALAPPDATA%\SlidePanel`，无任何云端追踪。

---

## 🚀 快速开始（Windows）

### 运行环境要求
- **操作系统**：推荐 Windows 11（x64）。Windows 10（x64）最低要求 2004（内部版本 19041），仍受维护的版本见 [.NET 的 Windows 支持列表](https://learn.microsoft.com/dotnet/core/install/windows#supported-versions)。原生 ARM64、macOS 和 Linux 安装包尚在规划。
- **浏览器内核**：[Microsoft Edge WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)（绝大多数 Windows 10/11 已自带）

### 下载与安装方式
前往 [GitHub Releases](https://github.com/anyaoqi/SlidePanel/releases) 下载最新版本：

| 安装包形态 | 说明 | 适用场景 |
| :--- | :--- | :--- |
| `SlidePanel-v*-win-x64.exe` | 单文件独立版（内置 `.NET 10` 运行时） | 无需安装，双击直接运行 |
| `SlidePanel-v*-win-x64-portable.zip` | 便携目录压缩包（解压即用） | 无自解压开销，冷启动更快 |
| `SlidePanel-v*-win-x64.msi` | Windows 标准安装包（含开始菜单快捷方式与环境检查） | 常规桌面安装 |

> **提示**：直接双击启动会立即展开面板；如果后台已在运行，再次双击会直接唤醒现有面板。传入 `--background` 参数可静默驻留系统托盘（开机自启默认使用此模式）。

---

## ⌨️ 常用快捷键

| 快捷键 | 功能说明 |
| :--- | :--- |
| `Ctrl` + `Shift` + `Space` | 启用全局快捷键时可唤起或收起面板（可在设置中修改） |
| `Ctrl` + `L` | 聚焦顶部地址栏 / 搜索框 |
| `Ctrl` + `T` | 新建临时页签 |
| `Ctrl` + `W` | 关闭当前临时页签 |
| `Ctrl` + `Tab` | 切换页签 |
| `Ctrl` + `1` ~ `9` | 直达第 1 ~ 9 个页签 |
| `Ctrl` + `,` | 打开设置页 |
| `F5` / `Ctrl` + `R` | 重新加载当前网页 |
| `Alt` + `←` / `→` | 网页后退 / 前进 |
| `Ctrl` + `J` | 打开下载列表 |
| `Esc` | 退出菜单 / 取消地址编辑 / 收起面板 |

---

## 🛠️ 从源码编译与打包

### 环境准备
- [.NET 10 SDK](https://dotnet.microsoft.com/download)

### 运行与测试（Debug）
```powershell
# 编译并启动调试版（立即展开面板）
dotnet build windows/src/SlidePanel/SlidePanel.csproj -m:1
dotnet windows/src/SlidePanel/bin/Debug/net10.0-windows10.0.19041.0/SlidePanel.dll --show

# 运行多屏几何与动画连续性校验
dotnet run --project windows/tests/SlidePanel.GeometryChecks/SlidePanel.GeometryChecks.csproj
```

### 打包发布（Release）
```powershell
# 1. 打包单文件独立 EXE
dotnet publish windows/src/SlidePanel/SlidePanel.csproj -c Release -r win-x64 --self-contained true -m:1 `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
  -p:DebugType=None -p:DebugSymbols=false -o publish/single

# 2. 打包便携目录与 WiX MSI 安装包
dotnet publish windows/src/SlidePanel/SlidePanel.csproj -c Release -r win-x64 --self-contained true -m:1 `
  -p:DebugType=None -p:DebugSymbols=false -o windows/src/SlidePanel/bin/Prototype/win-x64
dotnet build windows/installer/SlidePanel.Setup.wixproj -c Release -m:1
```

---

## 📁 仓库结构

```text
SlidePanel/
├── .github/workflows/      # Windows CI、自动递增版本号 Release 与 Pages 部署脚本
├── website/                # 静态介绍官网（带交互式触边滑出模拟演示）
├── windows/
│   ├── src/SlidePanel/     # .NET 10 + WPF + WebView2 桌面端主工程
│   ├── tests/              # 多屏几何布局与动画连续性校验
│   └── installer/          # WiX v5 MSI 安装包工程
├── macos/                  # 预留 macOS 原生实现目录（AppKit + WKWebView）
└── linux/                  # 预留 Linux 实现目录（X11 / Wayland）
```

---

## 🗺️ 跨平台规划

- [x] **Windows 10 / 11 (x64)** — `.NET 10 + WPF + WebView2`
- [ ] **macOS** — 原生 `Swift / AppKit + WKWebView`（`macos/`）
- [ ] **Linux** — `X11 / Wayland` 贴边窗口与 WebKit 适配（`linux/`）
