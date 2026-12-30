# GPT UI Notes

The window uses a rounded dark desktop layout:
- Window shell: 14 DIP
- Sidebar and main canvas: 21 DIP
- Composer: 25 DIP
- Message cards: 19–22 DIP
- Navigation controls: 13 DIP

## Win10-style self-drawn window

- The window is WPF borderless with `AllowsTransparency="True"`; no `WindowChrome` or Windows 11 DWM corner preference is used.
- WPF draws the transparent outer area, 14-DIP rounded frame, title bar, and controls.
- A `RectangleGeometry` clip follows the frame size to keep child content inside the rounded outline.
- `WM_NCHITTEST` supplies the 8-DIP resize edges and corners, while the existing title-bar handlers retain dragging and double-click maximize.
- On maximize, the frame radius and border are removed.
- WPF layout remains in device-independent units with layout rounding and pixel snapping enabled.

The layered transparent window is a deliberate trade-off: it enables self-drawn outer corners on Windows 10, but may have different composition/performance characteristics from an opaque native window. The build does not prove edge quality. Test on Windows at 100%, 125%, 150%, and 200% DPI, plus resize and maximize/restore.

The app remains a visual interaction prototype; it does not call an AI API or persist chat history.
