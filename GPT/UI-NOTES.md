# GPT — Native Rounded Chat UI with Free Online AI

A native WPF recreation of a modern ChatGPT-style conversation page, connected to the Groq API's free tier.

## Deliberate implementation choices
- The interface is rendered directly with WPF XAML and C#.
- No WebView2, browser control, HTML, JavaScript, embedded browser, hidden web window, or secondary application window.
- The existing single native WPF window, rounded silhouette, sidebar, conversation area, and pill-shaped composer are retained.
- Chat requests are sent directly from the WPF application to the Groq HTTPS Chat Completions endpoint.
- The initial model is `openai/gpt-oss-20b`. Model availability and free quotas are controlled by Groq and may change.
- Conversation context is kept in memory for the current chat session only; it is not uploaded to this repository or persisted as local chat history.

## Free API setup
1. Create a Groq account and a free API key at https://console.groq.com/keys.
2. In the app, click the account card at the bottom of the sidebar.
3. Paste the key into the inline API setup panel and save it.
4. Return to chat and send a message.

The key is encrypted with Windows DPAPI and stored under the current user's LocalAppData folder. It is not embedded in source code, committed to Git, or written to application logs. Do not share the key with anyone.

Groq's free tier has rate and daily usage limits. The app does not automatically upgrade the account, add a payment method, or fall back to a paid endpoint. A quota/rate-limit response is shown in the chat.

## Network and privacy behavior
- Online inference requires an internet connection and sends the conversation messages to Groq's API.
- This is a Groq-hosted open model, not OpenAI ChatGPT and not the user's ChatGPT Free account.
- This first online version performs model inference only; it does not include a web-search/browsing tool.
- Do not send passwords, financial details, confidential files, or other sensitive information through a free-tier provider unless you have reviewed its current data terms.

## Build
Framework-dependent win-x64 publish. .NET 10 Desktop Runtime is required on the target PC.

## Validation
GitHub Actions build validates compilation and publish output only. Live API use requires the user to configure a valid Groq key. Rounded-edge appearance and DPI behavior still require testing on Windows at 100%, 125%, 150%, and 200% scaling.
