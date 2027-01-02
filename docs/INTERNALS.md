# Codex Highlighter internals

Technical notes for contributors and coding agents. The READMEs are for people using the tool; anything about how it works belongs here.

## Architecture

- `src/CodexHighlighter.cs` is a WinForms tray app built with the .NET Framework C# compiler that ships with Windows (`build.ps1`, no .NET SDK). It locates Codex, starts it with a Chrome DevTools Protocol (CDP) endpoint, and injects the runtime.
- `src/highlighter.js` is the injected runtime. It is embedded in the executable as a resource.
- `src/HighlightManagerForm.cs` is the data manager window (search, notes, locate, Markdown/JSON export and import).
- Codex for Windows is an MSIX Store package (AUMID `OpenAI.Codex_2p2nqsd0c76g0!App`, main executable `app\ChatGPT.exe`). Store installs are activated through `IApplicationActivationManager` with arguments (`PackagedCodexActivation`), which keeps package identity and the existing profile. Unpackaged installs are started directly.

## Debugging endpoint

Codex is launched with `--remote-debugging-address=127.0.0.1 --remote-debugging-port=<port>` (default 9460, next free port otherwise). The endpoint is bound to loopback only. It can only be enabled when the process starts; production Codex ignores `CODEX_ELECTRON_CHROMIUM_SWITCHES`, so there is no way to add it to a running instance.

The runtime is injected into main renderer targets with `Page.addScriptToEvaluateOnNewDocument` plus an immediate evaluation, and re-injected when targets change.

## Opening Codex normally (1.4.0)

People open Codex from its own Start menu entry, taskbar pin or desktop icon, which starts it without the endpoint. The tray app handles this as follows:

1. A one-second process watch (`ProcessWatchTick`) notices a new `ChatGPT.exe` that started within the last 20 seconds and requests an immediate monitor pass.
2. While there is no highlighting connection, `MonitorTick` calls `RestartFreshUnportedLaunch`. It inspects the root (non `--type=`) Codex processes through WMI (`Win32_Process` command line, creation time, parent).
3. `CodexAutoRestart.ChooseRestartCandidate` picks the oldest root only when no root already has the port and that root is at most 20 seconds old. Later roots are short-lived hand-off processes from another click; an older root is a window already in use and is never touched.
4. `CodexProcessManager.TerminateFreshLaunch` re-reads the process, checks again that it has the same creation time, the expected executable, no port and is still fresh, then ends only that process tree (descendants created after the root), deepest first, and waits up to eight seconds.
5. Codex is reopened through the normal launch path with a free port. A two-minute cooldown prevents loops if the relaunch fails to connect.

Users can turn this off with the tray item **Enable highlights however Codex is opened** (Chinese: **从任意入口打开 Codex 都自动启用高亮**); it stores an `auto-restart-disabled` marker file in the data directory.

Known limits: Codex's own sign-in autostart can run before the tray app (also started at sign-in), so that instance may be too old to restart and gets the notification instead. Ending the fresh instance briefly shows and closes a window.

Safety rules enforced by `tests/test-host-safety.ps1`:

- Background failure handling never closes or launches Codex.
- The only unattended restart is `RestartFreshUnportedLaunch`, which must check the opt-out switch, the candidate rule and the cooldown.
- `.Kill(` inside `CodexProcessManager` is allowed only in `TerminateFreshLaunch`, which must re-verify freshness and the missing port.
- The tray action **连接或重启 Codex（需确认）** is the only path that closes an established window. After the first confirmation it posts `WM_CLOSE` to every visible Codex window. Codex usually hides to the notification area rather than quitting, so if it is still running the user gets a second warning dialog (default button: No); only a Yes there calls `CodexProcessManager.ForceClose`, which ends the Codex processes. `.Kill(` is allowed only in `TerminateFreshLaunch` and `ForceClose`, and `ForceClose` has exactly one caller.

## Tray states

The icon is yellow while highlighting is active and grey otherwise. If Codex runs for a minute without a connection, one notification is shown. Connection failures log one stack trace per outage, then single-line summaries at 10, 100 and hourly, plus a reconnect line.

