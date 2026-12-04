# Codex Highlighter

English | [简体中文](README.zh-CN.md)

<p align="center">
  <img src="assets/hero.png" alt="Codex Highlighter — persistent five-color highlights for desktop transcripts" width="100%">
</p>

<p align="center"><strong>Keep the important parts of your Codex conversations visible.</strong></p>

<p align="center">
  <img alt="Windows" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows">
  <img alt="Version" src="https://img.shields.io/badge/version-1.3.0-ffca28">
  <img alt="License" src="https://img.shields.io/badge/license-MIT-2ea44f">
</p>

> An unofficial community project. It is not affiliated with or endorsed by OpenAI. Codex updates may change internal UI structure and temporarily break compatibility.

Codex Highlighter adds one focused feature to the Windows Codex desktop app: select transcript text, choose a color, and keep a persistent highlight.

It does not add translation, summarization, AI prompts, or a system-wide screen overlay.

## Highlights

| Feature | What it does |
| --- | --- |
| Five colors | Yellow, green, cyan, pink, and purple for different kinds of notes. |
| Main + side chat | Works across the primary transcript and secondary conversation panels. |
| Persistent anchors | Re-finds highlighted text after React updates, scrolling, and app restarts. |
| Hover delete | Move the pointer over a highlight and remove it without selecting it again. |
| Notes | Attach a note to any highlight from its hover bar or the data manager. |
| Jump back | Double-click a record in the data manager to scroll Codex to it and flash it. |
| Markdown export | Export all or selected highlights, with their notes, as a Markdown file. |
| Native-menu avoidance | Places the palette away from Codex's own selection actions. |
| Local-first | Stores highlight records on your device; no project server is involved. |
| Data manager | Search, annotate, delete, clear, import, and export highlights from the tray menu. |
| Performance-aware | Incremental revision sync, indexed anchors, local observers, and idle-time re-anchoring. |
| Literal text support | Highlights plain-text cards and syntax-highlighted code spanning multiple DOM nodes. |
| Table support | Highlights native tables, ARIA grids, and CSS grid/div tables. |
| Formula support | Highlights visible KaTeX formulas without anchoring to hidden MathML/TeX copies. |

## See it in action

<p align="center">
  <img src="assets/demo-palette.png" alt="Five-color palette working in a main transcript and side chat" width="100%">
</p>

<details>
  <summary><strong>Hover to delete</strong></summary>
  <br>
  <img src="assets/demo-hover-delete.png" alt="A delete button appearing above highlighted text on hover" width="100%">
</details>

> The screenshots are rendered by the actual injection script on a privacy-safe local demo fixture. They contain no personal Codex conversations.

## Quick start

Requirements: Windows 10 or 11 and the Codex desktop app.

### Install a release

