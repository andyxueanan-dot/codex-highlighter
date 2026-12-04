# Security

## Security model

The helper starts Codex with a Chrome DevTools Protocol (CDP) endpoint bound to `127.0.0.1`. When Codex is opened from its own icon, the helper may end that instance within its first 20 seconds, once, and reopen it with the endpoint; this can be turned off in the tray menu. A Codex window already in use is never closed automatically: the tray reconnect action asks for confirmation, requests a normal close, and ends Codex only after a second confirmation. The helper rejects non-loopback endpoints and does not modify the Codex installation, login state, or API configuration.

While the helper is running, another process under the same local Windows account may be able to connect to that debugging endpoint. Do not use the tool on a shared or untrusted Windows account. Exit Codex Highlighter and restart Codex normally when you do not need highlighting.

Highlight data is stored locally under `%LOCALAPPDATA%\CodexHighlighter`. It is not sent to a server by this project.

## Reporting a vulnerability

Please use GitHub private vulnerability reporting if it is available for the repository. Otherwise, open an issue without publishing exploit details and ask the maintainer for a private contact channel.
