# ChatGPT WPF entry window

This project currently contains a single native WPF window.

- The client area displays only the ChatGPT name and the https://chatgpt.com/ address.
- No WebView2, browser engine, embedded web page, external process, or secondary window is used.
- The displayed URL is informational text; it does not navigate or open another application.
- The custom WPF title bar provides standard minimize, maximize/restore, close, and drag behavior.
- The window uses standard square corners; no custom rounded-corner or Win32 window-region code is included.

This is a static WPF entry screen, not a ChatGPT web client. It does not sign in or load ChatGPT content.
