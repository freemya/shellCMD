# GPT UI Notes

The window uses a rounded dark desktop layout. The design radius system is intentionally generous:
- Window shell: 14 px
- Sidebar and main canvas: 21 px
- Composer: 25 px
- Message cards: 19–22 px
- Navigation controls: 13 px

## Window rendering

- The window stays on WPF with `AllowsTransparency="False"`; it does not use a per-pixel-alpha layered window.
- `WindowChrome` owns the non-client resize border and window-corner behavior while the custom title bar keeps its existing drag and double-click handlers.
- The outer WPF frame uses a 14-DIP `CornerRadius` and a matching `RectangleGeometry` clip. The radius is set to zero when maximized.
- The geometry is expressed in device-independent units, so WPF scales it with monitor DPI. `UseLayoutRounding` and `SnapsToDevicePixels` remain enabled.
- This is a rendering implementation change, not proof of visual quality: Windows desktop testing is still required at 100%, 125%, 150%, and 200% DPI, including resize and maximize/restore.

The app is a visual interaction prototype only. It does not call an AI API or persist chat history.
