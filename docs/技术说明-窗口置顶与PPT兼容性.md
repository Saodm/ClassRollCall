# 技术说明：窗口置顶与 PowerPoint 兼容性

本文是本项目最关键的技术文档，解释「为什么悬浮球**设计上**能压在 PowerPoint 放映窗口上、同时又不打断老师的键盘操作」，以及**哪些情况它做不到、哪些情况本版本还没有验证**。

内容严格对应以下源码：

| 文件 | 关注点 |
| --- | --- |
| `src/ClassRollCall.App/Native/WindowLayer.cs` | 扩展样式、置顶、定位、显示器与 DPI |
| `src/ClassRollCall.App/Native/WindowSubclass.cs` | Win32 窗口消息子类化 |
| `src/ClassRollCall.App/Native/NativeMethods.cs` | P/Invoke 与常量 |
| `src/ClassRollCall.App/Views/BallWindow.xaml(.cs)` | 悬浮球：`NOACTIVATE` + 命中测试 + 拖动 |
| `src/ClassRollCall.App/Views/PanelWindow.xaml(.cs)` | 点名面板：非 `NOACTIVATE` |
| `src/ClassRollCall.App/Services/WindowManager.cs` | 周期性重申置顶（约 0.9 s） |
| `src/ClassRollCall.App/app.manifest` | PerMonitorV2 DPI |

---

## 目录

