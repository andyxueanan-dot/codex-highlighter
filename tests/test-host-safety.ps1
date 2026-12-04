$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$projectRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$source = Get-Content -LiteralPath (Join-Path $projectRoot 'src\CodexHighlighter.cs') -Raw -Encoding UTF8

function Get-Body([string]$Pattern, [string]$What) {
    $match = [regex]::Match($source, $Pattern)
    if (-not $match.Success) { throw "Could not locate $What" }
    return $match.Groups['body'].Value
}

$body = Get-Body 'private void HandleMonitorFailure\(Exception exception\)(?<body>[\s\S]*?)\r?\n\s*internal void ForceReinject\(' 'HandleMonitorFailure'
if ($body -match 'CodexProcessManager\.(Close|ForceClose|Launch|TerminateFreshLaunch)' -or
    $body -match 'Process\.(Kill|CloseMainWindow)') {
    throw 'Background monitor failure handling can still close or relaunch Codex'
}
if ($body -notmatch '不会自动重启正在使用的 Codex') {
    throw 'Background monitor failure status does not explain the non-destructive policy'
}

$interactive = Get-Body 'private void EnsureConnectedCore\(bool interactive\)(?<body>[\s\S]*?)\r?\n\s*internal void StartWatching\(' 'EnsureConnectedCore'
if ($interactive -notmatch 'MessageBox\.Show' -or
    $interactive -notmatch 'CodexProcessManager\.Close' -or
    $interactive -notmatch 'CodexProcessManager\.Launch') {
    throw 'The explicit confirmed reconnect path could not be verified'
}
# Force close needs a second, separate confirmation after a polite close failed.
$forceIndex = $interactive.IndexOf('CodexProcessManager.ForceClose')
$closeIndex = $interactive.IndexOf('CodexProcessManager.Close')
$warningIndex = $interactive.IndexOf('MessageBoxIcon.Warning')
if ($forceIndex -lt 0 -or $closeIndex -lt 0 -or $warningIndex -lt $closeIndex -or $warningIndex -gt $forceIndex -or
    $interactive -notmatch 'force != DialogResult\.Yes') {
    throw 'Force close is not guarded by its own confirmation after a failed close'
}
if ([regex]::Matches($source, 'CodexProcessManager\.Close').Count -ne 1 -or
    [regex]::Matches($source, 'CodexProcessManager\.Launch').Count -ne 3 -or
    [regex]::Matches($source, 'CodexProcessManager\.TerminateFreshLaunch').Count -ne 1 -or
    [regex]::Matches($source, 'CodexProcessManager\.ForceClose').Count -ne 1) {
    throw 'Unexpected process restart or launch paths'
}

# The only unattended restart: a Codex instance that was opened seconds ago
# without the debugging port, guarded by the opt-out switch and a cooldown.
$fresh = Get-Body 'private bool RestartFreshUnportedLaunch\(string executable\)(?<body>[\s\S]*?)\r?\n\s*private void ProcessWatchTick\(' 'RestartFreshUnportedLaunch'
foreach ($required in @('CodexAutoRestart\.Enabled', 'ChooseRestartCandidate', 'CooldownElapsed',
        'CodexProcessManager\.TerminateFreshLaunch', 'CodexProcessManager\.Launch')) {
    if ($fresh -notmatch $required) { throw "Fresh-launch restart is missing guard: $required" }
}
if ($fresh -match 'CodexProcessManager\.(Close|ForceClose)|MessageBox') {
    throw 'Fresh-launch restart must not touch an established Codex window'
}

$monitorBody = Get-Body 'private void MonitorTick\(object state\)(?<body>[\s\S]*?)internal static bool IsMainRendererTarget' 'MonitorTick'
if ($monitorBody -match 'CodexProcessManager\.(Close|ForceClose|Launch|TerminateFreshLaunch)|EnsureConnected|OpenCodex') {
    throw 'Background watcher may only use the guarded fresh-launch path'
}

$processManager = Get-Body 'internal static class CodexProcessManager(?<body>[\s\S]*?)internal sealed class CodexRootInfo' 'CodexProcessManager'
$terminate = [regex]::Match($processManager,
    'internal static bool TerminateFreshLaunch\(string executable, CodexRootInfo candidate\)(?<body>[\s\S]*?)\r?\n\s*internal static void Launch\(')
if (-not $terminate.Success) { throw 'Could not locate TerminateFreshLaunch' }
foreach ($required in @('CodexAutoRestart\.IsFresh', 'CodexAutoRestart\.HasDebugPortArgument', 'CreatedUtc')) {
    if ($terminate.Groups['body'].Value -notmatch $required) {
        throw "TerminateFreshLaunch does not re-verify: $required"
    }
}
$forceClose = [regex]::Match($processManager,
    'internal static bool ForceClose\(string executable\)(?<body>[\s\S]*?)\r?\n\s*private static List<ProcessRecord> CodexProcesses\(')
if (-not $forceClose.Success) { throw 'Could not locate ForceClose' }
if ($processManager.Replace($terminate.Value, '').Replace($forceClose.Value, '') -match '\.Kill\(') {
    throw 'Codex may only be ended as a just-opened instance or after confirmed force close'
}

Write-Output 'PASS host-background-recovery-is-non-destructive'
