# GPT Desktop UI

独立的 WPF 桌面窗口 UI 原型，目标框架为 .NET 10 / Windows。

## 当前界面
- 深色 GPT 桌面布局：左侧工作区导航、最近对话、主聊天画布和顶部工具栏。
- 全局圆角视觉：26px 窗口外框、圆角侧栏、导航按钮、功能卡片、对话消息卡片和悬浮输入框。
- 自绘标题栏：拖动、双击最大化、最小化、最大化和关闭。
- 使用 DWM 窗口圆角偏好，并对 WPF 内容层做圆角裁剪。
- 保留窗口缩放命中测试。
- 支持新建对话、输入消息和 Ctrl+Enter 发送；当前回复为 UI 演示文案，尚未连接模型 API。

## 构建
```powershell
dotnet restore GPT/GPT.csproj
dotnet build GPT/GPT.csproj -c Release
dotnet publish GPT/GPT.csproj -c Release -r win-x64 --self-contained false
```

GitHub Actions 会在 `GPT` 分支更新时构建 Windows x64 版本，并上传 `GPT-Desktop-win-x64` artifact。该产物为 framework-dependent，不包含 .NET Runtime；运行电脑需安装 .NET 10 Desktop Runtime。

Windows 11 的 DWM 圆角由系统合成器绘制；其他 Windows 版本回退到 WPF 内容裁剪。仍需在 Windows 实机检查窗口四角、缩放和最大化状态。
