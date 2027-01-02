# Changelog

## 1.6.0 - 2027-01-02

- Add an English interface. The tray menu, notifications, data manager, Markdown export, in-page palette, note editor and outline now show in English unless Windows is set to Chinese, where everything stays in Chinese as before. The Start menu launch shortcut follows the same language: `Codex (with highlights)` or `Codex（带高亮）`. Set `CODEX_HIGHLIGHTER_LANG=zh` or `en` to override.

## 1.5.0 - 2026-12-30

- Add an outline of this conversation's highlights: a small list button on the right edge of Codex shows how many highlights are on the page; open it to see them in reading order with their notes, filter by color, and click one to scroll to it. The button hides when the page has no highlights, and Esc closes the panel.
- Add **觉得好用？去项目主页点个标星** to the tray menu. It opens the project page in the default browser and does nothing else.

## 1.4.1 - 2026-12-04

- Fix **连接或重启 Codex（需确认）** doing nothing useful when Codex hides to the notification area instead of quitting: it now asks every visible Codex window to close, and if Codex is still running it asks a second, separate confirmation before ending Codex and reopening it with highlighting. Declining leaves Codex running.
- Find Codex processes through WMI for closing instead of relying on a main-window handle, which is empty while Codex sits in the notification area.

## 1.4.0 - 2026-12-04

- Open Codex from any entry point (its own Start menu item, taskbar pin or desktop icon) and highlighting turns on: when the tray app sees a Codex instance that started within the last 20 seconds without the debugging port, it ends that fresh instance once and reopens it with the port. Windows already in use are never touched, a two-minute cooldown prevents loops, and a tray switch turns the behavior off.
- Notice new Codex processes within about a second instead of waiting for the next monitor pass.
- Stop creating the desktop "Codex（带高亮）" shortcut by default and remove the one created by earlier versions; pass `-DesktopShortcut` to keep it. The Start menu entry remains.
- Rewrite both READMEs for people using the tool and move technical details to `docs/INTERNALS.md`.
- Extend the process-safety checks and add unit tests for the fresh-launch rules.

## 1.3.0 - 2026-12-04

- Add notes to highlights: a pencil button in the hover bar opens an inline editor (Ctrl+Enter saves, Esc cancels), and the data manager can edit notes too. Notes are capped at 2,000 characters, included in search, and kept through JSON import/export.
- Isolate the inline note editor from page keyboard shortcuts so typing never reaches Codex's own handlers.
- Add "定位原文" (Locate) to the data manager: double-click a record to scroll the current Codex conversation to it and flash it briefly.
- Export all or selected highlights, with notes, as Markdown grouped by day.
- Show a grey tray icon whenever highlighting is not active, and one notification when Codex runs for a minute without a highlighting connection.
- Log one stack trace per connection outage, then single-line summaries at 10, 100 and hourly, plus a reconnect line, so long outages no longer flood the log.
- Let tests use a temporary data directory through `CODEX_HIGHLIGHTER_HOME`; the suite no longer writes to the user's real log.
- Fix installation on non-Chinese Windows: shortcuts with Chinese names are saved under an ASCII name and then renamed, because `WScript.Shell` turns them into `???` on other code pages.
- Add `package.json` with a pinned Playwright dev dependency and a GitHub Actions workflow that runs the full suite in Windows PowerShell 5.1.

## 1.2.13 - 2026-09-28

- Cache unchanged text-scope records and invalidate affected owners after text, structure, or identity changes.
- Split re-anchoring into cooperative posted-task slices; commit only complete, current passes. Avoid background-window timer clamping and indefinitely postponed paints during continuous updates.
- Remove selection queries from pointer-move callbacks and cache hover geometry with scroll, resize, mutation, and repaint invalidation.
- Expose CPU, wall-time, slice, and cache diagnostics. Add regressions for 1,374 records, 900 scopes, stale-cache removal, continuous updates, pointer storms, cleanup, and throttled timers.
- Preserve saved anchors, source-matching rules, retention backups, and running Codex processes.

## 1.2.12 - 2026-09-27

- Focus the existing app before probing debugging endpoints; a missing connection no longer delays showing the window.
- Use the clicked shortcut process's foreground permission and enumerate visible app windows instead of relying on a cached main-window handle.
- Activate Store installations through their registered Windows app identity; preserve the existing profile and retain direct launch for unpackaged installations.
- Report explicit launch failures and unconfirmed startup after 45 seconds instead of treating an accepted launch request as successful highlighting.
- Keep normal opens and background recovery non-destructive: no forced exit, profile replacement, or automatic restart.

## 1.2.11 - 2026-09-26

