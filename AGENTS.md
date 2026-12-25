# AGENTS.md — EdgePeek 交接说明

免安装、单文件、纯 WinForms（.NET Framework 4.x）的 Windows 桌面拖放启动条。目标是**最小改动继续迭代，不破坏已验证的交互**。

## 硬约束

- 源码真源是根目录 `EdgePeek.cs`（单文件，**C#5 语法**：不支持字符串插值 / `?.` / `out var` / 表达式体成员）。`*.exe` 等构建产物被 `.gitignore` 忽略，改源码后必须重建。
- 公开发布用 `release` 分支（干净，无个人绝对路径 / 用户配置 / 日志 / 沙箱 / `design/`）；`master` 只是开发历史。
- 绝不提交或改写用户 `config.json`（含其快捷方式、位置、置顶状态）；部署目录由用户自选，公开文档不写个人路径。

## 文件清单

| 文件 | 用途 |
|---|---|
| `EdgePeek.cs` | 全部源码 |
| `TestRunner.cs` | 进程内自动测试（反射模拟拖放/分组/DPI/透明度等），退出码 0 = 全过 |
| `RealDrag.cs` | 真实鼠标 OLE 拖放验证（自起隔离资源管理器窗口） |
| `shot.ps1` / `shot-pid.ps1` | DPI-aware 截屏（后者按 pid 截面板区域） |
| `assets/edgepeek-icon.ico`/`.png` | 应用图标，ICO 构建时嵌入 exe |
| `assets/ocean-bg.jpg` | 深海皮肤背景，构建时 `/res` 嵌为 `EdgePeek.assets.ocean-bg.jpg` |
| `README.md` | 用户文档与编译/测试步骤 |

## 构建与测试

```powershell
$csc='C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /out:EdgePeek.exe `
  /win32icon:assets/edgepeek-icon.ico `
  '/res:assets\ocean-bg.jpg,EdgePeek.assets.ocean-bg.jpg' `
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
  /r:System.Core.dll /r:System.Runtime.Serialization.dll EdgePeek.cs
