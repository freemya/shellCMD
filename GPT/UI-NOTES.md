# GPT — Native Rounded Chat UI Preview

A native WPF recreation of a modern ChatGPT-style conversation page.

## Deliberate implementation choices
- The interface is rendered directly with WPF XAML and C#.
- No WebView2, browser control, HTML, JavaScript, embedded browser, hidden web window, or web runtime.
- Rounded app silhouette, rounded navigation actions, suggestion tiles, and pill-shaped composer.
- The app's single native WPF window is the desktop surface; there is no second/embedded window.
- The composer demonstrates local message layout only. It does not call an AI service.

## Build
Framework-dependent win-x64 publish. .NET 10 Desktop Runtime is required on the target PC.

## Validation
GitHub Actions build validates compilation and publish output only. Rounded-edge appearance and DPI behavior still require testing on Windows at 100%, 125%, 150%, and 200% scaling.