## Anchoring

Each record stores the exact quote, prefix/suffix context, text position, message fingerprint, scope hash and page context key. A mutation observer re-anchors highlights after virtualized or React-rendered content changes, in cooperative idle-time slices with cached scope records. Highlights are painted with the CSS Custom Highlight API, so React-managed DOM is never wrapped or rewritten. Supported content: plain transcript text, side chats, literal text cards, syntax-highlighted code across multiple nodes, KaTeX (visible layer only, not the hidden MathML/TeX copy), native tables, ARIA grids and CSS grid/div tables.

Locate (`reveal(id)`) only works in the conversation currently open: most records carry the generic context key `app://-/index.html`, because Codex does not expose a stable conversation address to the page.

The toolbars live in a shadow DOM. The palette prefers a position below the selection and avoids Codex's own selection menus. The note editor captures keyboard events at the window level so typing never reaches Codex's shortcuts.

## Storage and retention

Data lives in `%LOCALAPPDATA%\CodexHighlighter\highlights.json` (override with the absolute path in `CODEX_HIGHLIGHTER_HOME`, used by tests). The page syncs by revision in small chunks.

Rolling retention: when a new selection brings the total to 2,000, the oldest 1,000 by creation time are backed up to `backups\auto-prune` by the native monitor and then removed. If already at 2,000, the next addition leaves 1,001. Startup, import, recolor and manual deletion never prune. A failed backup or save keeps the original data. Backups are never deleted automatically.

Notes are capped at 2,000 characters; blank notes are removed.

## Language

`Ui.T(chinese, english)` in `CodexHighlighter.cs` picks every native string: Chinese when the Windows display language is Chinese, English otherwise, with `CODEX_HIGHLIGHTER_LANG=zh|en` as an override. The host sets `window.__CODEX_HIGHLIGHTER_LANG__` before the injected script, and `highlighter.js` reads its labels from `STRINGS[LANG]`, so the page always matches the tray. Status text is display-only and never compared.

## Installer

`install.ps1` installs per user under `%LOCALAPPDATA%\CodexHighlighter\app`, stops an older running copy, and creates:

- Start menu: `Codex Highlighter.lnk` and the launch shortcut (`--open-codex`), named `Codex（带高亮）.lnk` on Chinese Windows and `Codex (with highlights).lnk` otherwise. Installing in one language removes the other name; uninstall removes both.
- Startup folder: `Codex Highlighter.lnk` (`--startup`, tray only, never opens Codex).
- Desktop launch shortcut only with `-DesktopShortcut`; otherwise an existing one is removed.

`WScript.Shell` converts shortcut file names to the ANSI code page, so shortcuts are saved under an ASCII name and renamed. Scripts that contain Chinese text must be saved as UTF-8 with BOM for Windows PowerShell 5.1.

The tray app is started detached through `Win32_Process.Create`, with a shell fallback.

## Tests

```powershell
npm ci
.\tests\run-tests.ps1 -SkipCodexCheck
```

The suite covers JavaScript syntax, embedded resources, data validation, Codex discovery, loopback ports, process-safety rules, the installer, and real-Chromium behavior (selection in main and side chats, five colors, menu avoidance, re-anchoring, adjacent selections, recoloring, hover delete, notes, locate). Browser tests use the system Chrome or Edge with the Playwright version pinned in `package.json`. Without `-SkipCodexCheck` a native self-test also expects a running Codex. Tests run with a temporary `CODEX_HIGHLIGHTER_HOME`. GitHub Actions runs the suite in Windows PowerShell 5.1 on pushes to `main` and on pull requests.

## Conventions

- C# and PowerShell files use CRLF; `highlighter.js` and browser tests use LF.
- Keep the version in sync across `CodexHighlighter.cs` (assembly and `Version`), `highlighter.js`, `package.json`, `package-lock.json`, `scripts/package-release.ps1` and the README badges.
- Verified versions are tracked in `docs/COMPATIBILITY.md`; release notes go in `CHANGELOG.md` and `docs/releases/`.
