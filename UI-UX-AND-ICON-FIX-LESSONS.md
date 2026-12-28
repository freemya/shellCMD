# SHELL / CMD UI 优化与图标修复复盘

> 本文记录 shellCMD 项目在 WPF 界面和 Windows 任务栏图标修复中出现过的错误方向、根因、正确改法及后续 UI 优化约束。

## 1. UI 优化目标与边界

SHELL（PowerShell）和 CMD 使用相近的 WPF 主窗口结构。后续优化应建立一致的视觉系统，同时保留各自的命令语义和专属功能。

- 统一深色主题的颜色令牌、面板层级、边框、圆角、阴影、字号、间距和控件高度。
- 强化信息层级：窗口标题/任务状态/主要命令区/会话列表/输出区/辅助操作应有明确主次。
- 优化命令输入和输出阅读体验：等宽字体用于终端文本；普通 UI 文案使用清晰易读的界面字体；长输出可滚动、可选择、不会挤压主操作区。
- 统一 Button、ToggleButton、TextBox、ComboBox、列表项、上下文菜单的默认/悬停/按下/禁用/焦点状态。
- 使用 Grid、DockPanel、分栏比例和滚动容器处理布局，不依赖大量固定坐标；检查 1180×720 最小窗口及常用 DPI 缩放。
- 保留键盘导航、快捷键、焦点可见性、错误提示和危险操作确认。
- UI 重构不得改变命令执行、管理员会话、进程/管道通信、历史记录和设置存储逻辑。

## 2. 本次实际出现的错误方向与正确改法

### 错误 A：将 WinForms 窗口图标代码原样搬到 WPF

参考项目的思路是“EXE 嵌入图标，并显式设置主窗口图标”，这个思路可复用；WinForms 的具体窗体代码不可原样搬进 WPF。

**正确方法：**
- .csproj 使用 ApplicationIcon 将对应 .ico 嵌入 EXE。
- WPF 主窗口使用 System.Drawing.Icon.ExtractAssociatedIcon 从当前 EXE 提取图标。
- 用 Imaging.CreateBitmapSourceFromHIcon 转成 WPF BitmapSource，Freeze() 后赋给 Window.Icon。
- XAML 中保留 pack://application:,,,/Assets/SHELL.ico 或 CMD.ico 作为回退。
- 确认代码文件引入 System.Windows.Media.Imaging，并且方法放在正确的主窗口 partial class 内。

### 错误 B：调用了方法，却没有提交方法实现（CMD）

CMD 主窗口曾出现 CS0103，因为构造函数调用 ApplyExecutableIcon()，但方法定义漏提交。

**正确方法：**
- 新增调用和方法实现必须作为同一变更提交。
- 检查方法定义是否位于 CMDEnhancedManager.MainWindow 类中，且没有放到错误 namespace 或类外。
- 提交前对 SHELL、CMD 两个项目分别构建，不能用其中一个项目编译通过推断另一个也通过。

### 错误 C：遗漏 WPF BitmapSource API 的命名空间（SHELL）

SHELL 曾因缺少 using System.Windows.Media.Imaging; 无法解析 Imaging 和 BitmapSizeOptions。

**正确方法：**
- 在使用这些 WPF 类型的文件中显式引入 using System.Windows.Media.Imaging;。
- 以目标项目的实际编译结果为准，不假设不同项目的 using 自动一致。

### 错误 D：错误地引入新的 V2 AppUserModelID

曾尝试设置 freemya.SHELL.TaskbarIconV2 / freemya.CMD.TaskbarIconV2。这不是已证实的根因修复，并可能改变 Windows 应用身份和任务栏分组行为。

**正确方法：**
- 不随意更换 AppUserModelID，不将其作为图标刷新问题的首选方案。
- 先检查 EXE 资源图标、WPF Window.Icon、快捷方式图标和最终发布文件。
- 仅在确有应用身份/分组需求时才设计 AppUserModelID，并测试固定任务栏后的行为。

### 错误 E：图标绘制比例被改动，导致留白变窄

曾调整图标生成脚本时放大了主体图案，使原始留白和视觉比例被破坏。

**正确方法：**
- 保持原设计的 256×256 画布、48px 圆角半径、原 glyph 比例及居中逻辑。
- 生成包含 256/128/64/48/32/16 等尺寸的 ICO。
- 对每个尺寸检查透明边距、圆角、抗锯齿和图形是否偏移；不要通过裁边换取“更大”的错觉。

## 3. WPF 图标的标准实现步骤

1. 分别确认 SHELL 和 CMD .csproj 中的 ApplicationIcon 指向各自正确图标文件。
2. 保留各自 XAML 的 pack URI 静态图标。
3. 在 InitializeComponent() 后调用 ApplyExecutableIcon()。
4. 从 Environment.ProcessPath 提取 EXE 关联图标，转换为 WPF BitmapSource，冻结后赋值。
5. 提取失败时静默保留 XAML 回退图标，不能因此阻断窗口启动。
6. 确认最终发布 EXE 中确实嵌入正确图标；在 Windows 10 实机检查标题栏、任务栏、快捷方式和固定后的缓存行为。

## 4. SHELL 与 CMD 的 UI 一致性规范

- 共用相同的主题色和通用控件 Style；专属功能样式使用有语义的资源键，不复制出大量近似但不一致的样式。
- 主操作按钮、次操作按钮、危险操作按钮应有明确视觉区分。
- 任务状态使用文字加颜色/图标表达，避免仅靠颜色。
- 终端输出使用等宽字体，支持长行横向查看和长输出纵向滚动。
- 命令输入区域应有明确焦点态；快捷键和上下文菜单行为不得因模板重写而丢失。
- 窗口自定义标题栏需验证拖动、双击最大化、还原、最小化、关闭和窗口边缘缩放。
- 任何控件模板改动都要检查键盘焦点、禁用态、下拉弹层、选择态和高 DPI 显示。

## 5. 构建与回归检查清单

- [ ] 只修改 shellCMD 仓库，不改其他项目。
- [ ] SHELL 和 CMD 分别通过 Debug/Release 构建。
- [ ] XAML 所有事件处理器、控件名称、绑定路径都能解析。
- [ ] 不破坏会话创建/选择/关闭、历史记录、设置保存、命令输入和输出。
- [ ] 不破坏管理员授权、Named Pipe 通信、子进程生命周期。
- [ ] 不改变原始图标绘制比例和留白。
- [ ] 发布包包含正确 EXE 图标和资源。
- [ ] 在 Windows 10 实机检查 100%/125%/150% DPI、窗口缩放、任务栏图标。
- [ ] CI 通过只表示构建/打包成功；实机行为必须单独标记验证结果。

## 6. 后续排错纪律

1. 先读取目标文件和当前分支状态，再动手。
2. 每次只处理一个可验证的问题，避免同时引入 AppID、图标重绘和窗口逻辑等多个变量。
3. 每次提交前搜索所有调用点与定义，检查 namespace、partial class、using 和项目引用。
4. 构建失败时先读取完整日志，按首个真实编译错误修复，不凭猜测叠加改动。
5. 视觉改动优先改资源和样式，避免重写整个窗口 XAML。
6. 对未在 Windows 10 实机验证的效果，明确标记为待验证。
