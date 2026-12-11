# 课堂悬浮点名器（ClassRollCall）

> 一款**轻量、快速、随叫随到**的 Windows 课堂随机点名器：屏幕边缘常驻一个小悬浮球，点一下弹出小面板抽人，抽完关掉继续讲课。

## 它解决什么问题

课堂上点名的真实痛点，从来不是"没有随机数"，而是**打断教学流程**：

- 打开浏览器 → 找点名网页 → 全屏 → 抽人 → 关掉 → 切回 PPT，一节课下来要重复好几遍；
- 用 PPT 插件点名，得改课件、换机器就没有；
- 用手机 App，学生看不见，还得举着手机念。

这个工具的思路是把点名压缩成**一次点击**：

**点悬浮球 → 点「抽一人」→ 念名字 → 点面板外任意位置关掉。**

全程 2 秒左右，不切换窗口、不打断放映、不改变 PPT 状态，老师的鼠标几乎不用离开屏幕右侧那一小块区域。

## 典型适用场景

| 场景 | 说明 |
| --- | --- |
| **PPT 正在全屏放映时临时点名**（核心场景） | 悬浮球压在放映窗口之上，不退出放映、不切换窗口就能抽人；点悬浮球不会抢走 PPT 的键盘焦点，方向键仍可翻页 |
| **课堂随机提问** | 抽一人 / 抽两人，姓名以最大字号居中显示，教室最后一排也看得清 |
| **多班级日常点名** | 多个班级名单互相隔离，面板左上角下拉框一键切换，抽到的永远是当前班级的人 |
| **临时接手别的班 / 代课** | 人员管理里新建班级 + Excel 导入，几十秒就能把名单搬进来 |
| **需要回看"刚才抽了谁"** | 人员管理内置抽取历史记录，可按班级筛选、搜索、导出 CSV |
| **教室电脑长期挂着** | 首次运行默认开启开机自启动，登录即出现悬浮球，双击 EXE 也不会重复启动 |

## 不适合的用途

为了不误导，明确说明这个工具**不做**什么：

- **不做考勤统计、不做成绩管理、不生成报表**——它只负责随机抽人；
- **不做加权概率**（没有"差生优先""上次没被抽到的优先"这类规则），每个人概率均等；
- **不联网、无账号、无云端**，所有数据只在本机；
- **不支持抽三人及以上**，只有「抽一人」和「抽两人」两个按钮。

## 核心特点

- **常驻但不碍事**：默认是 50 px、50% 不透明度的圆角小块，可拖动、可调大小与弧度，尽量不遮挡课件
- **全文键盘焦点不被打断**：悬浮球用 `WS_EX_NOACTIVATE`，点击它不会把焦点从 PPT 抢走
- **关面板不退出程序**：点 `×`、点面板外任意位置、再点一次悬浮球都能关面板，程序继续在后台待命
- **没有任务栏杂项**：悬浮球和面板都是工具窗口，不占任务栏、不进 Alt+Tab
- **免安装单文件**：自包含 EXE，双击即用，不需要装 .NET、不需要管理员权限
- **数据与程序分离**：数据存在 `%LOCALAPPDATA%\ClassRollCall`，移动或删除 EXE 都不会丢名单

