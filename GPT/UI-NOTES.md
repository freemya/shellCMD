# GPT Desktop — Minimal Rounded Window

This branch is currently a minimal WPF window shell, not a chat application. The client area is intentionally blank.

## Retained
- Win10-style self-drawn transparent WPF window.
- 14-DIP rounded outer frame when windowed; square frame when maximized.
- Custom title bar with drag, double-click maximize, minimize, maximize/restore, and close.
- Eight-direction resize hit testing through Win32 `WM_NCHITTEST`.

## Removed
- Sidebar, recent-chat examples, welcome panel, feature cards, chat history mockup,
  message bubbles, prompt composer, tool/model placeholders, share/settings controls,
  and simulated AI responses.
- No model/API integration, persistence, account, or other application features.

## Validation
The Windows GitHub Actions workflow compiles and publishes the framework-dependent
win-x64 application. Build success does not verify visual edge quality or runtime
behavior; test on Windows at 100%, 125%, 150%, and 200% display scaling.
