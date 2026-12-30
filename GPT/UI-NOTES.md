# GPT — Single-window ChatGPT WebView

The desktop app is a minimal native WPF shell that displays the official ChatGPT website at https://chatgpt.com/.

## Window and browser architecture
- Exactly one application window: the existing rounded WPF main window.
- The ChatGPT website is hosted inside that window by Microsoft's WebView2 (Edge/Chromium runtime).
- WebView2 SDK package: Microsoft.Web.WebView2 1.0.4443.33.
- No standalone browser window, hidden window, second app window, address bar, tabs, or custom chat/API layer.
- New-window requests are redirected into the existing WebView2 surface.
- The app does not automate login, scrape cookies, extract browser credentials, or bypass account checks.

## Login and profile persistence
- Sign in to ChatGPT normally inside the embedded page the first time.
- WebView2 stores its own cookies and website data in:
  %LocalAppData%\GPT\ChatGPTWebProfile
- The profile persists between launches, so a valid login should remain signed in unless the website expires the session or the user signs out.
- This profile is separate from the user's Microsoft Edge profile; existing Edge cookies are not copied or imported.
- The app uses the normal ChatGPT website and the permissions/limits of the account signed in there. It does not provide API access or change the account's plan.

## Runtime requirements
- .NET 10 Desktop Runtime.
- Microsoft Edge WebView2 Runtime. It is commonly installed with Microsoft Edge, but may need a separate Evergreen Runtime installation on some PCs.
- Internet access to load ChatGPT and its sign-in providers.

## Window shape
- The app uses a native Windows window region to clip the full client surface to rounded corners.
- This replaces WPF AllowsTransparency because WebView2's native child/composition surface is not reliably rendered inside a layered transparent WPF window.
- Resize hit-testing remains implemented with WM_NCHITTEST.
- The native region is pixel-based; its corner edge may look less antialiased than the previous all-WPF transparent mockup. This needs real Windows visual testing at multiple DPI scales.

## Build and validation
- Framework-dependent win-x64 publish; no .NET runtime is bundled.
- GitHub Actions validates restore, compilation, and publish output.
- CI cannot verify ChatGPT login, account availability, live website behavior, or visual edge quality on a real Windows desktop.
