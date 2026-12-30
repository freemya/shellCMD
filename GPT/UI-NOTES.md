# Simple Browser

A minimal single-window Windows desktop browser written in C# and WPF, using Microsoft Edge WebView2 as the rendering and browser engine.

## Features
- One native rounded WPF window; no separate browser windows are created.
- WebView2 browser surface with address and search bar.
- Back, forward, reload/stop, and home navigation.
- Enter a URL or type search terms (Bing search).
- Browser history and website data persist in the local profile.
- Normal website sign-in and cookies persist between launches.
- Native WebView2 context menus and website downloads.
- New-window requests are routed into the current browser surface.
- Keyboard shortcuts: Ctrl+L, Enter, F5/Ctrl+R, Alt+Left, Alt+Right, Esc.

## Homepage
The initial homepage is ChatGPT at https://chatgpt.com/. The address bar can navigate to other HTTP/HTTPS websites. Search terms use Bing.

## Browser profile
WebView2 stores cookies, history, cache, and site data in:
%LocalAppData%\SimpleBrowser\WebView2Profile

This is a dedicated profile. It does not import or read cookies from Edge, Chrome, or another browser.

## Technology
- .NET 10 WPF
- Microsoft.Web.WebView2 1.0.4443.33
- Microsoft Edge WebView2 Runtime (Evergreen)

## Limitations
This is a simple single-view browser, not a full Chromium fork. It does not include tabs, extension management, sync, password-manager UI, private browsing, or a custom download manager. Websites and sign-in flows are handled by the embedded WebView2 engine and may impose their own restrictions on embedded browsers.

## Build and validation
- Framework-dependent win-x64 publish; .NET runtime is not bundled.
- CI validates NuGet restore, compilation, and publishing.
- CI does not verify interactive navigation, sign-in, or rounded-corner rendering on a real Windows desktop.
