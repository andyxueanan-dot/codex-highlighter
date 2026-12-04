# Contributing to Codex Highlighter

Thanks for helping! Bug reports, ideas and pull requests are all welcome. 中文的 issue 和 PR 也完全可以。

## Reporting a bug

Open a [bug report](https://github.com/andyxueanan-dot/codex-highlighter/issues/new?template=bug_report.yml) and include:

- Your Windows version and Codex version.
- The Codex Highlighter version: right-click `%LOCALAPPDATA%\CodexHighlighter\app\CodexHighlighter.exe`, choose **Properties**, then **Details**.
- What you did, what you expected, and what happened.
- The last lines of `%LOCALAPPDATA%\CodexHighlighter\CodexHighlighter.log`.

Please do not attach `highlights.json` or screenshots of private conversations. Report security problems privately as described in [SECURITY.md](SECURITY.md).

## Suggesting a feature

Open a [feature request](https://github.com/andyxueanan-dot/codex-highlighter/issues/new?template=feature_request.yml) that describes the problem you want solved. The project stays focused on highlighting and notes in the Codex transcript, so features such as translation, AI prompts or system-wide overlays are out of scope.

## Changing the code

You need Windows 10 or 11, Node.js, and Chrome or Edge. The C# helper builds with the compiler that ships with Windows, so no .NET SDK is required.

```powershell
npm ci
.\build.ps1
.\tests\run-tests.ps1 -SkipCodexCheck
```

Read [docs/INTERNALS.md](docs/INTERNALS.md) before changing process handling, anchoring or storage. In short:

- Keep the change small and focused, and add or update a test for it.
- Never add a path that closes or restarts a Codex window the user is already using without an explicit confirmation. `tests/test-host-safety.ps1` enforces this.
- Keep line endings as they are: CRLF for C# and PowerShell, LF for JavaScript. Save PowerShell scripts that contain Chinese text as UTF-8 with BOM.
- Update `CHANGELOG.md` for user-visible changes. Keep the README focused on users; technical notes go in `docs/INTERNALS.md`.

GitHub Actions runs the full suite on every pull request.

## License

By contributing, you agree that your contributions are licensed under the [MIT License](LICENSE).
