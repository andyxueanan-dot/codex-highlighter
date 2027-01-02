param(
    [string]$InstallRoot = (Join-Path $env:LOCALAPPDATA 'CodexHighlighter'),
    [switch]$NoStart,
    [switch]$NoShortcut,
    [switch]$NoStartup,
    [switch]$DesktopShortcut,
    # Kept for older instructions; the desktop shortcut is now opt-in.
    [switch]$NoDesktopShortcut,
    [string]$ProgramsDirectory = [Environment]::GetFolderPath('Programs'),
    [string]$StartupDirectory = [Environment]::GetFolderPath('Startup'),
    [string]$DesktopDirectory = [Environment]::GetFolderPath('Desktop')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$sourceRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$resolvedInstallRoot = [IO.Path]::GetFullPath($InstallRoot)
$localAppDataRoot = [IO.Path]::GetFullPath($env:LOCALAPPDATA).TrimEnd('\') + '\'
if (-not ($resolvedInstallRoot.TrimEnd('\') + '\').StartsWith($localAppDataRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "InstallRoot must stay under LOCALAPPDATA: $localAppDataRoot"
}

$sourceCandidates = @(
    (Join-Path $sourceRoot 'CodexHighlighter.exe')
    (Join-Path $sourceRoot 'dist\CodexHighlighter.exe')
)
$sourceExecutable = $sourceCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $sourceExecutable) {
    $buildScript = Join-Path $sourceRoot 'build.ps1'
    if (-not (Test-Path -LiteralPath $buildScript)) {
        throw 'CodexHighlighter.exe and build.ps1 were not found.'
    }
    & $buildScript
    $sourceExecutable = Join-Path $sourceRoot 'dist\CodexHighlighter.exe'
}

$appDirectory = Join-Path $resolvedInstallRoot 'app'
$targetExecutable = Join-Path $appDirectory 'CodexHighlighter.exe'
$targetIcon = Join-Path $appDirectory 'codex-highlighter.ico'
New-Item -ItemType Directory -Path $appDirectory -Force | Out-Null

$running = @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue | Where-Object {
    $_.ExecutablePath -and
    [IO.Path]::GetFullPath($_.ExecutablePath).Equals($targetExecutable, [StringComparison]::OrdinalIgnoreCase)
})
foreach ($process in $running) {
    $stoppedProcess = Stop-Process -Id $process.ProcessId -Force -PassThru -ErrorAction SilentlyContinue
    if ($stoppedProcess) {
        try {
            if (-not $stoppedProcess.WaitForExit(5000)) {
                throw 'The old highlighter did not exit; update canceled.'
            }
        }
        finally { $stoppedProcess.Dispose() }
    }
}

Copy-Item -LiteralPath $sourceExecutable -Destination $targetExecutable -Force
Copy-Item -LiteralPath (Join-Path $sourceRoot 'assets\codex-highlighter.ico') -Destination $targetIcon -Force
Copy-Item -LiteralPath (Join-Path $sourceRoot 'uninstall.ps1') `
    -Destination (Join-Path $resolvedInstallRoot 'uninstall.ps1') -Force

foreach ($name in @('LICENSE', 'SECURITY.md')) {
    $source = Join-Path $sourceRoot $name
    if (Test-Path -LiteralPath $source) {
        Copy-Item -LiteralPath $source -Destination (Join-Path $resolvedInstallRoot $name) -Force
    }
}

# The launch shortcut follows the app's language: Chinese on Chinese Windows,
# English everywhere else. CODEX_HIGHLIGHTER_LANG=zh or en overrides it.
$chineseShortcutName = 'Codex（带高亮）.lnk'
$englishShortcutName = 'Codex (with highlights).lnk'
$uiLanguage = if ($env:CODEX_HIGHLIGHTER_LANG) { $env:CODEX_HIGHLIGHTER_LANG } else { (Get-UICulture).TwoLetterISOLanguageName }
$launchShortcutName = if ($uiLanguage.Trim().StartsWith('zh', [StringComparison]::OrdinalIgnoreCase)) {
    $chineseShortcutName
} else {
    $englishShortcutName
}
$otherShortcutName = if ($launchShortcutName -eq $chineseShortcutName) { $englishShortcutName } else { $chineseShortcutName }

function New-CodexHighlighterShortcut {
    param(
        [string]$Path,
        [string]$Arguments = ''
    )
    # WScript.Shell converts the file name to the ANSI code page, so a
    # Chinese name such as 'Codex（带高亮）.lnk' fails on English Windows.
    # Save under an ASCII name, then rename with Unicode-safe .NET APIs.
    $temporaryPath = Join-Path (Split-Path -Parent $Path) `
        ('codex-highlighter-' + [Guid]::NewGuid().ToString('N') + '.lnk')
    $shell = New-Object -ComObject WScript.Shell
    try {
        $shortcut = $shell.CreateShortcut($temporaryPath)
        $shortcut.TargetPath = $targetExecutable
        $shortcut.Arguments = $Arguments
        $shortcut.WorkingDirectory = $appDirectory
        $shortcut.Description = 'Persistent text highlighting for Codex Desktop'
        $shortcut.IconLocation = "$targetIcon,0"
        $shortcut.Save()
        Move-Item -LiteralPath $temporaryPath -Destination $Path -Force
    }
    finally {
        if (Test-Path -LiteralPath $temporaryPath) { Remove-Item -LiteralPath $temporaryPath -Force }
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)
    }
}