> ⚠️ 关于 PPT 全屏放映兼容性，本版本**没有在装有 Microsoft Office 的真实 PowerPoint 上验证过**。已实现与已验证的内容、以及 Windows 层面的固有限制，都写在 [技术说明-窗口置顶与PPT兼容性](docs/技术说明-窗口置顶与PPT兼容性.md#13-已知限制) 里，请先读那一节再投入使用。

- 目标平台：Windows 10 / 11（x64）
- 数据全部保存在本机，**不联网、无账号、无云端同步**

---
## 功能一览

| 模块 | 能做什么 | 关键实现位置 |
| --- | --- | --- |
| **悬浮球** | 无边框圆角悬浮球常驻桌面；单击开合点名面板；按住拖动并记住位置；右键弹功能菜单；`Ctrl` + 滚轮快速调大小（40–140 px） | `src/ClassRollCall.App/Views/BallWindow.xaml(.cs)`、`Native/WindowSubclass.cs` |
| **点名面板** | 独立小窗，贴悬浮球显示；「抽一人」/「抽两人」；下拉框切换班级；点 `×`、按 `Esc`、点面板外任意位置均可关闭（不退出程序）；拖动标题栏可移动，位置会记住 | `Views/PanelWindow.xaml(.cs)`、`Core/DrawService.cs` |
| **班级 / 人员管理** | 班级：新建 / 重命名 / 删除（二次确认）；学生：添加、编辑、删除、搜索、批量添加、删除选中、清空名单；班级之间名单完全隔离；同名学生视为不同学生（各自独立 ID） | `Views/ManageWindow.xaml(.cs)`、`Core/ClassService.cs`、`Core/StudentService.cs` |
| **Excel 导入导出** | 导入向导：选文件 → 选工作表 → 选姓名列 / 班级列 → 表头 → 预览 → 追加或替换（替换需二次确认）；自动跳过空行与空白姓名、识别纯数字异常项、可选是否跳过重名；导出当前班级为 `.xlsx` | `Views/Dialogs/ExcelImportWindow.xaml(.cs)`、`Core/ExcelService.cs`、`Core/ImportService.cs` |
| **抽取历史** | 每次抽取自动写入数据库；人员管理左侧显示当前班级最近抽取，完整历史窗口支持按班级筛选、按姓名搜索、**导出 CSV**、清空记录（最多保留 2000 条）；删除班级不会连带丢失历史 | `Views/HistoryWindow.xaml(.cs)`、`Core/HistoryService.cs` |
| **设置** | 悬浮球尺寸 / 不透明度 / 边缘弧度、面板宽高与姓名字号、开机自启动、托盘图标、抽取动画、持续置顶开关、数据目录查看、恢复默认 | `Views/SettingsWindow.xaml(.cs)`、`Core/AppSettings.cs` |
| **托盘** | 托盘图标 + 右键菜单：显示/隐藏点名面板、显示悬浮球、人员管理、设置、开机自启动（勾选态反映注册表真实状态）、退出应用 | `Services/TrayIconService.cs` |
| **开机自启动** | 写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`（值名 `ClassRollCall`）；**首次启动默认开启**；每次启动自动把注册表路径同步为当前 EXE 真实路径（移动程序后依然有效）；无需管理员权限 | `Core/AutoStartService.cs`、`Program.cs` |
| **单实例** | 命名互斥体 `Global\ClassRollCall.SingleInstance.v1`；第二个实例不创建新悬浮球，只让已有实例重申置顶，然后安静退出 | `Program.cs` |
| **后台常驻** | `ShutdownMode.OnExplicitShutdown`；关面板、关管理窗口、关设置窗口都只是关闭窗口，进程继续驻留；只有「退出应用」才真正结束进程 | `Program.cs`、`Services/WindowManager.cs` |

> 首次运行会创建「示例班级」并写入 48 位示例学生，**只写一次**：写入后 `settings.json` 里的 `demoDataSeeded` 会永久置位（`Services/SeedData.cs`），之后再清空、改名或删除示例班级，重启都不会把示例名单填回来。
>
> 打包时替换 `src/ClassRollCall.App/assets/SeedRoster.txt` 即可让 EXE 首次运行自带指定班级与名单（格式：`@class 班级名` 后跟每行一个姓名）。

## 技术栈


| 层 | 选型 | 说明 |
| --- | --- | --- |
| 运行时 | **.NET 10**（`net10.0-windows`） | 发布为自包含单文件，最终用户无需安装 .NET |
| UI | **WPF** | 悬浮球 / 面板 / 管理 / 设置全部是 WPF 窗口，XAML 见 `Themes/`、`Views/` |
| 托盘 | **Windows Forms `NotifyIcon`**（`UseWindowsForms=true`） | 只用于托盘图标与托盘右键菜单；工程里移除了 WinForms 的隐式 using，避免与 WPF 类型冲突 |
| 原生互操作 | **Win32 / DWM**（`user32.dll`、`dwmapi.dll`） | 置顶、工具窗口、`WS_EX_NOACTIVATE`、窗口子类化、显示器枚举、DPI；见 `Native/` |
| 存储 | **SQLite**（`Microsoft.Data.Sqlite` 8.0.11，WAL 模式） | 班级、学生、抽取记录；见 `Core/AppDatabase.cs` |
| Excel | **NPOI** 2.7.2 | 读 `.xlsx/.xls`、写 `.xlsx`，完全离线，不依赖 Office |
| 配置 | `System.Text.Json` | `settings.json`，驼峰字段，写入用「临时文件 + 原子替换」 |
| 测试 | xUnit（`tests/ClassRollCall.Tests`） | 覆盖 Core 层：设置钳制与序列化、姓名规则、抽取算法、数据库 CRUD、Excel 导入规则（当前 **192 个测试全部通过**） |

依赖包（两个工程）：

```text
src/ClassRollCall.App   -> Microsoft.Data.Sqlite 8.0.11
src/ClassRollCall.Core  -> Microsoft.Data.Sqlite 8.0.11, NPOI 2.7.2
```

---

## 环境要求

**构建 / 开发**

- Windows 10 或 Windows 11（x64）
- .NET 10 SDK（验证版本：`10.0.401`）
- 无需安装 Visual Studio；用 `dotnet` CLI 即可。装了 VS 2022/2026 的话直接打开 `ClassRollCall.slnx`

**最终用户**

- Windows 10 / 11（x64）
- 不需要安装 .NET 运行时（发布的是自包含单文件）
- 不需要管理员权限（清单里是 `asInvoker`）
- 不需要安装 Office（Excel 读写由 NPOI 完成）

```powershell
# 确认 SDK 版本
dotnet --version
```

---

## 构建

在仓库根目录（就是本 README 所在目录）执行：

```powershell
dotnet build
```

`dotnet build` 会自动使用根目录的 `ClassRollCall.slnx`，一次编译三个工程（App、Core、Tests）。

产物位置：

```text
src\ClassRollCall.App\bin\Debug\net10.0-windows\ClassRollCall.exe
```

也可以只编译某个工程：

```powershell
dotnet build src/ClassRollCall.App/ClassRollCall.App.csproj
```

> ⚠️ **编译前请先退出正在运行的实例**（托盘菜单 → 退出应用）。程序运行时 `ClassRollCall.exe` / `ClassRollCall.Core.dll` 被占用，`dotnet build` 会报 `MSB3021 / MSB3027`（文件被「课堂悬浮点名器」锁定）。这不是代码问题。

### 运行测试

```powershell
dotnet test
```

当前 192 个测试全部通过（覆盖 `ClassRollCall.Core` 层的设置、姓名规则、抽取、数据库、Excel 导入逻辑；UI 与 Win32 层没有自动化测试）。

---

## 发布单文件 EXE

```powershell
dotnet publish src/ClassRollCall.App/ClassRollCall.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

发布产物：

```text
src\ClassRollCall.App\bin\Release\net10.0-windows\win-x64\publish\ClassRollCall.exe
```

- 只分发 `ClassRollCall.exe` 这一个文件即可（约 75–80 MB；同目录下的 `ClassRollCall.Core.pdb` 是调试符号，可以不发）
- 工程文件里 `Release` 配置已经预置了 `RuntimeIdentifier=win-x64`、`SelfContained=true`、`PublishSingleFile=true`、`IncludeNativeLibrariesForSelfExtract=true`、`EnableCompressionInSingleFile=true`，所以下面这条更短的命令效果相同：

```powershell
dotnet publish src/ClassRollCall.App/ClassRollCall.App.csproj -c Release
```

- 没有开启裁剪（`PublishTrimmed=false`）和 ReadyToRun：WPF + 反射较多，裁剪风险大于收益
- 首次发布时会看到一条 `IL3000` 警告（`Assembly.Location` 在单文件下返回空字符串）。代码里已经用 `Environment.ProcessPath` 兜底（见 `Program.cs` 第 21 行注入 `AutoStartService.ExecutablePathOverride`），**不影响自启动功能**，可以忽略

---

## 运行与退出

```powershell
# 直接运行编译产物
.\src\ClassRollCall.App\bin\Debug\net10.0-windows\ClassRollCall.exe

# 或者运行发布出来的单文件
.\src\ClassRollCall.App\bin\Release\net10.0-windows\win-x64\publish\ClassRollCall.exe
```

- 启动后屏幕上会出现悬浮球，程序进入后台常驻（不占任务栏）
- 重复双击 EXE **不会**出现第二个悬浮球：后启动的实例会把已有实例的点名面板叫出来，然后自己退出
- 退出方式：托盘图标右键 →「退出应用」，或右键悬浮球 →「退出应用」（直接结束程序，进程正常退出）

---

## 项目结构

```text
dmq/
├─ ClassRollCall.slnx                    # 解决方案（App + Core + Tests）
├─ README.md                             # 本文件
├─ docs/                                 # 使用与开发文档
│  ├─ 使用说明.md
│  ├─ 开机自启动说明.md
│  ├─ 数据文件说明.md
│  └─ 技术说明-窗口置顶与PPT兼容性.md
├─ src/
│  ├─ ClassRollCall.App/                 # WPF 外壳（产出 ClassRollCall.exe）
│  │  ├─ Program.cs                      # 入口：单实例、首次运行、启动流程
│  │  ├─ App.xaml / App.xaml.cs
│  │  ├─ app.manifest                    # PerMonitorV2 DPI、asInvoker
│  │  ├─ assets/app.ico                  # EXE / 窗口 / 托盘共用图标
│  │  ├─ Native/
│  │  │  ├─ NativeMethods.cs             # P/Invoke 与常量
│  │  │  ├─ WindowLayer.cs               # 置顶 / 工具窗口 / 定位 / 显示器
│  │  │  └─ WindowSubclass.cs            # WndProc 子类化（悬浮球鼠标）
│  │  ├─ Services/
│  │  │  ├─ AppHost.cs                   # 应用级容器（设置、数据库、服务）
│  │  │  ├─ WindowManager.cs             # 窗口创建/定位/置顶维持/右键菜单
│  │  │  ├─ TrayIconService.cs           # 托盘图标与菜单
│  │  │  └─ SeedData.cs                  # 首次运行的示例班级与示例名单
│  │  ├─ Themes/{Styles,Light}.xaml      # 样式与浅色主题
│  │  └─ Views/
│  │     ├─ BallWindow.xaml(.cs)         # 悬浮球
│  │     ├─ PanelWindow.xaml(.cs)        # 点名面板
│  │     ├─ ManageWindow.xaml(.cs)       # 人员管理
│  │     ├─ SettingsWindow.xaml(.cs)     # 设置
│  │     ├─ Theme.cs / AppIcon.cs
│  │     └─ Dialogs/
│  │        ├─ ExcelImportWindow.xaml(.cs)
│  │        └─ InputDialog.xaml(.cs)
│  └─ ClassRollCall.Core/                # 业务与数据（类库，无 UI 依赖）
│     ├─ AppPaths.cs                     # 数据目录与文件路径
│     ├─ AppSettings.cs                  # 设置模型 + SettingsStore
│     ├─ AppDatabase.cs                  # SQLite 建表与连接
│     ├─ AppLog.cs                       # 本地日志
│     ├─ AutoStartService.cs             # 开机自启动（注册表）
│     ├─ Models.cs                       # SchoolClass / Student / 姓名规则
│     ├─ ClassService.cs                 # 班级增删改查
│     ├─ StudentService.cs               # 学生增删改查
│     ├─ DrawService.cs                  # 随机抽取（部分洗牌）
│     ├─ ExcelService.cs                 # Excel 读写与列识别
│     └─ ImportService.cs                # 导入编排（追加/替换/重名/空白）
├─ tests/ClassRollCall.Tests/            # xUnit 测试（覆盖 Core 层，192 个测试）
│  ├─ AppSettingsTests.cs                # 设置默认值 / Clamp / 重置
│  ├─ SettingsStoreTests.cs              # settings.json 读写与损坏处理
│  ├─ NameRulesTests.cs                  # 姓名与班级名规范化、合法性
│  ├─ DrawServiceTests.cs                # 抽取概率与不重复
│  ├─ DatabaseServiceTests.cs            # 班级 / 学生 CRUD 与级联删除
│  ├─ ImportServiceTests.cs              # 追加 / 替换 / 重名 / 空白 / 班级列
│  └─ TestSupport.cs                     # 测试用临时数据库夹具
├─ tools/                                # 开发期辅助脚本（截图、点击、图标生成）
└─ _spike/SqliteSpike/                   # 早期 SQLite 可行性验证（不在解决方案内）
```

---

## 文档索引

| 文档 | 面向 | 内容 |
| --- | --- | --- |
| [docs/使用说明.md](docs/使用说明.md) | 老师 / 最终用户 | 悬浮球与面板操作、班级与名单管理、Excel 导入导出、设置项、托盘、退出、常见问题 |
| [docs/开机自启动说明.md](docs/开机自启动说明.md) | 老师 / 运维 | 自启动原理、默认值、开关位置、路径同步、手工检查与删除 |
| [docs/数据文件说明.md](docs/数据文件说明.md) | 老师 / 运维 | 数据放在哪、备份恢复、设置损坏时的行为、卸载步骤 |
| [docs/技术说明-窗口置顶与PPT兼容性.md](docs/技术说明-窗口置顶与PPT兼容性.md) | 开发者 | 为什么用 Win32 置顶、`WS_EX_NOACTIVATE` 与 WPF 鼠标输入的坑、周期性重申置顶、点击穿透、DPI，以及**已知限制** |
