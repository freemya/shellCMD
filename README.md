# GPT Desktop UI

独立的 WPF 桌面窗口原型，目标框架为 .NET 10 / Windows。

## 当前内容
- 无系统标题栏的自绘标题栏，支持拖动、双击最大化、最小化、最大化和关闭。
- 使用 DWM 窗口圆角偏好，并对 WPF 内容层做圆角裁剪。
- 保留系统原生窗口缩放命中测试。
- 深色 GPT 风格侧栏、对话区域和输入框。
- 输入与消息气泡仅用于验证 UI 交互；尚未接入模型 API。

## 构建
```powershell
dotnet build GPT/GPT.csproj -c Release
dotnet publish GPT/GPT.csproj -c Release -r win-x64 --self-contained false
```

Windows 11 的 DWM 圆角由系统合成器绘制；其他 Windows 版本会回退到 WPF 内容裁剪。需要在 Windows 实机上检查窗口四角、缩放和最大化状态。