function Start-CodexHighlighterDetached {
    $commandLine = '"' + $targetExecutable + '"'
    try {
        $result = Invoke-CimMethod -ClassName Win32_Process -MethodName Create `
            -Arguments @{ CommandLine = $commandLine }
        if ($result.ReturnValue -eq 0 -and $result.ProcessId -gt 0) {
            return
        }
        Write-Warning "Windows process service returned $($result.ReturnValue); using shell fallback."
    }
    catch {
        Write-Warning "Windows process service was unavailable; using shell fallback: $($_.Exception.Message)"
    }

    $shell = New-Object -ComObject Shell.Application
    try {
        # Normal desktop installs are already outside the Codex process tree.
        # Keep a shell fallback for systems where local WMI process creation is unavailable.
        $shell.ShellExecute($targetExecutable, '', $appDirectory, 'open', 1)
    }
    finally {
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)
    }
}

if (-not $NoShortcut) {
    New-Item -ItemType Directory -Path $ProgramsDirectory -Force | Out-Null
    New-CodexHighlighterShortcut `
        -Path (Join-Path $ProgramsDirectory 'Codex Highlighter.lnk')
    New-CodexHighlighterShortcut `
        -Path (Join-Path $ProgramsDirectory $launchShortcutName) `
        -Arguments '--open-codex'
    $otherProgramsShortcut = Join-Path $ProgramsDirectory $otherShortcutName
    if (Test-Path -LiteralPath $otherProgramsShortcut) { Remove-Item -LiteralPath $otherProgramsShortcut -Force }
}

# The helper now enables highlighting when Codex is opened from its own icon,
# so the extra desktop icon is only created on request (and removed otherwise).
$desktopLaunchShortcut = Join-Path $DesktopDirectory $launchShortcutName
$otherDesktopShortcut = Join-Path $DesktopDirectory $otherShortcutName
if (Test-Path -LiteralPath $otherDesktopShortcut) { Remove-Item -LiteralPath $otherDesktopShortcut -Force }
if ($DesktopShortcut -and -not $NoDesktopShortcut) {
    New-Item -ItemType Directory -Path $DesktopDirectory -Force | Out-Null
    New-CodexHighlighterShortcut -Path $desktopLaunchShortcut -Arguments '--open-codex'
}
elseif (Test-Path -LiteralPath $desktopLaunchShortcut) {
    Remove-Item -LiteralPath $desktopLaunchShortcut -Force
}

if (-not $NoStartup) {
    New-Item -ItemType Directory -Path $StartupDirectory -Force | Out-Null
    New-CodexHighlighterShortcut `
        -Path (Join-Path $StartupDirectory 'Codex Highlighter.lnk') `
        -Arguments '--startup'
}

Write-Output "Installed Codex Highlighter to: $targetExecutable"
Write-Output "Saved highlights remain in: $(Join-Path $resolvedInstallRoot 'highlights.json')"
if (-not $NoStartup) { Write-Output 'Enabled current-user startup recovery.' }
Write-Output 'Open Codex as usual; highlighting turns on automatically.'
if ($DesktopShortcut -and -not $NoDesktopShortcut) { Write-Output "Launch shortcut: $desktopLaunchShortcut" }

if (-not $NoStart) {
    Start-CodexHighlighterDetached
}