- Fix selections whose endpoints are elements, including selecting an entire inline mathematical symbol.
- Normalize hidden KaTeX MathML endpoints individually, supporting selections that mix prose and inline math.
- Store new math-containing anchors using visible text offsets, with a versioned text model that preserves legacy raw-text offsets.
- Require matching source identity for new math anchors so repeated letters do not inherit another formula's highlight.
- Add browser regressions for single letters, script letters, subscripts, mixed text, rerendering, recolor/delete and legacy compatibility.

## 1.2.10 - 2026-09-11

- Fix retention blocked by page-storage quota: queue the requested selection in memory, write the removed batch to disk via the native host, and only then commit the smaller active list.
- Cancel stale retention commits after intervening edits. Interrupted requests leave old records intact; legacy pending backups are drained without deleting twice.
- Transfer active documents and backups in bounded 32,768-character chunks with immutable export snapshots and surrogate-safe boundaries, avoiding the 4 MiB WebSocket message limit.
- Keep existing backups and all Codex processes intact during the update.

## 1.2.9 - 2026-09-09

- When adding a highlight reaches the 2,000-record limit, archive and remove the oldest 1,000 records by creation time before saving the new selection.
- Loading, importing, recoloring and manual deletion do not trigger automatic retention. Already-full stores roll over on the next successful new selection.
- Save the removed records in browser storage before changing active data; the native monitor copies the batch to `backups/auto-prune` and acknowledges it only after writing the JSON file.
- Preserve the previous batch until acknowledged. Storage failures cancel pruning instead of discarding records.
- Add retention boundary, oldest-first, reload, backup failure, disk retry and recolor regressions.

## 1.2.8 - 2026-09-05

- Add a custom dark highlighter icon, with 16–256 px frames for desktop and high-DPI Windows shortcuts.
- Add a combined desktop/Start menu shortcut, `Codex（带高亮）`, that launches Codex with highlighting enabled from the first start.
- Reuse the existing tray monitor via a session-local launch signal. Repeated opens no longer display an “already running” dialog.
- Normal opens reuse an existing Codex window, even if it has no debugging port. They never restart it; startup watching remains passive.
- Detect already-starting processes before they have a main window and rediscover changed debugging ports without restarting.
- Resolve the installed Codex path at launch time so the shortcut survives Store updates.
- Cancel even a user-confirmed reconnect if Codex does not exit gracefully; remove the forced process termination fallback.
- Wait for the old highlighter process to finish exiting before overwriting the executable during an update.
- Add launcher behavior, endpoint identity, windowless process and shortcut lifecycle regression checks.

## 1.2.7 - 2026-09-01

- Show recolor/delete controls only when the current DOM selection actually intersects a visible, resolved highlight Range.
- Ignore unresolved, disconnected, or stale anchors when deciding whether a selection is already highlighted.
- Allow a new highlight to be added when old metadata overlaps the same offsets but has no visible range.
- Replace metadata-only overlap guesses with strict live DOM range intersection.
- Strengthen regression coverage for connected re-anchoring, adjacent selections, and unresolved stale-anchor collisions.

## 1.2.6 - 2026-09-01

- Add persistent highlighting for KaTeX display and inline formulas.
- Anchor formula selections to the visible `.katex-html` layer instead of hidden MathML and TeX annotation copies.
- Give formulas stable response/message identities with formula indexes and TeX fingerprints.
- Keep partial visible-formula selections precise while normalizing accidental hidden-MathML selections to the visible formula.
- Support CSS grid/div tables through Codex's stable response annotation identity when native table semantics are absent.
- Add regression coverage for multi-node formulas, visible-layer CSS ranges, and full KaTeX DOM replacement.

## 1.2.5 - 2026-08-29

- Remove every background path that could close or relaunch Codex after a CDP timeout or disconnect.
- Keep retrying non-destructively when the debugging endpoint is temporarily unavailable.
- Require an explicit tray-menu action and confirmation before any reconnect that restarts Codex.
- Yield immediately to Codex's native Add to conversation, Ask in side chat, and More actions instead of recapturing their text selection.
- Add regressions for native side-chat actions and non-destructive host failure handling.

## 1.2.4 - 2026-08-29

- Launch the installed tray monitor through the Windows process service, with a desktop-shell fallback, so it is not tied to the terminal or Codex process tree that ran the installer.
- Keep the monitor alive when switching Codex accounts restarts the Codex process group.
- Add explicit application-start and normal-exit log entries for lifecycle diagnostics.
- Preserve the existing automatic CDP recovery and all local highlight data during account changes.

## 1.2.3 - 2026-08-28