1. Download the latest package from [GitHub Releases](https://github.com/andyxueanan-dot/codex-highlighter/releases/latest).
2. Extract the archive.
3. Run `install.ps1` in PowerShell. The installer uses the current user account and does not require administrator access.
4. Open **Codex（带高亮）** from the desktop or Start menu. When Codex is closed, this starts it with highlighting in one step, avoiding a later restart.

The shortcut reuses an existing tray monitor and resolves Codex's current install location after Store updates. Pass `-NoDesktopShortcut` to skip the desktop icon.

### Build from source

```powershell
git clone https://github.com/andyxueanan-dot/codex-highlighter.git
cd codex-highlighter
.\build.ps1
.\Start-Codex-Highlighter.cmd
```

1. Run the launcher. It starts Codex with highlighting if closed, or reuses the existing window.
2. Select text in the main transcript or side chat.
3. Choose yellow, green, cyan, pink, or purple.
4. Hover highlighted text and click the trash button to remove it, or the pencil button to add a note (`Ctrl+Enter` saves, `Esc` cancels). Highlights with notes show a dot on the pencil; hover it to read the note.

Selecting an existing highlight also lets you recolor or delete it. The palette prefers a position below the selection and avoids Codex's native selection action menu.

`Ctrl+Shift+H` also toggles the current selection.

Open the tray icon and choose **Manage highlight data** to search records and notes, edit a note, delete selected rows, clear all data, export Markdown, or import/export JSON backups. Double-click a row (or choose **定位原文**) to scroll Codex to that highlight. This works for the conversation currently open in Codex: Codex does not expose a stable conversation address to the page, so open the conversation first.

The tray icon is yellow while highlighting is active and grey otherwise. If Codex keeps running without a highlighting connection for a minute (for example, it was opened from the original Codex icon), the tray shows one notification explaining how to reopen it with highlighting.

The installer also creates a current-user startup shortcut. It starts only the tray watcher at sign-in and waits quietly while Codex is closed. It reconnects automatically when Codex still has the highlighter's loopback debugging port; otherwise it waits for an explicit tray action.

The installer starts the tray watcher independently through Windows. Background watching never closes or relaunches Codex. An existing window started from the original Codex icon may lack the debugging port: close it normally when convenient and use **Codex（带高亮）** next time. For immediate connection you can choose **Connect or restart Codex (confirmation required)** in the tray menu; if Codex fails to exit gracefully the operation is canceled, never force-killed.

## How it works

Active highlights use a rolling limit: when a new selection brings the total to 2,000, the oldest 1,000 (by creation time) are backed up and removed. If already at 2,000, the next addition leaves 1,001 active records. The native monitor writes the backup directly to disk before committing the smaller active list; allow one monitoring cycle (normally about 15 seconds). No extra backup copy is placed in page storage. Closing the window before completion leaves old records intact; select again afterwards. Recoloring or opening the app does not prune. Automatic backups remain in `%LOCALAPPDATA%\CodexHighlighter\backups\auto-prune` and are not scanned while highlighting. Backup files accumulate until you choose to remove them.

The helper launches Codex with a Chrome DevTools Protocol endpoint bound to `127.0.0.1`, then injects the highlighting runtime into the real Chromium renderer. Highlights use the CSS Highlights API, so the tool does not wrap or rewrite React-managed transcript nodes.

This endpoint must be enabled at process startup. The combined shortcut supplies it on the first launch; the helper cannot retrofit it to an already-running ordinary window. Original Codex shortcuts and taskbar pins are left intact.

Anchors include the exact quote, nearby text, position, message fingerprint, and page context. A mutation observer re-anchors highlights after virtualized or React-rendered content changes.

Local highlight data is stored at:

```text
%LOCALAPPDATA%\CodexHighlighter\highlights.json
```

## Build

The native tray helper builds with the .NET Framework C# compiler included with Windows:

```powershell
.\build.ps1
```

Output:

```text
dist\CodexHighlighter.exe
```

## Tests

The test suite checks JavaScript syntax, embedded resources, data validation, Codex discovery, loopback ports, and real Chromium behavior for main/side transcript selection, five colors, native-menu avoidance, re-anchoring, adjacent selections, recoloring, and hover deletion.

```powershell
npm ci
.\tests\run-tests.ps1
```

The browser tests need Node.js, the Playwright version pinned in `package.json`, and Chrome or Edge. The native integration self-test expects Codex to be installed and running; pass `-SkipCodexCheck` (or run `npm test`) to skip it. Tests use a temporary data directory and never touch your saved highlights or log. GitHub Actions runs the same suite in Windows PowerShell 5.1 on every push to `main` and on pull requests.

## Security

While the helper is running, another process under the same Windows account may be able to access the local debugging endpoint. Do not use it on an untrusted shared account. See [SECURITY.md](SECURITY.md).

See the [compatibility matrix](docs/COMPATIBILITY.md) for verified Codex, Chromium, and Windows versions.

## Uninstall

Exit the yellow tray icon, delete the project or installed executable, and optionally delete `%LOCALAPPDATA%\CodexHighlighter` to remove saved highlights. The tool creates no startup task or registry installation entry.

## License

[MIT](LICENSE). See [third-party notices](licenses/THIRD_PARTY_NOTICES.md) for the CodeFace and Hypothesis projects that informed the implementation.