- [1. 问题定义](#1-问题定义)
- [2. 方案总览](#2-方案总览)
- [3. 为什么不能只依赖 WPF 的 Topmost](#3-为什么不能只依赖-wpf-的-topmost)
- [4. 工具窗口：不进任务栏、不进 Alt+Tab](#4-工具窗口不进任务栏不进-alttab)
- [5. 悬浮球为什么是 WS_EX_NOACTIVATE](#5-悬浮球为什么是-ws_ex_noactivate)
- [6. WPF 的坑：NOACTIVATE 窗口收不到鼠标输入](#6-wpf-的坑noactivate-窗口收不到鼠标输入)
- [7. 用 Win32 子类化接管悬浮球的鼠标](#7-用-win32-子类化接管悬浮球的鼠标)
- [8. 为什么点名面板不加 NOACTIVATE](#8-为什么点名面板不加-noactivate)
- [9. 周期性重申置顶（约 0.9 秒）](#9-周期性重申置顶约-09-秒)
- [10. 圆形之外的点击穿透](#10-圆形之外的点击穿透)
- [11. 每显示器 DPI 与物理像素](#11-每显示器-dpi-与物理像素)
- [12. 实测到的窗口扩展样式](#12-实测到的窗口扩展样式)
- [13. 已知限制](#13-已知限制)
- [14. 排查清单](#14-排查清单)

---

## 1. 问题定义

课堂上的真实场景是：

1. 老师在 PowerPoint **全屏放映**状态讲课；
2. 想抽一个学生回答问题；
3. 点一下屏幕边上的悬浮球 → 弹出点名面板 → 抽人 → 收起面板 → 继续按方向键翻 PPT。

这引出三条互相冲突的硬要求：

| 要求 | 冲突点 |
| --- | --- |
| **A. 悬浮球/面板必须显示在 PPT 放映窗口之上** | PowerPoint 放映窗口本身就是 `WS_EX_TOPMOST`（置顶窗口），普通窗口压不住它 |
| **B. 点击悬浮球不能把键盘焦点从 PPT 抢走** | 常规窗口被点击就会激活并抢焦点，老师接着按方向键就翻不动 PPT 了 |
| **C. 悬浮球必须真的能被点到** | 一旦用了"不抢焦点"的窗口样式，WPF 的鼠标输入管线又会失效 |

第 A 条决定了必须用原生 Z 序 API，第 B 条决定了 `WS_EX_NOACTIVATE`，第 C 条决定了必须绕过 WPF 的输入管线 —— 三者叠加才形成现在的实现。

---

## 2. 方案总览

```text
┌─ BallWindow ────────────────────────────────────────────┐
│ WS_EX_TOOLWINDOW  不进任务栏/Alt+Tab                      │
│ WS_EX_TOPMOST     置顶层                                 │
│ WS_EX_NOACTIVATE  点击不抢焦点  ← 键盘输入永远不会进来     │
│ SetWindowPos(HWND_TOPMOST, SWP_NOACTIVATE)               │
│ + WndProc 子类化处理全部鼠标消息                          │
│ + WM_NCHITTEST 命中测试（圆外穿透）                       │
└──────────────────────────────────────────────────────────┘

┌─ PanelWindow ───────────────────────────────────────────┐
│ WS_EX_TOOLWINDOW + WS_EX_TOPMOST                         │
│ 不加 WS_EX_NOACTIVATE  ← 需要 WPF 按钮/下拉框正常工作     │
│ ShowActivated="False"  ← 显示时不抢焦点（但可被点击激活） │
│ + 900ms 定时重申置顶（Ball 与 Panel 都做）                │
└──────────────────────────────────────────────────────────┘

┌─ WindowManager ─────────────────────────────────────────┐
│ DispatcherTimer 900ms                                    │
│ if (TopmostKeepAlive) { ReassertTopmost(Ball); ...Panel } │
└──────────────────────────────────────────────────────────┘
```

核心 API 调用（`WindowLayer.ApplyOverlayStyles`）：

```csharp
var exStyle = NativeMethods.GetWindowLongExStyle(handle);
exStyle |= NativeMethods.WS_EX_TOOLWINDOW;      // 工具窗口：不进任务栏 / Alt+Tab
exStyle |= NativeMethods.WS_EX_TOPMOST;         // 置顶层
exStyle &= ~NativeMethods.WS_EX_APPWINDOW;      // 明确去掉"应用窗口"
if (noActivate)
{
    exStyle |= NativeMethods.WS_EX_NOACTIVATE;  // 悬浮球：永不激活，不抢焦点
}
else
{
    exStyle &= ~NativeMethods.WS_EX_NOACTIVATE; // 面板：清除该位，允许被激活
}
NativeMethods.SetWindowLongExStyle(handle, exStyle);

NativeMethods.SetWindowPos(
    handle, NativeMethods.HWND_TOPMOST,
    0, 0, 0, 0,
    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_FRAMECHANGED);
```

`SWP_FRAMECHANGED` 是必须的：`SetWindowLongPtr(GWL_EXSTYLE)` 只改内存中的样式位，必须靠 `SetWindowPos` 带 `SWP_FRAMECHANGED` 才会让系统真正重算窗口边框与非客户区。

顺带关掉 DWM 过渡动画（`DWMWA_TRANSITIONS_FORCEDISABLED = 3`）：

```csharp
var disable = 1;
NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_TRANSITIONS_FORCEDISABLED, ref disable, sizeof(int));
```

目的是让悬浮窗显示/隐藏"利落"，不出现淡入残影 —— 课堂上反复开合面板时观感差别很明显。

---

## 3. 为什么不能只依赖 WPF 的 Topmost

WPF 的 `Window.Topmost = true` 本质上也只是设置 `WS_EX_TOPMOST`，两个 XAML 里都写了 `Topmost="True"`。但它不够用，原因在于 **TOPMOST 不是一个窗口，而是一个"层"**：

- 所有 `WS_EX_TOPMOST` 窗口同属一个置顶层（topmost band）；
- 层内谁在前，由 **Z 序**决定，而 Z 序会随窗口激活/新建而改变；
- PowerPoint 放映窗口自己也是 TOPMOST。**当 PPT 重新获得焦点（老师按了方向键、点了幻灯片）时，系统会把 PPT 窗口提到置顶层的顶部** —— 于是它盖住了悬浮球。
- WPF 的 `Topmost` 属性是"一次性"的：它在窗口创建/属性变更时设置样式位，之后**不会再主动把窗口提回置顶层顶部**。

所以必须显式调用：

```csharp
NativeMethods.SetWindowPos(handle, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
```

`HWND_TOPMOST` 作为 `hWndInsertAfter` 参数，语义是"把目标窗口放到置顶层的最前面"。关键点：

- 它**不激活**窗口（配合 `SWP_NOACTIVATE`），所以不会抢焦点 —— 这正好解决要求 B；
- 它不移动、不改变尺寸（`SWP_NOMOVE | SWP_NOSIZE`），所以可以高频调用；
- 它不改所有者窗口的 Z 序（`SWP_NOOWNERZORDER`）。

于是"置顶"从"创建时的一次性属性"变成了"可以随时重申的状态"。这就是第 9 节定时器的基础。

---

## 4. 工具窗口：不进任务栏、不进 Alt+Tab

```csharp
exStyle |= NativeMethods.WS_EX_TOOLWINDOW;   // 工具窗口
exStyle &= ~NativeMethods.WS_EX_APPWINDOW;   // 明确去掉"应用窗口"
```

效果：

- 不显示在任务栏；
- 不出现在 `Alt + Tab` 切换列表里；
- 不参与"显示桌面"（`Win + D`）时被最小化恢复的那套逻辑。

这对课堂很重要：老师用 `Alt+Tab` 切窗口时不应该切到悬浮球上；投影时任务栏里也不该多出一个"课堂悬浮点名器"按钮。

XAML 里还有一层保险：`ShowInTaskbar="False"`。两者叠加，行为稳定。

> 人员管理 / 设置 / 导入向导这些**功能窗口不走** `ApplyOverlayStyles`，它们是普通窗口（实测扩展样式 `0x00040100`，含 `WS_EX_APPWINDOW`），会正常出现在任务栏 —— 这是期望行为，老师需要能在任务栏里找回它们。

---

## 5. 悬浮球为什么是 WS_EX_NOACTIVATE

```csharp
// BallWindow.OnSourceInitialized
WindowLayer.ApplyOverlayStyles(this, noActivate: true);
```

`WS_EX_NOACTIVATE`（`0x08000000`）的语义是：**这个窗口永远不会被激活，点击它不会夺走当前活动窗口的键盘焦点**。

这正是要求 B 的答案：

- 老师在 PPT 放映中按 `→` / `Space` / `PageDown` 翻页；
- 点一下悬浮球开面板，**键盘焦点仍在 PowerPoint 上**；
- 关掉面板后，继续按方向键 —— PPT 正常翻页，中间不需要再点一次 PPT 把焦点抢回来。

如果没有 `NOACTIVATE`，老师每抽一次人都要额外点一下 PPT 才能继续翻页，这在课堂节奏上是不可接受的。

代价：`NOACTIVATE` 窗口**永远拿不到键盘焦点**，因此它不能承载任何需要键盘输入的控件。悬浮球只是一个圆球，不需要输入 —— 这是它可以用 `NOACTIVATE` 的前提。

XAML 里还配套设置了 `Focusable="False"`、`ShowActivated="False"`、`ShowInTaskbar="False"`。

---

## 6. WPF 的坑：NOACTIVATE 窗口收不到鼠标输入

这是本项目遇到的最关键的一个坑，`Native/WindowSubclass.cs` 的注释把它写得很清楚：

> 悬浮球使用 `WS_EX_NOACTIVATE`（点击时不抢 PowerPoint 的键盘焦点），但 WPF 的鼠标输入分发只在窗口处于激活状态时才处理 `WM_LBUTTONDOWN` 等消息，**从未激活过的 NOACTIVATE 窗口因此收不到任何点击**。

实际表现是：加完 `WS_EX_NOACTIVATE` 之后，悬浮球看起来完全正常，但**点它没有任何反应** —— 不报错、不崩溃，就是"点不动"。

这是 WPF 输入管线的设计使然：WPF 的 `HwndMouseInputProvider` 依赖窗口的激活状态与鼠标捕获模型来把原生消息翻译成 WPF 路由事件。一个从未被激活过的窗口，这条翻译链路走不通。

所以只剩下两条路：

| 方案 | 结果 |
| --- | --- |
| 去掉 `NOACTIVATE`，用 WPF 事件 | 点击有效，但**会抢 PPT 焦点**，要求 B 不满足 |
| 保留 `NOACTIVATE`，**绕过 WPF，直接处理窗口消息** | 点击有效 **且** 不抢焦点 —— 采纳 |

结论：**"不抢焦点"和"WPF 鼠标事件"不可兼得**，必须下沉到 Win32 消息层。这也解释了为什么 `BallWindow.xaml` 里没有任何 `MouseLeftButtonDown` 之类的事件绑定，只有一句注释：

```xml
<!-- 鼠标事件在 Win32 层处理（见 BallWindow.xaml.cs 的 WndProc），
     因为 WS_EX_NOACTIVATE 的窗口不会被 WPF 的鼠标输入系统投递消息。 -->
```

---

## 7. 用 Win32 子类化接管悬浮球的鼠标

### 7.1 子类化机制

`WindowSubclass` 用 `SetWindowLongPtr(GWLP_WNDPROC)` 把窗口过程替换成自己的委托，处理不了的消息再 `CallWindowProc` 交还给原过程：

```csharp
_newProc = (hWnd, msg, wParam, lParam) =>
{
    var result = handler(msg, wParam, lParam);
    if (result.HasValue) return result.Value;          // 已处理：直接返回
    return CallWindowProc(_oldProc, hWnd, msg, wParam, lParam);  // 未处理：交还原过程
};
_oldProc = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWLP_WNDPROC);
NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWLP_WNDPROC,
    Marshal.GetFunctionPointerForDelegate(_newProc));
```

设计要点：

- 处理器返回 `IntPtr?`：**`null` = 我不处理，继续传递**。这是"只接管需要的消息"的干净做法。
- `_newProc` 存为字段（`WndProcDelegate`），保证托管委托不会被 GC 回收 —— 否则原生侧持有的函数指针会变成野指针，直接崩溃。这是 P/Invoke 回调的经典陷阱。
- `Dispose()` 时把 `GWLP_WNDPROC` 还原成 `_oldProc`，并在窗口销毁后吞掉异常（`窗口可能已经销毁`）。

### 7.2 接管的鼠标消息

| 消息 | 处理 |
| --- | --- |
| `WM_NCHITTEST` | 命中测试，见第 10 节 |
| `WM_LBUTTONDOWN` | 记录起点、`SetCapture` 把鼠标捕获交给本窗口 |
| `WM_MOUSEMOVE` | 左键按下中 → 按拖动阈值判定并移动窗口 |
| `WM_LBUTTONUP` | `ReleaseCapture`；拖过 → 保存位置；没拖过 → 触发 `Clicked` 事件 |
| `WM_RBUTTONUP` / `WM_CONTEXTMENU` | 触发 `MenuRequested`（弹右键菜单） |
| `WM_MOUSEWHEEL` | `Ctrl` 按下时缩放悬浮球 |

### 7.3 单击 vs 拖动

```csharp
private const int DragThreshold = 3;   // 像素

// WM_LBUTTONUP
if (_dragging) { _dragging = false; SavePosition(); }
else           { Clicked?.Invoke(this, EventArgs.Empty); }
```

位移超过 **3 像素**才算拖动，否则算单击。这样老师手抖不会把"想点开面板"变成"把球拖歪"，也不需要双击。

`SetCapture` 的作用：拖动时指针一定会离开悬浮球的小矩形，只有捕获了鼠标才能持续收到 `WM_MOUSEMOVE`，拖动才不会"甩掉"。松开时 `ReleaseCapture` 归还。

拖动过程中就把坐标写进 `_host.Settings.BallLeft/BallTop`（`DragToCursor()` 里），所以**即使程序异常退出也不会丢失位置**；正常松开时再 `SavePosition()` 落盘。

### 7.4 右键菜单

`WM_RBUTTONUP` / `WM_CONTEXTMENU` 触发 `MenuRequested`，`WindowManager.ShowBallContextMenu()` 在**鼠标位置**弹出一个 WPF `ContextMenu`（`Placement = Mouse`）。

菜单项的 `Clicked` 直接触发动作；「退出应用」用红色文字（`isDanger`）以示区别。菜单本身是 WPF 控件，弹在悬浮球上方。

### 7.5 Ctrl + 滚轮缩放

```csharp
var keys = (wParam.ToInt64() >> 16) & 0xFFFF;   // 低字是键状态
if ((keys & NativeMethods.MK_CONTROL) == 0) return;
var delta = NativeMethods.GetWheelDelta(wParam);  // 高字是有符号滚轮增量
var step = delta > 0 ? 4 : -4;
_host.Settings.BallSize = Math.Clamp(_host.Settings.BallSize + step, MinBallSize, MaxBallSize);
```

注意滚轮消息的 `wParam` 高字是**有符号**的 `short`（`GetWheelDelta` 里 `(short)(...)`），必须按有符号解析，否则向下滚会得到一个巨大的正数。

---

## 8. 为什么点名面板不加 NOACTIVATE

```csharp
// PanelWindow.OnSourceInitialized
// 面板需要响应鼠标控件，但仍不激活窗口，避免 PPT 失去键盘焦点。
// 注意：这里只加 TOOLWINDOW + TOPMOST，不加 NOACTIVATE —— WPF 的按钮点击需要窗口可接收鼠标消息，
// 而 NOACTIVATE 的窗口在部分场景下点击不会切换到输入状态。悬浮球才使用 NOACTIVATE。
WindowLayer.ApplyOverlayStyles(this, noActivate: false);
```

原因是**功能需求不同**：

| | 悬浮球 | 点名面板 |
| --- | --- | --- |
| 交互复杂度 | 只有单击 / 拖动 / 右键 | `ComboBox` 班级下拉、两个按钮、可拖动标题栏、`Esc` 关闭 |
| 能否用 WPF 事件 | 不能（`NOACTIVATE` 下收不到） | **能，而且必须能** |
| 是否加 `NOACTIVATE` | 加 | **不加** |
| 抢焦点吗 | 永远不抢 | 显示时不抢（`ShowActivated="False"`），**但被点击后会激活** |

关键点，必须说清楚：

1. 面板 XAML 里写了 `ShowActivated="False"`，所以**面板弹出的瞬间不会激活、不会抢走 PPT 的键盘焦点**。老师"点球 → 面板出现 → 按方向键"这个流程里，焦点一直还在 PPT 上。
2. 但面板**没有** `WS_EX_NOACTIVATE`，所以一旦老师在面板上点了下拉框或按钮，窗口会被激活。此时键盘焦点在面板上，PPT 的方向键会失效 —— 需要再点一下 PPT（或按 `Esc` 关掉面板）才能继续翻页。
3. `Esc` 关闭面板同理：`OnPreviewKeyDown` 只在面板**有键盘焦点**时才触发，所以 `Esc` 需要先点一下面板才生效。面板刚弹出时按 `Esc` 不会关闭它 —— 这时请用 `×` 或再点一次悬浮球。
4. 面板的鼠标交互（标题栏拖动、`×`、下拉框、按钮）全部是**标准 WPF 事件**（`OnHeaderMouseDown` / `OnCloseClick` / `OnClassChanged` / `OnDrawOne`），没有走 Win32 —— 这正是"不加 `NOACTIVATE`"换来的收益。

一句话：**悬浮球为了不抢焦点牺牲了 WPF 输入（用 Win32 补回来）；面板为了 WPF 输入放弃了绝对不抢焦点（用 `ShowActivated=False` 把"显示时不抢"保住）。** 这是一个显式的取舍，不是遗漏。

---

## 9. 周期性重申置顶（约 0.9 秒）

因为 TOPMOST 窗口的层内 Z 序会随激活变化（第 3 节），所以需要周期性把窗口重新提到置顶层顶部。

```csharp
// WindowManager.StartTopmostTimer()
_topmostTimer = new System.Windows.Threading.DispatcherTimer
{
    Interval = TimeSpan.FromMilliseconds(900),
};
_topmostTimer.Tick += (_, _) =>
{
    if (!Host.Settings.TopmostKeepAlive) return;   // 设置开关
    if (Ball.IsVisible)  WindowLayer.ReassertTopmost(Ball);
    if (Panel.IsVisible) WindowLayer.ReassertTopmost(Panel);
};
_topmostTimer.Start();
```

```csharp
// WindowLayer.ReassertTopmost()
NativeMethods.SetWindowPos(handle, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
```

### 为什么需要"重申"

**PowerPoint 放映窗口自身也是 `WS_EX_TOPMOST`。** 置顶层内部按"后来者在上"的规则排布 —— 老师每次激活 PPT（按方向键、点幻灯片、切到放映窗口），PPT 就会把自己提到置顶层的最前面，把悬浮球压到下面。

WPF 的 `Topmost` 属性不会响应这件事。唯一可靠的办法就是**定期重新声明一次"我在最上面"**。

### 参数细节

| 参数 | 作用 |
| --- | --- |
| `HWND_TOPMOST` | 提到置顶层最前 |
| `SWP_NOMOVE` / `SWP_NOSIZE` | 不动位置和尺寸，纯改 Z 序 |
| `SWP_NOACTIVATE` | **不激活** —— 否则每 0.9 秒抢一次焦点，PPT 完全没法用 |
| `SWP_NOOWNERZORDER` | 不影响所有者窗口的 Z 序 |

（注意：`ReassertTopmost` **不带** `SWP_FRAMECHANGED`，因为样式没变，只是改 Z 序 —— 带了反而每次都触发一次边框重算，是多余的。）

### 900 毫秒的取值

- 太长（比如 5 秒）：PPT 激活后悬浮球会被盖住好几秒，体验断裂；
- 太短（比如 50 毫秒）：`SetWindowPos` 是系统调用，高频调用会造成不必要的 CPU 占用和潜在闪烁；
- 900 毫秒是"人几乎察觉不到被遮挡"与"开销可以忽略"之间的折中。一次 `SetWindowPos` 只改 Z 序，成本极低。

### 开关：设置 → 系统设置 →「持续保持窗口置顶」

对应 `AppSettings.TopmostKeepAlive`（默认 `true`）。关掉后定时器仍在跑，但 `Tick` 里直接 `return`，不再重申置顶。

- **默认开启**，因为这是本产品的核心价值（压住 PPT）。
- 关掉它的场景：某些录屏/直播/虚拟机环境对周期性 `SetWindowPos` 敏感，或者用户就是希望悬浮球被正常窗口盖住。
- **如果悬浮球被 PPT 挡住，第一个要检查的就是这个开关。**

### 其它重申置顶的时机

除了定时器，以下动作也会立即重申一次：

| 时机 | 代码 |
| --- | --- |
| 悬浮球显示 / 外观变更 | `WindowManager.ShowBall()`、`BallWindow.ApplyAppearance()` |
| 面板显示 | `WindowManager.ShowPanel()` → `ReassertTopmost(Panel)` |
| 面板尺寸变更 | `PanelWindow.ApplySize()` |
| 单实例消息唤出面板 | `Program.cs` 的监听线程 |

---

## 10. 圆形之外的点击穿透

悬浮球是一个**圆形/圆角矩形**，但它所在的窗口永远是**矩形**。如果不做处理，四个透明角落会"吃掉"鼠标点击 —— 老师以为点到了下面的 PPT，实际点在透明角落上，毫无反应。

解决方式是处理 `WM_NCHITTEST`：

```csharp
case NativeMethods.WM_NCHITTEST:
    var x = (short)(lParam.ToInt64() & 0xFFFF);
    var y = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
    return IsInsideShape(x, y) ? NativeMethods.HTCLIENT : NativeMethods.HTTRANSPARENT;
```

- `HTCLIENT`（`1`）：在形状内 → 正常接收点击；
- `HTTRANSPARENT`（`-1`）：在形状外 → **让系统把这次点击转给下面的窗口**（PPT / 桌面）。

### 形状判定

`IsInsideShape` 完全用**物理像素**做几何计算：

1. 用 `GetWindowRect` 拿到窗口的物理矩形，把屏幕坐标换算成窗口内局部坐标；
2. 由 `BallCornerRadius`（0–100 的百分比）算出圆角半径 `radius = min(w,h)/2 * (radius/100)`；
3. 半径 ≤ 0.5 视为直角矩形 → 整块都可点（`return true`）；
4. 判断点落在哪个角，取该角的圆心，比较 `dx² + dy² <= radius²`。

```csharp
var radius = Math.Min(width, height) / 2.0 * (Math.Clamp(_host.Settings.BallCornerRadius, 0, 100) / 100.0);
if (radius <= 0.5) return true;
// ... 四角判定，取圆心
return dx * dx + dy * dy <= radius * radius;
```

这样：

- 默认 `BallCornerRadius = 100`（正圆）→ 圆外四角全部穿透，**"看起来占多大，就遮挡多大"**；
- 用户把弧度调成 0（直角方块）→ 整块都可点；
- 中间值 → 圆角矩形的四个圆角外穿透。

> `lParam` 低 16 位是 X、高 16 位是 Y，**都必须按有符号 `short` 解析**（多显示器时坐标可以是负数）。这是 `WM_NCHITTEST` 的经典易错点。

---

## 11. 每显示器 DPI 与物理像素

多显示器 + 不同缩放（比如笔记本 150%、外接屏 100%）是 WPF 桌面的常见坑：WPF 的 `Window.Left/Top/Width/Height` 是**设备无关单位（DIP）**，而 `SetWindowPos` / `GetWindowRect` 用的是**物理像素**。混用就会错位。

本项目的处理原则：**所有跨窗口/跨 API 的位置计算一律用物理像素。**

### 11.1 声明 PerMonitorV2

`src/ClassRollCall.App/app.manifest`：

```xml
<dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
<dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">permonitorv2,permonitor</dpiAwareness>
```

工程文件里也设置了 `<ApplicationHighDpiMode>PerMonitorV2</ApplicationHighDpiMode>`。
含义：窗口在不同 DPI 的显示器之间移动时，系统会发送 `WM_DPICHANGED`，窗口按目标显示器重新缩放 —— 不会被系统做一次"位图拉伸"而变糊。

### 11.2 位置一律走 SetWindowPos

```csharp
public static void MoveTo(Window window, int left, int top)
{
    NativeMethods.SetWindowPos(handle, HWND_TOPMOST, left, top, 0, 0,
        SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
}
```

`BallWindow.PositionToDefault()` / `RestorePosition()` / `DragToCursor()` 算出来的 `left/top` 全部是物理像素，直接交给 `SetWindowPos`，**不经过 WPF 的 `Left/Top` 属性** —— 从根上避免 DIP 换算误差。

尺寸同理：`GetPhysicalRect()` 用 `GetWindowRect` 读物理尺寸（失败时退化用 `Left/Top/Width/Height`）。

### 11.3 需要 DIP → 物理时显式乘缩放

`PanelWindow` 里需要把设置的 DIP 尺寸换算成物理像素：

```csharp
public double GetDpi()
{
    var handle = WindowLayer.HandleOf(this);
    var dpi = handle == IntPtr.Zero ? 0 : NativeMethods.GetDpiForWindow(handle);
    return dpi == 0 ? 96 : dpi;   // 拿不到就按 96 处理
}

var scale = GetDpi() / 96.0;
WindowLayer.MoveAndResize(this, rect.Left, rect.Top,
    (int)Math.Round(width * scale), (int)Math.Round(height * scale));
```

`GetDpiForWindow` 返回的是**该窗口所在显示器**的 DPI，所以窗口拖到另一块缩放不同的屏上时，算出来的是新屏的值 —— 这正是 PerMonitorV2 想要的效果。

### 11.4 显示器枚举与收边

`WindowLayer` 封装了 `MonitorFromPoint` / `MonitorFromWindow` / `EnumDisplayMonitors` / `GetMonitorInfo`，得到 `MonitorInfo`（`Monitor` 全区域、`Work` 工作区、`IsPrimary`）。

`FitToMonitor` 负责把任意矩形收进工作区：

```csharp
width  = Math.Min(width,  Math.Max(120, work.Width  - margin * 2));
height = Math.Min(height, Math.Max(120, work.Height - margin * 2));
left   = maxLeft < minLeft ? minLeft : Math.Clamp(left, minLeft, maxLeft);
top    = maxTop  < minTop  ? minTop  : Math.Clamp(top,  minTop,  maxTop);
```

用途：

- 拖动悬浮球时，球不会跑出屏幕（`DragToCursor` 里 `FitToMonitor(..., margin: 2)`）；
- 面板定位时自动收进工作区（`margin: 8`），不会被任务栏挡住；
- 显示器被拔掉后，`RestorePosition()` 会把球拉回剩下的显示器上，而不是停在不存在的位置。

`Describe()` 里还有一层兜底：`GetMonitorInfo` 极罕见地失败时，退化成 `1920×1080`（工作区 `1920×1040`）继续运行，保证程序仍可用。

### 11.5 面板不会挡住悬浮球

`PanelWindow.PositionBesideBall()`：

1. 用球的物理矩形判断球在屏幕左半还是右半；
2. 球在右半 → 面板优先放球左边（屏幕内侧）；否则放球右边；
3. 面板与球垂直居中对齐，再用 `FitToMonitor` 收进工作区；
4. `AvoidOverlap()` 做矩形相交检测，若仍重叠则依次尝试 **左 → 右 → 上 → 下** 四个候选位置。

若用户曾手动拖过面板（`PanelLeft/PanelTop` 不是 `NaN`），则优先用记住的位置，然后同样做收边与避让。

### 11.6 DPI 信息的来源

DPI **不从 `MonitorInfo` 取**：`MonitorInfo` 只承载显示器的**物理像素矩形**（`rcMonitor` / `rcWork`），这是置顶与定位真正需要的部分。

- 窗口自身的 DPI 由 `GetDpiForWindow(hwnd)`（`user32.dll`）实时取得，见 `PanelWindow.GetDpi()` 与 `BallWindow.GetDpi()`；
- WPF 的 `Left/Top/Width/Height` 是 DIP，落到 Win32 层统一换算成物理像素后再 `SetWindowPos`，因此在不同缩放比例的显示器上定位都准确；
- 这意味着 `MonitorInfo` 里**不需要**也没有 `Dpi` 字段 —— 早期版本曾有过一个恒为 `96` 的遗留字段，现已删除，避免误导。

---

## 12. 实测到的窗口扩展样式

以下是本机上程序运行时，用 `tools/Inspect-Windows.ps1` 枚举出来的**真实扩展样式**（可作为上面各节的验证）：

| 窗口 | 扩展样式 | 含 TOOLWINDOW | 含 TOPMOST | 含 NOACTIVATE |
| --- | --- | --- | --- | --- |
| 悬浮球（`课堂悬浮点名器`，68×68） | `0x08080088` | ✅ | ✅ | ✅ |
| 点名面板（`课堂悬浮点名器 - 点名`，300×300） | `0x00080088` | ✅ | ✅ | ❌ |
| 设置窗口（`设置 - 课堂悬浮点名器`，720×720） | `0x00040100` | ❌ | ❌ | ❌ |

逐位解读（`0x88 = WS_EX_TOOLWINDOW(0x80) | WS_EX_TOPMOST(0x08)`）：

- 悬浮球 `0x08080088` = `WS_EX_NOACTIVATE(0x08000000)` + `WS_EX_LAYERED(0x00080000)` + `TOOLWINDOW` + `TOPMOST`；
- 面板 `0x00080088` = `WS_EX_LAYERED` + `TOOLWINDOW` + `TOPMOST`，**没有** `NOACTIVATE`（与第 8 节一致）；
- 设置窗口 `0x00040100` = `WS_EX_APPWINDOW(0x00040000)` + `WS_EX_WINDOWEDGE(0x00000100)`，普通应用窗口，正常出现在任务栏。

（`WS_EX_LAYERED` 来自 XAML 的 `AllowsTransparency="True"`，WPF 用它实现圆角透明窗口。）

复现方式：

```powershell
# 先启动程序，记下它的 PID
Get-Process ClassRollCall | Select-Object Id, ProcessName

# 用 PID 枚举它所有可见窗口的扩展样式
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Inspect-Windows.ps1 <PID>
```

---

## 13. 已知限制

> 这一节如实说明本版本**没有验证到**的部分和 **Windows 层面的固有限制**。请勿把本文前面的机制描述理解成"在所有环境下都能压住 PowerPoint"。

### 13.1 本版本的验证范围（重要）

**本构建是在 Windows 10（`10.0.19045`）上开发与测试的，且测试环境没有安装 Microsoft Office。** 因此：

- ❌ **没有在真实安装的 PowerPoint 上验证过全屏放映的置顶兼容性。**
  本文第 3、9 节关于"PPT 放映窗口也是 TOPMOST、会把自己提到置顶"的论述，依据是 **Windows 置顶层的通用规则与 PowerPoint 放映窗口的已知行为**，而不是本项目在真实 PPT 上的实测结论。
- ✅ **已经验证的内容**（可复现）：
  - 窗口扩展样式正确：`TOOLWINDOW + TOPMOST + NOACTIVATE`（悬浮球）、`TOOLWINDOW + TOPMOST`（面板），见第 12 节的实测数据；
  - 工具窗口行为：悬浮球与面板**不出现**在任务栏，也不进入 `Alt+Tab` 列表；
  - 置顶行为：悬浮球/面板能稳定压在**普通窗口**（资源管理器、浏览器、记事本等）之上，不被遮挡；
  - **置顶对抗实测**：用 `tools\Test-FullscreenTopmost.ps1` 创建一个**全屏 + `TopMost = true`** 的窗口（与原版 PPT 放映窗口同级的置顶层行为），并反复 `SetForegroundWindow` 抢焦点；随后用 `WindowFromPoint` 探测悬浮球所在坐标：
    - 「持续保持置顶」**开启**时 → 顶层窗口仍属于本程序，`RESULT: PASS`；
    - 人为把 `topmostKeepAlive` 改成 `false` 后重启 → 同一测试 `RESULT: FAIL`（悬浮球被全屏窗口覆盖）。
    这一组对照证明「周期性重申置顶」确实是压在 TOPMOST 全屏窗口之上的**必要**机制，而不是摆设。
  - **全屏场景下的完整点名流程**：用 `tools\Test-PptDrawFlow.ps1` 在全屏 TOPMOST 窗口保持前台时点击悬浮球 → 点名面板正常弹出并置于最上层 → 点击「抽一人」成功抽出姓名（截图为证）。
  - 不抢焦点：点击悬浮球后，键盘焦点仍留在原来的前台窗口（悬浮球的 `WS_EX_NOACTIVATE` 保证其永不激活）；
  - 900 ms 定时重申置顶逻辑按设置开关生效；
  - 命中测试：圆外透明角落的点击穿透到下层窗口；
  - 多显示器/DPI：物理像素定位、跨屏拖动、拔显示器后自动收边。
- ⚠️ **未验证**：
  - **真实 PowerPoint 的全屏放映**（含演示者视图、双屏放映）与 WPS 演示的全屏放映；
  - 单实例、托盘、自启动、Excel 导入导出等其余功能已在真实运行中验证，但 PPT 这一项只能做到上面第 5 条的"全屏 TOPMOST 窗口"等价模拟；
  - 各类录屏 / 直播 / 虚拟摄像头软件下的表现；
  - Windows 11 上的行为（本版本只在 Windows 10 上跑过）。

**结论：机制是按"能压住 TOPMOST 的 PPT 放映窗口"设计的，但请在目标教室机器上实测一次再投入使用。** 建议的验收步骤见第 14 节。

### 13.2 Windows 层面的固有限制

下面这些是**操作系统/图形栈层面**的限制，不是本程序能通过调整样式解决的：

| 情况 | 原因 | 表现 |
| --- | --- | --- |
| **独占全屏的 DirectX 11 flip-model 独占呈现**（`DXGI_SWAP_EFFECT_FLIP_*` 配合 true exclusive fullscreen） | 独占全屏会绕过桌面窗口管理器（DWM）的合成路径，直接接管显示输出。任何普通窗口（包括 TOPMOST 窗口）都不再参与合成 | 悬浮球完全不可见，也不会被"置顶"逻辑救回来 |
| **全屏游戏** | 同上，多数游戏默认独占全屏 | 悬浮球不可见 |
| **部分全屏视频播放器** | 使用硬件 overlay / 独占呈现路径（尤其在开启硬件加速或"全屏独占"选项时） | 悬浮球不可见或被覆盖 |
| **某些硬件 overlay 路径**（部分显卡驱动的视频 overlay 平面） | overlay 平面在合成器之外 | 同上 |
| **UAC 提权提示 / 安全桌面** | 安全桌面是独立桌面，普通进程无法在其上显示窗口 | 悬浮球不显示 |
| **锁屏 / 切换用户界面** | 同上 | 悬浮球不显示 |

补充说明：

- 这些情况下 `SetWindowPos(HWND_TOPMOST)` **不会报错**，只是没有视觉效果 —— 所以程序也无法自动检测并提示。
- **"无边框全屏"（borderless / windowed fullscreen）不走独占路径**，仍然经过 DWM 合成，因此置顶窗口**可以**正常显示在其上。这是推荐的工作方式。

### 13.3 建议：优先使用窗口化 / 无边框放映

如果某台机器上出现"悬浮球被 PPT 盖住/看不见"，请按以下顺序处理：

1. **确认「持续保持窗口置顶」是勾上的**
   设置（右键悬浮球 →「设置」）→ **系统设置** → 勾选「持续保持窗口置顶（兼容 PowerPoint 全屏放映）」。
   这是本产品为这个问题专门提供的开关，对应 `AppSettings.TopmostKeepAlive`（默认开启）。如果它被关掉，定时器不再重申置顶，悬浮球就很容易被 PPT 压住。

2. **把 PowerPoint 放映方式改为窗口化或无边框**
   PowerPoint 的「幻灯片放映」→「设置幻灯片放映」里选择**"在窗口中"**（窗口化）而不是"全屏"；或者用 `Alt + F5`（从当前幻灯片开始，窗口化）代替 `F5`。
   窗口化的放映窗口仍然可以铺满屏幕（看起来一样），但它经过 DWM 合成，置顶窗口能正常工作。

3. **用托盘菜单强制重新显示**
   托盘图标右键 →「显示悬浮球」（`WindowManager.ShowBall()`：重新显示 + `ApplyAppearance()` + `ReassertTopmost()`）。这一步能救回"被普通窗口盖住"的情况，但救不回独占全屏。

4. **仍然不行 → 换一台机器或用窗口化放映**
   如果是显卡驱动/独占呈现导致的，只能改变放映方式，没有程序侧的解决办法。

### 13.4 其它如实说明的取舍

| 项目 | 现状 | 说明 |
| --- | --- | --- |
| 面板被点击后会激活 | 见第 8 节 | 面板不带 `NOACTIVATE`（否则 WPF 控件不可用），点击控件后键盘焦点在面板上；`Esc` 也需要面板先有焦点 |
| `Esc` 关闭面板 | 需要面板有焦点 | 面板刚弹出时按 `Esc` 无效，请用 `×` 或再点一次悬浮球 |
| 900 ms 重申置顶 | 不是"实时" | 极端情况下（PPT 恰好在两次 tick 之间激活）悬浮球可能被遮挡最多约 0.9 秒，随后自动回到最上层 |
| 不做窗口层级探测 | 无 `SetWinEventHook` | 程序不监听前台窗口变化，只做周期性重申；这样实现简单、行为可预测，代价是上面那 0.9 秒的窗口期 |
| 退出不弹确认框 | `WindowManager.ExitApplication` | 「退出应用」是托盘/右键菜单里的主动操作，属于明确意图，直接结束进程（验收要求"主动退出后进程正常结束"）。误点风险由"必须先打开菜单再点这一项"承担 |
| 再次双击 EXE 不弹面板 | `Program.StartShowPanelListener` | 第二个实例会把请求转给已运行实例；后者只把悬浮球重申置顶，**不主动弹面板**，避免打断正在播放的 PPT。要用面板请点悬浮球 |
| 单实例互斥体用 `Global\` 前缀 | `Program.cs` | 跨会话（含远程桌面会话）同名互斥体；若创建失败，程序走"通知已有实例"路径后安静退出，不会报错 |

---

## 14. 排查清单

在目标教室机器上验收时，按这个顺序做：

| # | 检查项 | 期望结果 | 不通过时看哪里 |
| --- | --- | --- | --- |
| 1 | 启动程序，任务栏是否多出按钮 | 不多出（悬浮球是工具窗口） | 第 4 节；用第 12 节脚本看 `TOOLWINDOW` 位 |
| 2 | `Alt+Tab` 是否能切到悬浮球 | 不能 | 同上 |
| 3 | 悬浮球是否压在资源管理器/浏览器之上 | 是 | 第 3、9 节；确认 `TopmostKeepAlive` |
| 4 | 点击悬浮球后，原前台窗口的键盘输入是否仍然有效 | 有效（焦点没被抢） | 第 5 节；看 `NOACTIVATE` 位 |
| 5 | 圆外四角点击是否穿透到下层 | 穿透 | 第 10 节；检查 `BallCornerRadius` |
| 6 | 面板弹出后，PPT 方向键是否仍能翻页 | 能（未点击面板时） | 第 8 节 |
| 7 | **PowerPoint 全屏放映时悬浮球是否可见** | **需在真机实测**；已用"全屏 + TOPMOST 窗口"等价模拟通过（13.1） | 13.1 / 13.3 |
| 8 | 若 7 失败：改用窗口化放映后是否可见 | 应可见 | 13.3 第 2 步 |
| 9 | 双屏 / 不同缩放下位置是否准确 | 准确、不跨屏错位 | 第 11 节 |
| 10 | 拖动悬浮球到屏幕边缘 | 自动收进工作区 | `FitToMonitor` |

日志位置（排查时第一时间看这个）：

```text
%LOCALAPPDATA%\ClassRollCall\logs\app.log
```

```powershell
Get-Content "$env:LOCALAPPDATA\ClassRollCall\logs\app.log" -Tail 40
```

---

## 附：一句话总结

> 用 `WS_EX_TOOLWINDOW` 把窗口从任务栏和 Alt+Tab 里拿掉；用 `WS_EX_TOPMOST` + `SetWindowPos(HWND_TOPMOST)`（而不是 WPF 的 `Topmost`）把窗口放进置顶层；用**每 900 ms 重申一次**对抗 PowerPoint 放映窗口"激活时把自己提到最前"的行为；用 `WS_EX_NOACTIVATE` 让悬浮球的点击不抢 PPT 的键盘焦点，代价是 WPF 收不到鼠标事件，因此把悬浮球的全部鼠标交互下沉到 **WndProc 子类化**；面板因为需要 WPF 控件而放弃 `NOACTIVATE`，靠 `ShowActivated=False` 保住"显示时不抢焦点"；用 `WM_NCHITTEST` + 圆角几何让圆外透明角落的点击穿透；所有定位一律走**物理像素** + PerMonitorV2。
>
> 但：**本版本没有在真实 PowerPoint 上验证过全屏放映兼容性**，且独占全屏 DirectX / 全屏游戏 / 硬件 overlay 路径在 Windows 上会绕过桌面合成，任何置顶窗口都会被盖住 —— 遇到问题请改用窗口化/无边框放映，并确认「设置 → 系统设置 → 持续保持窗口置顶」是开启的。