- Add highlighting support for native HTML tables and ARIA table/grid structures.
- Recognize table, row, cell, gridcell, columnheader, and rowheader semantics.
- Use the selected cell as the anchor, then promote to row or table for wider selections.
- Allow table text inside clickable cards while keeping actual buttons and composers excluded.
- Add table number, row number, and cell number to persistent identities so repeated values restore to the original cell.
- Add regression coverage for headers, ordinary cells, multi-span cell content, repeated values, ARIA grids, copy buttons, and full table DOM replacement.

## 1.2.2 - 2026-08-28

- Allow selections inside Codex plain-text and code cards even when their outer card is clickable.
- Treat `pre`, `code`, `samp`, `kbd`, and `tt` as literal-text regions.
- Prefer the enclosing `pre` block as the persistent anchor for literal text and syntax-highlighted code.
- Support selections spanning multiple syntax-highlighted `span` nodes.
- Keep real buttons, text inputs, content-editable composers, and menu controls excluded.
- Add persistence regression coverage for plain text and multi-span code inside `role=button` cards.

## 1.2.1 - 2026-08-28

- Show the color palette immediately before checking whether the selection overlaps an existing highlight.
- Move delete/recolor detection to the next animation frame.
- Replace per-highlight full-document Range offset scans with one selection anchor and metadata comparisons.
- Remove the emergency synchronous full re-anchor pass from text selection.
- Reposition around Codex's native selection menu asynchronously after the palette is visible.
- Add palette latency diagnostics.
- Add a regression with 120 stale resolved ranges that requires palette display under 100 ms and forbids a synchronous re-anchor pass.

## 1.2.0 - 2026-08-28

- Reduce healthy CDP monitoring from every 1.8 seconds to every 15 seconds.
- Use fast 5-second checks only while disconnected or waiting for Codex.
- Collapse version, revision, timestamp, and count checks into one lightweight renderer call.
- Import or export JSON only when the revision changed; unchanged data is no longer transferred.
- Inject only the main Codex renderer and skip the avatar overlay window.
- Cache renderer targets and inject only when a target is new or its runtime version changed.
- Observe transcript surfaces instead of the entire document.
- Debounce streaming DOM mutations for one second and schedule re-anchoring during browser idle time.
- Build scope hash and semantic-identity indexes before matching anchors.
- Limit expensive fallback matching to the initial load and anchors previously resolved on screen.
- Remove synchronous full re-anchoring from ordinary text selection.
- Throttle hover hit-testing to once every 80 ms.
- Add renderer diagnostics and a 600-anchor / 25-mutation performance regression test.

## 1.1.2 - 2026-08-27

- Start the tray host automatically for the current Windows user after installation.
- Add a silent `--startup` watch mode that waits when Codex is closed instead of launching it at sign-in.
- Automatically recover highlighting when Codex is later opened or restarted without the CDP flags.
- Require three consecutive endpoint failures before recovery to avoid reacting to brief renderer stalls.
- Back off after failed recovery and collapse repeated timeout logging.
- Remove both Start menu and startup shortcuts during uninstall.
- Add installer regression coverage for shortcut creation, startup arguments, cleanup, and data preservation.

## 1.1.1 - 2026-08-27

- Prevent short highlights such as “four” or “四个” from migrating to later duplicate words.
- Require the original scope fingerprint or reliable surrounding context before re-anchoring.
- Normalize layout whitespace so genuine React re-renders still restore the original highlight.
- Exclude text boxes, content-editable regions, Lexical editors, and other composer surfaces from highlight restoration.
- Add regression coverage for duplicate short words, removed source nodes, restored source nodes, and editable composers.

## 1.1.0 - 2026-08-25

- Support text selection in Codex side-chat and secondary transcript panels.
- Add yellow, green, cyan, pink, and purple highlight colors.
- Move the palette away from Codex's native selection action menu.
- Show a direct delete button when hovering highlighted text.
- Allow selecting an existing highlight to recolor or delete it.
- Add a native tray data manager with search, delete, clear, import, and export.
- Add current-user install and uninstall scripts with data-preserving defaults.
- Add reproducible release packaging and SHA-256 checksum generation.
- Add a verified compatibility matrix and bounded 2 MiB log rotation.
- Reduce the palette and hover controls for high-DPI displays.
- Expand browser regression coverage for multiple transcript surfaces and menu collision.

## 1.0.1 - 2026-08-25

- Add persistent yellow highlighting for Codex transcript text.
- Add selection toolbar and `Ctrl+Shift+H` toggle.
- Restore highlights after renderer updates and app restarts.
- Persist text quote, context, and position anchors locally.
- Support Codex layouts containing multiple `main` regions.
- Use a loopback-only CDP connection and a native RFC 6455 client.
- Cleanly remove injected UI when the tray helper exits.
