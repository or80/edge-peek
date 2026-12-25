<div align="center">

<img src="assets/edgepeek-icon.png" width="96" height="96" alt="EdgePeek icon">


# EdgePeek

不到300k的免安装、单文件 Windows 桌面文件组织容器。

你可以把文件、文件夹、网址或应用拖到面板上，程序自动生成各自快捷方式，点击即可打开。程序可以置顶，可以建组，可以按f10键召唤。

</div>


## 功能

<img  alt="Snipaste_2026-12-25_11-07-16" src="https://github.com/user-attachments/assets/3a3abaef-9066-45a6-b46f-a19db5b97720" />
<img  alt="Snipaste_2026-12-25_11-06-27" src="https://github.com/user-attachments/assets/a72ce7ce-fe0e-4bc2-8645-8a716364261c" />

该软件的目的简单说就是在window系统上构建一个悬浮的容器，可以把文件文件夹等直接变成快捷方式放在容器内快速启动。你只需要看看就明白我在说什么。
本软件由ai工具辅助生成。你也可以让ai读取我提供的agent.md文件来了解这个项目乃至自己生成差不多的项目。

以下为详细的介绍，一般建议你不用看，除非你遇到问题。

- **拖放创建**：支持资源管理器文件、文件夹、快捷方式、开始菜单应用、任务栏应用和浏览器网址。
- **图标管理**：点击打开、悬停查看完整路径、右键重命名、排序、移除和移动到分组。拖动未分组图标默认按插入位置排序（按落点在图标的前/后半边决定插到前面还是后面）；若把图标在目标图标中央停留约 0.4 秒，则改为与它合并为新分组。外部内容直接拖到折叠的分组图标也会进入该组。右键「可添加重复图标」可允许同一内容在面板中出现多个副本，默认关闭（自动去重）。
- **图标分组**：分组折叠显示，单击展开开始菜单风格的临时面板；右键双击分组图标或右键「一键运行组」可执行组内全部快捷方式，也可为分组打开独立窗口。按住分组图标拖动可整体移动该分组在面板中的位置（落在图标的左/右或上/下半边决定插到它前面还是后面，不会与图标合并，也不会被拖出删除）。组内只剩一个图标时自动取消该分组，图标回到主面板按普通图标显示。
- **多面板**：不同分组可拥有独立面板，支持分别拖动、缩放、置顶和跨面板拖动。
- **紧凑界面**：Windows 原生圆角、纯色背景、轻微透明、单列/横向布局和自动高度。
- **主题与语言**：提供简洁深色、简洁浅色、深海深色和深海浅色四种皮肤，默认简洁深色，不跟随 Windows 主题；两种深海皮肤以嵌入的海面照片作为面板背景（构建时嵌入 `assets/ocean-bg.jpg`）。支持简体中文、English、Français、Русский。
- **托盘常驻**：不显示任务栏按钮，支持 `Win+D` 桌面显示、托盘恢复和置顶。
- **全局热键**：随时按 `F10` 唤起主面板；面板隐藏时恢复显示，可见时置前。
- **容错存储**：配置原子写入，自动保留备份，损坏时可恢复；日志超过 2 MB 自动轮转；单实例在异常退出后可正常重启。
- **大规模面板**：右键菜单按需构建、图标按显示尺寸缓存、深海背景预合成，上千个快捷方式时重建和滚动仍保持流畅。
- **高 DPI 与多显示器**：支持 Per-Monitor DPI、跨屏缩放、负坐标显示器和离屏恢复。

## 构建

需要 Windows 和 .NET Framework 4.x。仓库中的 `EdgePeek.cs` 是唯一源码真源。

```powershell
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

& $csc /nologo /target:winexe /platform:anycpu /optimize+ `
  /win32icon:assets/edgepeek-icon.ico /out:EdgePeek.exe `
  '/res:assets\ocean-bg.jpg,EdgePeek.assets.ocean-bg.jpg' `
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
  /r:System.Core.dll /r:System.Runtime.Serialization.dll EdgePeek.cs
```

生成 `EdgePeek.exe` 后可直接运行，无需安装。若覆盖正在运行的副本，请先结束对应进程，避免文件占用导致构建失败。

## 使用
可以直接下载发行包zip文件，注意核对sha256码。然后把edgepeek.exe文件放到任意位置就可以使用。
1. 运行 `EdgePeek.exe`。
2. 将文件、文件夹、网址或应用拖入面板。
3. 点击图标打开目标；右键图标可重命名、排序、分组或移除。
4. 拖动顶部栏移动面板，双击顶部栏切换布局，拖动右下角调整大小。
5. 点击图钉切换置顶；点击最小化隐藏到托盘，点击托盘图标或按 `F10` 恢复。

默认配置位于：

```text
%APPDATA%\EdgePeek\config.json
```

也可使用隔离目录启动，适合预览或测试：

```powershell
.\EdgePeek.exe --data-dir .\.sandbox\data
```

隔离目录会保存自己的配置和日志，不会读取或修改默认用户配置。

## 测试

先构建 `EdgePeek.exe`，再构建测试程序：

```powershell
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'

& $csc /nologo /target:exe /out:TestRunner.exe `
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
  /r:System.Core.dll /r:System.Runtime.Serialization.dll /r:EdgePeek.exe TestRunner.cs

& $csc /nologo /target:exe /out:RealDrag.exe `
  /r:System.dll /r:System.Core.dll `
  /r:"$fw\WPF\WindowsBase.dll" /r:"$fw\WPF\UIAutomationClient.dll" `
  /r:"$fw\WPF\UIAutomationTypes.dll" RealDrag.cs
```

运行自动测试：

```powershell
.\TestRunner.exe
```

真实鼠标拖放测试：

```powershell
.\RealDrag.exe .\.sandbox dragme.txt
```

`TestRunner` 覆盖拖放格式、分组、多面板、图钉、缩放、透明度、配置持久化、DPI 切换和工作区恢复。`RealDrag` 会打开隔离的资源管理器窗口并模拟鼠标拖放，请始终传入隔离目录。

## 项目结构

```text
EdgePeek.cs          全部程序源码
TestRunner.cs        进程内自动测试
RealDrag.cs          真实鼠标拖放测试
shot.ps1             DPI-aware 截图脚本
assets/              应用图标
```

## 隐私与数据

- 默认配置只保存在本机 `%APPDATA%\EdgePeek\`。
- 应用不会上传快捷方式、路径或配置。
- 删除面板图标只会移除快捷方式，不会删除原文件。
- 测试请使用 `--data-dir` 或隔离目录，避免操作用户配置。

## 许可

MIT License，详见 [LICENSE](LICENSE)。
