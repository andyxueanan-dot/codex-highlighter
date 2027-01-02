# Codex Highlighter

English | [简体中文](README.zh-CN.md)

<p align="center">
  <img src="assets/hero.png" alt="Codex Highlighter — persistent five-color highlights for desktop transcripts" width="100%">
</p>

<p align="center"><strong>A highlighter pen for your Codex conversations.</strong><br>
Mark what matters, add a note, and find it again later.</p>

<p align="center">
  <a href="https://github.com/andyxueanan-dot/codex-highlighter/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/andyxueanan-dot/codex-highlighter?color=ffca28&label=release"></a>
  <a href="https://github.com/andyxueanan-dot/codex-highlighter/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/andyxueanan-dot/codex-highlighter/total?color=0078D4"></a>
  <a href="https://github.com/andyxueanan-dot/codex-highlighter/actions/workflows/tests.yml"><img alt="Tests" src="https://img.shields.io/github/actions/workflow/status/andyxueanan-dot/codex-highlighter/tests.yml?branch=main&label=tests"></a>
  <img alt="Windows" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows">
  <img alt="License" src="https://img.shields.io/badge/license-MIT-2ea44f">
</p>

Long Codex threads bury the one command, the key decision, or the explanation you wanted to keep. Select the text, pick a color, and it stays highlighted: after scrolling, after restarting the app, tomorrow.

<p align="center">
  <img src="assets/demo-palette.png" alt="Five-color palette working in a main transcript and side chat" width="100%">
</p>

## What you get

- **Five colors.** Yellow, green, cyan, pink and purple, so you can sort ideas, todos and warnings at a glance.
- **Highlights that stay.** They come back after scrolling, app restarts and Codex updates.
- **Notes.** Click the pencil on a highlight to write why it matters.
- **Jump back.** Double-click a saved highlight to scroll Codex right to it.
- **Markdown export.** Turn your highlights and notes into a study sheet or meeting summary.
- **Works everywhere in the transcript.** Main chat, side chats, code blocks, tables and math formulas.
- **Nothing to change in your habits.** Open Codex the way you always do.
- **Private.** Everything stays on your computer. No account, no server.

<details>
  <summary><strong>See hover-to-delete</strong></summary>
  <br>
  <img src="assets/demo-hover-delete.png" alt="A delete button appearing above highlighted text on hover" width="100%">
</details>

> Screenshots come from a demo page, not real conversations.

## Install in a minute

You need Windows 10 or 11 and the Codex desktop app.

1. Download `codex-highlighter-vX.Y.Z-windows-x64.zip` from the [latest release](https://github.com/andyxueanan-dot/codex-highlighter/releases/latest) and extract it.
2. Right-click `install.ps1` and choose **Run with PowerShell**. No administrator rights needed.
3. Quit Codex completely, then open it as usual. A yellow marker icon in the system tray means highlighting is on.

Your highlights are kept when you install a newer version.

## How to use it

| To do this | Do this |
| --- | --- |
| Highlight | Select text, then pick a color (or press `Ctrl+Shift+H`) |
| Recolor or remove | Select the highlight again and pick another color or the trash can |
| Quick delete | Hover the highlight and click the trash can |
| Add a note | Hover the highlight and click the pencil (`Ctrl+Enter` saves) |
| Find, export, back up | Right-click the tray icon and choose **Manage highlights** |

## Questions

**The tray icon is grey.** Highlighting is not on for the current Codex window, usually because Codex was already open before the highlighter started. Quit Codex completely and open it again.

**Codex closes and reopens when I open it.** That happens once, right after launch, when the highlighter turns highlighting on. Your conversations are not affected. If you prefer not to, untick **Enable highlights however Codex is opened** in the tray menu and use **Codex (with highlights)** in the Start menu instead.

**Jump back does nothing.** Open the conversation the highlight belongs to first. Codex doesn't let the page know which conversation is which, so the jump works within the conversation on screen.

**Does it modify Codex?** No. It does not change Codex's files, sign-in or settings, and Codex keeps working if you quit the highlighter.

**Is it safe?** While it runs, Codex accepts local connections from this computer only. Avoid using it on a shared Windows account you don't trust. See [SECURITY.md](SECURITY.md).

## Uninstall

Run `uninstall.ps1` from `%LOCALAPPDATA%\CodexHighlighter`. Your highlights stay unless you add `-PurgeData`.

## Help wanted

- **macOS.** Codex Highlighter is Windows-only today. If you use Codex on a Mac, a 2-minute check in [#1](https://github.com/andyxueanan-dot/codex-highlighter/issues/1) decides whether a Mac version can work.
- **Bug reports and ideas.** Open an [issue](https://github.com/andyxueanan-dot/codex-highlighter/issues/new/choose); include your Codex version if something broke after an update.

If Codex Highlighter saves you a scroll, a ⭐ helps other Codex users find it.

## For developers

Build with `.\build.ps1`, test with `npm ci` and `.\tests\run-tests.ps1`. How it works, design decisions and safety rules are in [docs/INTERNALS.md](docs/INTERNALS.md); tested versions are in the [compatibility matrix](docs/COMPATIBILITY.md).

## License

[MIT](LICENSE). An unofficial community project, not affiliated with or endorsed by OpenAI; Codex, ChatGPT and OpenAI are trademarks of their owners. Codex updates can occasionally break compatibility until the highlighter is updated. Ideas from [CodeFace](https://github.com/sundy-li/CodeFace) (MIT) and the [Hypothesis client](https://github.com/hypothesis/client) (BSD-2-Clause) informed the implementation; see [third-party notices](licenses/THIRD_PARTY_NOTICES.md).
