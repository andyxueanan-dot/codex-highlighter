$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$projectRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$testRoot = Join-Path $env:TEMP ('CodexHighlighter-install-test-' + [Guid]::NewGuid().ToString('N'))
$resolvedTestRoot = [IO.Path]::GetFullPath($testRoot)
$resolvedTemp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not ($resolvedTestRoot.TrimEnd('\') + '\').StartsWith(
    $resolvedTemp,
    [StringComparison]::OrdinalIgnoreCase)) {
    throw "Test root escaped TEMP: $resolvedTestRoot"
}

$previousLanguage = $env:CODEX_HIGHLIGHTER_LANG
$englishLaunchName = 'Codex (with highlights).lnk'
$chineseLaunchName = 'Codex（带高亮）.lnk'
try {
    # Install in English first; the update step below switches to Chinese.
    $env:CODEX_HIGHLIGHTER_LANG = 'en'
    $installerSource = Get-Content -LiteralPath (Join-Path $projectRoot 'install.ps1') -Raw
    if ($installerSource -notmatch 'Invoke-CimMethod\s+-ClassName\s+Win32_Process' -or
        $installerSource -notmatch '\.ShellExecute\(' -or
        $installerSource -match 'Start-Process\s+-FilePath\s+\$targetExecutable') {
        throw 'Installer does not launch the tray monitor independently with a shell fallback'
    }

    New-Item -ItemType Directory -Path $resolvedTestRoot -Force | Out-Null
    $dataPath = Join-Path $resolvedTestRoot 'highlights.json'
    $testPrograms = Join-Path $resolvedTestRoot 'test-programs'
    $testStartup = Join-Path $resolvedTestRoot 'test-startup'
    $testDesktop = Join-Path $resolvedTestRoot 'test-desktop'
    $sentinel = '{"test":"preserve-me"}'
    [IO.File]::WriteAllText($dataPath, $sentinel, [Text.UTF8Encoding]::new($false))

    & (Join-Path $projectRoot 'install.ps1') `
        -InstallRoot $resolvedTestRoot -NoStart `
        -ProgramsDirectory $testPrograms -StartupDirectory $testStartup -DesktopDirectory $testDesktop

    $installedExecutable = Join-Path $resolvedTestRoot 'app\CodexHighlighter.exe'
    if (-not (Test-Path -LiteralPath $installedExecutable)) {
        throw 'Installer did not copy CodexHighlighter.exe'
    }
    if ((Get-Content -LiteralPath $dataPath -Raw) -ne $sentinel) {
        throw 'Installer modified existing highlight data'
    }
    if (-not (Test-Path -LiteralPath (Join-Path $resolvedTestRoot 'uninstall.ps1'))) {
        throw 'Installer did not copy uninstall.ps1'
    }
    if (-not (Test-Path -LiteralPath (Join-Path $testPrograms 'Codex Highlighter.lnk'))) {
        throw 'Installer did not create the Start menu shortcut'
    }
    $startupShortcut = Join-Path $testStartup 'Codex Highlighter.lnk'
    if (-not (Test-Path -LiteralPath $startupShortcut)) {
        throw 'Installer did not create the startup shortcut'
    }
    $shortcutShell = New-Object -ComObject WScript.Shell
    # WScript.Shell cannot open non-ANSI file names on every code page; read a
    # copy saved under an ASCII name instead.
    function Read-TestShortcut([string]$Path) {
        if (-not (Test-Path -LiteralPath $Path)) { throw "Shortcut was not created: $Path" }
        $copy = Join-Path $resolvedTestRoot ('read-' + [Guid]::NewGuid().ToString('N') + '.lnk')
        Copy-Item -LiteralPath $Path -Destination $copy
        try { return $shortcutShell.CreateShortcut($copy) }
        finally { Remove-Item -LiteralPath $copy -Force }
    }
    $startupLink = Read-TestShortcut $startupShortcut
    if ($startupLink.Arguments -ne '--startup') {
        throw 'Startup shortcut does not use background watch mode'
    }
    $desktopLaunch = Join-Path $testDesktop $englishLaunchName
    if (Test-Path -LiteralPath $desktopLaunch) {
        throw 'Installer created the desktop shortcut without -DesktopShortcut'
    }
    & (Join-Path $projectRoot 'install.ps1') `
        -InstallRoot $resolvedTestRoot -NoStart -DesktopShortcut `
        -ProgramsDirectory $testPrograms -StartupDirectory $testStartup -DesktopDirectory $testDesktop
    foreach ($directory in @($testPrograms, $testDesktop)) {
        $link = Read-TestShortcut (Join-Path $directory $englishLaunchName)
        if ($link.Arguments -ne '--open-codex' -or $link.TargetPath -ne $installedExecutable) {
            throw 'Combined launch shortcut must target the helper, not a version-specific Codex path'
        }
    }

    & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /target:winexe `
        "/out:$installedExecutable" (Join-Path $projectRoot 'tests\InstallerHold.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Could not build running-installer fixture' }
    $lockedFixture = Start-Process -FilePath $installedExecutable -WindowStyle Hidden -PassThru
    $env:CODEX_HIGHLIGHTER_LANG = 'zh'
    & (Join-Path $projectRoot 'install.ps1') `
        -InstallRoot $resolvedTestRoot -NoStart `
        -ProgramsDirectory $testPrograms -StartupDirectory $testStartup -DesktopDirectory $testDesktop
    if (-not $lockedFixture.WaitForExit(5000)) { throw 'Old app survived update' }
    if (Test-Path -LiteralPath $desktopLaunch) {
        throw 'Update without -DesktopShortcut did not remove the old desktop shortcut'
    }
    if (-not (Test-Path -LiteralPath (Join-Path $testPrograms $chineseLaunchName))) {
        throw 'Chinese install did not create the Chinese launch shortcut'
    }
    if (Test-Path -LiteralPath (Join-Path $testPrograms $englishLaunchName)) {
        throw 'Switching language left the English launch shortcut behind'
    }
    New-Item -ItemType File -Path $desktopLaunch -Force | Out-Null
    if ((Get-FileHash $installedExecutable).Hash -ne (Get-FileHash (Join-Path $projectRoot 'dist\CodexHighlighter.exe')).Hash) {
        throw 'Updated executable does not match the new build'
    }
    if ((Get-Content -LiteralPath $dataPath -Raw) -ne $sentinel) {
        throw 'Update modified existing highlight data'
    }

    & (Join-Path $projectRoot 'uninstall.ps1') `
        -InstallRoot $resolvedTestRoot `
        -ProgramsDirectory $testPrograms -StartupDirectory $testStartup -DesktopDirectory $testDesktop

    if (Test-Path -LiteralPath (Join-Path $resolvedTestRoot 'app')) {
        throw 'Default uninstall did not remove the app directory'
    }
    if (-not (Test-Path -LiteralPath $dataPath)) {
        throw 'Default uninstall removed highlight data'
    }
    if (Test-Path -LiteralPath (Join-Path $testPrograms 'Codex Highlighter.lnk')) {
        throw 'Uninstaller did not remove the Start menu shortcut'
    }
    if (Test-Path -LiteralPath $startupShortcut) {
        throw 'Uninstaller did not remove the startup shortcut'
    }
    foreach ($directory in @($testPrograms, $testDesktop)) {
        foreach ($name in @($englishLaunchName, $chineseLaunchName)) {
            if (Test-Path -LiteralPath (Join-Path $directory $name)) {
                throw 'Uninstaller did not remove the combined launch shortcut'
            }
        }
    }

    & (Join-Path $projectRoot 'uninstall.ps1') `
        -InstallRoot $resolvedTestRoot -NoShortcut -NoStartup -NoDesktopShortcut -PurgeData

    if (Test-Path -LiteralPath $resolvedTestRoot) {
        throw 'Purge uninstall did not remove the test root'
    }

    Write-Output 'PASS installer-update-preserve-uninstall-purge'
}
finally {
    $env:CODEX_HIGHLIGHTER_LANG = $previousLanguage
    if (Test-Path -LiteralPath $resolvedTestRoot) {
        Remove-Item -LiteralPath $resolvedTestRoot -Recurse -Force
    }
}