```

覆盖运行中的 `EdgePeek.exe` 前**必须先结束进程并等退出**，否则文件占用报 `CS0016`。

`TestRunner.exe` / `RealDrag.exe` 的编译命令见 `README.md`「测试」节；测试前先构建 `EdgePeek.exe`。

```powershell
.\TestRunner.exe                     # 全绿，退出码 0
.\RealDrag.exe .\.sandbox dragme.txt # 必须用隔离目录，别测真实用户配置
```

独立预览/调试：`EdgePeek.exe --data-dir <目录>`（配置与日志都写进该目录）。

## 架构要点

- **配置**：`Config`/`Entry` 经 `DataContractJsonSerializer` 存于 `%APPDATA%\EdgePeek\config.json`（**UTF-8 无 BOM**）。字段：`edge auto items[{p,n,g}] pinned cx cy w h dpi opacity(98,65–100) density(5) language(zh-CN/en-US/fr-FR/ru-RU) showDeleteBadges(true) allowDuplicates(false) theme(dark-gray/light-gray/ocean-dark/ocean-light，默认 dark-gray) groups[{id,name}] panels[{id,groupId,edge,pinned,cx,cy,w,h,dpi}]`。`Entry.g` 空 = 未分组；旧 `gray`/`system`/未知 theme 迁移为 `dark-gray`。
- **写盘**：先写 `.tmp` 刷盘 → `File.Copy` 备份 → `MoveFileEx(REPLACE_EXISTING|WRITE_THROUGH)` 原子替换（失败回退 `File.Replace`），保留 `config.json.bak`；主配置损坏/缺失从备份恢复，损坏文件另存 `.corrupt`。
- **运行时**：`AppRuntime : ApplicationContext` 单进程管理主面板、可选独立组面板、临时分组弹出层，共享 `Config`/托盘/桌面监听。组面板每组最多复用一份、写入 `panels`；弹出层同时只显示一个，由 `_flyouts` 管理，**不写入 `panels`**。主面板关闭才退出应用。
- **分组折叠**：`groupId=null` 为根；`VisibleSlots()` 把同组条目折叠为一格（折叠组也占一格），`CellForSlot()` 取格子。组格 `Tag` = 分组 ID 字符串，普通格 `Tag` = 全局条目索引。
- **关键标识符**（改相关逻辑先搜）：`Rebuild`/`CellState`（格子复用，只增量建/毁句柄）、`IndexOfEntry`（按引用定位；处理重复条目必须用它，不能用 `FindEntry` 按路径命中第一个）、`ResolveDraggedIndex`（重复条目拖放源）、`Add`/`ProcessedThisDrop`（去重）、`DragZone`/`AtInsertEdge`/`GroupDwellMs`（排序 vs 停留建组消歧）/`ReorderAtInsertionLine`/`ReorderGroupAtInsertionLine`/`MoveEntryAtIndex`、`DissolveSmallGroups`、`OpenGroupPanel`/`RunGroup`、`AutoGrow`/`ApplyRegion`、`GetScaledIcon`/`ClampToWorkingArea`、`_sharedCellMenu`（每面板共享一个右键菜单）、`OceanBg`、`_f10HotkeyOwner`、`DragLineOverlay`。
- **拖放**：窗体/背板/空状态/每个格子都调 `AttachDrop()`（显式 `AllowDrop=true` + `DragEnter/DragOver/DragDrop`）。外部支持 `FileDrop`、`Shell IDList Array`、`UniformResourceLocator`、`text/uri-list`、`text/x-moz-url`、`UnicodeText/Text`；CIDA 拼接父/子 PIDL，虚拟应用经 `IShellFolder` 递归取可启动路径。内部用专用 `EdgePeek.Shortcut`（带 `.Index` 源索引）与 `EdgePeek.Group`（整组拖）格式。插入提示统一为竖向虚线，分组目标为虚线圆角框；拖出所有窗体才显示删除提示，松手确认后只删快捷方式（Esc 取消），原文件不动。拖放写 `drag.log`、异常写 `error.log`，不弹 .NET 错误框；`DragEnter` 不写盘。
- **多语言**：所有可见文案集中在单文件 `L` 类；新增文案必须同时补四种语言。
- **视觉**：默认深灰、28px 头部、88×54 设计像素格子、30px 图标、2px 间距、8px 内距、`Form.Opacity` 默认 98%。原生 DWM 圆角（`DWMWA_WINDOW_CORNER_PREFERENCE`），`Region` 仅 DWM 失败兜底。深海皮肤启用 `Palette.ImageBack`，`_host`/`_grip` 背景转 Transparent，由窗体 `OnPaintBackground`/`PaintBody` 自绘嵌入海面图（cover 铺满 + 磨砂叠层）。`ToolTip` 不接受 `Color.Empty`，复位用 `SystemColors.Info/InfoText`。

## 必须保留的交互契约

1. 拖文件/文件夹/网址进面板建图标（默认去重；右键「可添加重复图标」开启后允许重复并落盘）。
2. 点图标打开；右键：打开 / 资源管理器显示 / 重命名 / 移动分组 / 移除；拖动未分组图标默认**插入排序**（按落点半边定前/后）；只有在目标格**中央停留约 400ms**（`GroupDwellMs`）才切换为**叠放建组**，停留前落点显示插入线、按排序生效；拖到分组图标加入该组；点折叠组开正常大小临时弹出层（点外部或 Esc 关闭，不新增容器）；右键分组可开独立面板；右键双击分组或「一键运行组」按序执行组内全部（`RunGroup` 复用 `Open()`）；按住组图标拖动**整组换位**（不合并、不参与拖出删除）；组内仅剩一个图标自动解散；弹出层与独立面板内可继续排序 / 跨面板拖动；拖出所有窗体显示删除提示、松手确认后动画移除、Esc 取消、不删原文件。
3. 悬停图标显示完整路径；右上角细线 `×` 点击立即移除（不删原文件）；右键「图标显示删除角标」可开关该提示。
4. 拖顶部手柄移动；双击切单列竖排 / 横向并适应内容；拖右下角（唯一）缩放手柄。
5. 图钉始终显示，点击切换「所有窗口最前」。
6. `F10` 全局热键唤起主面板（隐藏则恢复、可见则置前激活）；仅主面板注册（`_f10HotkeyOwner`），`OnHandleCreated/Destroyed` 注册/注销 `RegisterHotKey`，句柄重建自动重注册，失败静默忽略。
7. 原生圆角 + 纯色背景、不画自定义阴影；默认轻微透明可调；仅图标显示路径 tooltip；无点阵 / 光条。

## 已踩过的坑（务必别重犯）

- **`Main()` 必须 `[STAThread]`**，否则 OLE 拖放注册失败、文件拖不进。
- **构造函数里不能 `CreateGraphics()`**：会在 `Application.Run` 初始化 OLE 前建句柄，同样导致拖放注册失败。读 DPI 用 `GetDC + GetDeviceCaps(LOGPIXELSX)`。
- **`MouseClick` 对右键同样触发**：所有交互用 `MouseClick`（图标打开、× 删除、分组格）必须先 `if (e.Button != MouseButtons.Left) return;`，否则右键会误执行打开/删除（已由回归测试锁定：`右键点击图标只弹菜单、不会自动运行`）。
- **右键菜单必须先填项再 `Show`**：共享 `_sharedCellMenu` 若在 `Opening` 回调里才 `ClearMenuItems`+填充，首次/空菜单时 WinForms 可能干脆不显示，表现为「右键有时能开有时没反应」。统一走 `ShowCellContextMenu()`：显式 `ClearMenuItems`→`Populate*`→`_lastCellMenu=`→`Show(point)`，`Opening` 只做空菜单兜底。格子与 × 都挂 `MouseUp(Button==Right)`；不再依赖自动 `WM_CONTEXTMENU`（`CellPanel.SuppressContextMenu=true`、`cell.ContextMenuStrip=null`）。
- **`AllowDrop=true` 必须显式设**，只挂事件不注册拖放目标。
- **WinForms z-order**：先 `Controls.Add` 的在前（`Controls[0]` 最前）；覆盖在 `_host` 上的手柄必须 `BringToFront()`。`TestRunner` 用 `FindHost(form)` 取背板。
- **JSON 编码**：`DataContractJsonSerializer` 不接受 BOM；PowerShell 5 `Get-Content` 按 ANSI 解码无 BOM UTF-8 会**永久乱码**。脚本必须用 `[IO.File]::ReadAllText($p,[Text.Encoding]::UTF8)` / `[IO.File]::WriteAllText($p,$s,[Text.UTF8Encoding]::new($false))`。
- **DPI**：Per-Monitor v2（旧系统回退系统 DPI）；不在构造函数建 Graphics；初始 DPI 按保存位置所在显示器，`OnShown()` 用 `MonitorFromWindow+GetDpiForMonitor` 再校正。显示前排队 `WM_DPICHANGED` 必须忽略；同 DPI 通知不重建不写盘；旧几何迁移**只在内存进行**，不启动即改写用户几何。脚本先 `SetProcessDPIAware()` 再按实际屏幕尺寸/缩放换算。测试负坐标窗口别用 `>=0` 判断是否保存过位置。
- **右键菜单字号**：`MenuFont()` 固定 9pt，**不得再乘 `_s`**（否则 225% 面板的托盘菜单在 125% 屏变 20.25pt 撑满屏）。
- **图标路径 tooltip** 只挂格子及其子控件，关 fading/animation，InitialDelay 400ms、ReshowDelay 50ms；头部/缩放手柄不挂。
- **圆角**：`OnShown()` 请求 DWM 圆角并清 `Region`；`ApplyRegion()` 仅 DWM 失败兜底，且窗体尺寸变化（含缩放中）必须同步调用，避免新区域被旧 Region 裁掉。格子与删除按钮不用 Region，用 GDI+ 抗锯齿自绘。
- **Shell STRRET**：`StrRetToBufW` 自行释放 `STRRET_WSTR` 的 `pOleStr`，调用后不得再 `CoTaskMemFree`；`SHBindToParent` 的子 PIDL 是完整 PIDL 内部指针，不能单独释放。
- **拖动反馈分层窗口**：`DragLineOverlay` 不设 `AllowTransparency=true`（与 `UpdateLayeredWindow` 冲突）；`CreateParams` 显式加 `WS_EX_LAYERED|WS_EX_TRANSPARENT|WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW`，用 `ref NativePoint/NativeSize` 传位置与尺寸，每帧直接更新像素（OLE 拖动循环会延迟 `Invalidate()` 重绘，不能靠它维持插入线）。
- **多面板/单实例**：同配置目录只允许一个进程，Mutex 名按目录 SHA-256 生成；托盘/桌面监听/配置只由 `AppRuntime` 持有一份；关闭独立组面板只移除其 `PanelState`，不删组或条目。
- **整组拖动复用同一 OLE 路径**：`DragEnter/DragOver/DragDrop` 必须先判 `EdgePeek.Group` 再判 `EdgePeek.Shortcut`；`CompleteCellDrag()` 必须清空 `_cellDragGroupId`（否则下次图标拖动被误判为组拖并禁用拖出删除）。整组拖动只做位置插入，绝不把组员并入落点分组/新建分组。
- **外部效果按数据源协商**：优先 `Copy`，仅允许 `Link` 时收 `Link`（AppsFolder 应用只允许 `Link`），**绝不收外部 `Move`**。开始菜单可能同时给空 `FileDrop` 与 Shell IDList，不能因 `FileDrop` 存在就跳过 IDList。
- **同次拖放可能同时带 `FileDrop` 与 Shell IDList**：新增前用 `ProcessedThisDrop()` 按 `processedPaths` 去重，否则开启「可添加重复图标」时一次拖放会生成两个图标。

## 隐藏不变式（已由 `TestRunner` 回归锁定）

以下规则原先只靠人工记得，现在至少有一条断言或源码事实为证：

- `Main` 必须 `[STAThread]`；背板与每个格子都显式 `AllowDrop=true`（断言）。
- 单实例 Mutex 名按目录归一化（忽略大小写/尾斜杠）且不同目录不同（断言）。
- 插入提示恒为竖向虚线：`_dragLineHorizontal` 全文件**仅**在 `ShowInsertLine()` 中被赋 `true`，无其它写入（断言 + 源码核验）。
- `CompleteCellDrag()` 必须清空 `_cellDragGroupId`（断言）。
- `MenuFont()` 恒为 9pt、绝不乘 `_s`；只有格名/重命名框等其它字体才按 `_s` 缩放（源码核验）。
- 旧配置 `density < 5`（或缺失）一次性迁移为 `5`（`ReadConfig` 的 `c.density < 5` 分支）。
- 组格 `Tag` 是分组 ID 字符串、普通格 `Tag` 是**全局条目索引整数**（断言；拖动/排序/命中的定位依赖它）。
- 排序与建组按时间消歧：默认插入排序，只有停留在目标格中央约 400ms（`GroupDwellMs`）才切叠放建组（断言 `拖到…中央先显示插入线` / `停留…后切换为建组提示`）。
- 右键菜单必须**先填充再 `Show`**（`ShowCellContextMenu`），`Opening` 只兜底；否则空菜单首次弹出可能不显示（断言 `右键显式弹出共享菜单且可见`）。
- 落点插槽解析每次只建一次 `插槽→格子` 映射（`InsertionSlotAtDragLine`，O(n)）；旧实现对每个插槽都扫控件+条目，是 O(n²)（源码核验）。
- 反例（已知、可接受但需知悉）：外部拖入一个**已存在重复副本**的路径到分组/未分组格时，`OnDragDrop` 用 `FindEntry(path)` 命中的是**第一个**副本；外部拖放没有源索引，无法区分具体副本。
- 覆盖缺口（诚实）：`构造函数里不建 Graphics`、`tooltip 只挂格子不挂头部/手柄`、`Shell STRRET 只释放一次` 无法在进程内可靠单测，仅由代码审查与 `RealDrag`/真机覆盖。

## 验证改动

1. 改 `EdgePeek.cs` → 重建 `EdgePeek.exe` → `TestRunner.exe` 全绿。
2. `RealDrag.exe .\.sandbox dragme.txt`，确认隔离环境中真实 OLE 拖放通过。
3. 停进程 → 覆盖用户运行副本 → 启动；确认隔离目录无 `error.log`。
4. 不要动用户 `config.json`。

## 当前状态

- 已实现：删除角标开关、拖出确认动画、竖向虚线插入 + 虚线分组框、折叠分组预览（最多三列）、开始菜单式弹出层、独立组面板、拖叠建组、整组换位、跨面板移动、四语、托盘常驻、原生圆角。
- DPI：Per-Monitor、旧几何内存迁移、负坐标/离屏恢复、超大窗口约束；`TestRunner` 覆盖同 DPI 不写回与 144/192 DPI 切换。
- 已实测真实文件、桌面快捷方式、AppsFolder 虚拟应用、Edge 链接拖放（日志 `allowed=Link`）。任务栏按钮当前不发起 OLE 拖动，收不到事件属系统限制。
