# SlidePanel

SlidePanel 是一个能贴着屏幕边缘滑出的桌面侧边面板浏览器。鼠标短暂停留即可预览，原应用保留键盘焦点；点击网页开始操作，切回其它应用后窗口自动收起。

## 仓库结构

- [`windows/`](windows/) — Windows 桌面端实现（.NET 10 + WPF + WebView2）、几何测试与 WiX 安装包
- [`website/`](website/) — 项目展示官网（支持 GitHub Pages 自动部署）
- [`macos/`](macos/) — macOS 端预留目录（规划中）
- [`linux/`](linux/) — Linux 端预留目录（规划中）

## 运行 Windows 版样机

Windows x64 安装包位于 `windows/installer/bin/Release/SlidePanel.Setup.msi`。它安装到 Program Files，创建开始菜单快捷方式并检查 WebView2 Runtime。安装需要管理员权限，运行时使用当前用户的浏览器配置。

也可以使用 `windows/src/SlidePanel/bin/Prototype/win-x64` 中的便携样机。双击 `SlidePanel.exe` 后，应用会进入系统托盘。便携目录需要整体保留。

从源码运行需要 .NET 10 SDK。两种运行方式都使用系统的 Microsoft Edge WebView2 Runtime。在仓库根目录执行以下命令可启动调试版。

```powershell
dotnet build windows/src/SlidePanel/SlidePanel.csproj -m:1
dotnet windows/src/SlidePanel/bin/Debug/net10.0-windows10.0.19041.0/SlidePanel.dll --show
```

如果安装包提示缺少 WebView2 Runtime，从微软下载 Evergreen Runtime 后重新运行安装包。[Microsoft Edge WebView2](https://developer.microsoft.com/microsoft-edge/webview2/)

- 默认点击屏幕右侧上方的小箭头，或在右侧屏幕外缘停一下。按 `Ctrl+Shift+Space` 或点击 Windows 托盘图标，也可以切换面板。
- 点击左栏底部的「···」打开设置页。「窗口位置」可选左侧停靠、右侧停靠或浮动，「鼠标触发区」可选边缘、上角、下角或仅快捷键和托盘。热角以任务栏之外的可用工作区为准。
- 首次打开和新建页签时显示首页。首页会自动加载必应当天的桌面背景并按日期缓存，离线时使用原有纯色背景。输入网址直接打开，输入关键词则用所选引擎搜索。点击首页搜索框左端可选择百度、谷歌或必应，默认使用必应。首页和网页地址栏共用此选择，重启后也会保留。点击左栏顶部的房子图标可随时回首页。
- 首页预置谷歌、百度、ChatGpt、DeepSeek、Gemini、豆包、百度翻译、谷歌翻译和 GitHub 的快捷入口，也显示你收藏的站点。点「添加网站」可添加自己的快捷入口，右键卡片可移除。
- 点击页标题旁的星标，把当前站点加入首页和左栏「常用」。右键常用站点可重命名、排序、打开收藏首页或取消收藏。关闭常用页会结束本次浏览，收藏仍可从首页打开。
- 设置页的「工具」中可离线打开草稿和使用指南。草稿写入后自动保存在本机。
- 左栏顶部的箭头用于收起面板，页签纵向排列。点击底部的「+」新建页签，在当前页标题下方输入网址或搜索词。地址栏旁的按钮用于后退、前进和重新加载。点击标题右侧的 × 关闭当前页签，关闭最后一页会回到首页。网页标题旁的「···」可以复制网址或在默认浏览器打开。
- 网页上传继续使用系统文件选择器。下载后可按 `Ctrl+J`，或在设置页选「下载」，调出浏览器的下载列表。
- 拖动顶部标题栏可将面板移到桌面。将窗口拖近屏幕左边或右边，看到停靠提示后松开。重新停靠后，鼠标移出面板会自动收起。拖上、下边缘调高度，拖侧边细线调宽度。拖浮动窗口的任一角，或停靠时远离屏幕边缘的一侧的角，可同时调整宽高。设置页可恢复默认高度。浮动窗口会留在桌面，停靠时可点图钉保持展开。
- 点底部快捷键或在设置页选择「全局快捷键」可以改键。按 `Esc` 先退出菜单或地址编辑，再按一次可收起面板。

设置页「外观」支持跟随系统、浅色和深色，可实时调整玻璃透明度。磨砂使用 Windows 11 的桌面亚克力材质。系统关闭透明效果或使用较早版本的 Windows 时，面板使用对应主题的实色。

在设置页「交互」可通过滑块分别或同步设置触边显示与鼠标移出隐藏的延迟（范围 0 ~ 2000 ms，默认 120 ms 且默认开启同步）。极短延迟的实际响应取决于系统计时。点击展开按钮和使用快捷键仍直接响应。

设置和 WebView2 配置保存在当前用户的 `%LOCALAPPDATA%\SlidePanel`。工作区调整会自动保存，重启时先加载上次选中的页签，其余页签在打开时加载。页内的「重试」可重新打开加载失败的页面。已移动的 PDF 可在原页签重新选择文件。外部网站的表单和滚动位置保留在当前进程中，跨重启的登录状态由站点策略决定。

## 当前验收范围

鼠标触发会避开相邻屏幕的接缝、任务栏保留区域和全屏前台窗口。快捷键始终可用于手动呼出。如果相邻屏幕覆盖滑动路径，面板直接出现。通过系统设置关闭动画也会直接显隐。Windows 动画时长从 260/200 ms 和 500/380 ms 两组初值开始，使用连续位移曲线。与 Mac 版对齐需在同一组操作和录屏条件下比较。

```powershell
dotnet run --project windows/tests/SlidePanel.GeometryChecks/SlidePanel.GeometryChecks.csproj
```

## 打包单文件 EXE 与 Windows 安装包

```powershell
# 单文件独立 exe（推荐，无需用户提前安装 .NET 10）
dotnet publish windows/src/SlidePanel/SlidePanel.csproj -c Release -r win-x64 --self-contained true -m:1 `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
  -p:DebugType=None -p:DebugSymbols=false -o publish/single

# 便携目录 + MSI 安装包
dotnet publish windows/src/SlidePanel/SlidePanel.csproj -c Release -r win-x64 --self-contained true -m:1 -o windows/src/SlidePanel/bin/Prototype/win-x64
dotnet build windows/installer/SlidePanel.Setup.wixproj -c Release -m:1
```
