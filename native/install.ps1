<#
Installs Voxa (native) for the current user.
Run:  powershell -ExecutionPolicy Bypass -File native\install.ps1
Parameters (all optional, mainly for testing):
  -InstallDir   target folder, leaf must be VoxaNative (default %LOCALAPPDATA%\Programs\VoxaNative)
  -ShortcutDir  folder for the shortcuts; when set, only one "Voxa.lnk" goes there
                (default: Start menu Programs folder and the Desktop)
  -OldVoxaDir   folder of the Electron Voxa (default %LOCALAPPDATA%\Programs\voxa)
  -SkipOldVoxa  do not offer to remove the Electron Voxa
  -NoBuild      do not run dotnet build, use the existing Release output
  -NoStart      do not start Voxa.exe at the end
  -Force        allow an -InstallDir whose folder name is not VoxaNative
  -LeaveOldRunning  testing only: never stop the old Electron Voxa or its helpers
  -ListOnly     print what would be stopped, change nothing, then exit
#>
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\VoxaNative'),
    [string]$ShortcutDir,
    [string]$OldVoxaDir = (Join-Path $env:LOCALAPPDATA 'Programs\voxa'),
    [switch]$SkipOldVoxa,
    [switch]$NoBuild,
    [switch]$NoStart,
    [switch]$Force,
    [switch]$LeaveOldRunning,
    [switch]$ListOnly
)
$ErrorActionPreference = 'Stop'

function Get-SafeInstallDir([string]$dir, [bool]$force) {
    if ([string]::IsNullOrWhiteSpace($dir)) { throw 'InstallDir is empty.' }
    $full = [IO.Path]::GetFullPath($dir).TrimEnd('\')
    if ($full.Length -le 3 -or [IO.Path]::GetPathRoot($full).TrimEnd('\') -eq $full) { throw "Refusing to use a drive root as InstallDir: $full" }
    if (-not $force -and (Split-Path -Leaf $full) -ne 'VoxaNative') { throw "InstallDir '$full' is not named VoxaNative. Pass -Force if you really want it." }
    return $full
}

# Processes (by full path, never by name alone) that run from a folder.
function Get-ProcsUnder([string]$dir) {
    $prefix = $dir.TrimEnd('\') + '\'
    @(Get-CimInstance Win32_Process -Filter "Name='Voxa.exe'" | Where-Object {
        $_.ExecutablePath -and $_.ExecutablePath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)
    })
}
# The old Electron app also leaves PowerShell helpers that run scripts from ~\.voxa.
function Get-OldHelperProcs {
    @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" | Where-Object {
        $_.CommandLine -and $_.CommandLine -match '\\\.voxa\\' -and $_.CommandLine -match '(hold|overlay|paste)\.ps1'
    })
}
function Stop-Procs($procs) {
    $procs = @($procs | Where-Object { $_ })
    foreach ($p in $procs) { Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue }
    $deadline = (Get-Date).AddSeconds(5)
    do {
        $left = @($procs | Where-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue })
        if ($left.Count -eq 0) { return }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    throw "Could not stop process(es): $($left.ProcessId -join ', '). Close Voxa from its tray icon and run this again."
}
function Get-OldProcs { @(Get-ProcsUnder $OldVoxaDir) + @(Get-OldHelperProcs) }

try {
    $root = Split-Path -Parent $MyInvocation.MyCommand.Path
    $proj = Join-Path $root 'Voxa\Voxa.csproj'
    $out = Join-Path $root 'Voxa\bin\Release\net48'
    $InstallDir = Get-SafeInstallDir $InstallDir $Force.IsPresent
    $OldVoxaDir = [IO.Path]::GetFullPath($OldVoxaDir).TrimEnd('\')

    if ($ListOnly) {
        Write-Host 'Would stop (native):'
        Get-ProcsUnder $InstallDir | ForEach-Object { "  $($_.ProcessId) $($_.ExecutablePath)" }
        Write-Host 'Would stop (old Electron Voxa and helpers):'
        Get-OldProcs | ForEach-Object { "  $($_.ProcessId) $($_.Name) $($_.CommandLine)" }
        $m = $null
        if ([Threading.Mutex]::TryOpenExisting('VoxaNative.SingleInstance', [ref]$m)) { $m.Dispose(); Write-Host 'Native single-instance mutex is held.' }
        return
    }

    if (-not $NoBuild) {
        Write-Host 'Building (Release)...'
        & dotnet build $proj -c Release --nologo -v q
        if ($LASTEXITCODE -ne 0) { throw 'dotnet build failed' }
    }
    if (-not (Test-Path (Join-Path $out 'Voxa.exe'))) { throw "Build output not found: $out" }

    # 1. Old Electron Voxa: offer its uninstaller, then make sure nothing of it still runs.
    $removeOld = $false
    $uninst = Join-Path $OldVoxaDir 'Uninstall Voxa.exe'
    if (-not $SkipOldVoxa -and (Test-Path $uninst)) {
        $removeOld = (Read-Host 'Remove the old Electron Voxa? (y/n)') -match '^\s*y'
    }
    if ($removeOld) {
        Stop-Procs (Get-OldProcs)
        Write-Host 'Removing the old Electron Voxa...'
        Start-Process -FilePath $uninst -ArgumentList '/S' -Wait | Out-Null
        # NSIS hands off to a temp copy (Un_A*.exe / Au_.exe); wait for that too, so it cannot delete the new shortcuts.
        $deadline = (Get-Date).AddSeconds(90)
        while (@(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -like 'Au_*' -or $_.Name -like 'Un_A*' }).Count -gt 0) {
            if ((Get-Date) -gt $deadline) { throw 'The old Voxa uninstaller did not finish within 90 s. Wait for it, then run this again.' }
            Start-Sleep -Milliseconds 500
        }
    }
    $old = @(); if (-not $LeaveOldRunning) { $old = @(Get-OldProcs) }
    if ($old.Count -gt 0) {
        Stop-Procs $old
        Write-Host 'The old Electron Voxa was stopped.'
        if (-not $removeOld) { Write-Host 'It is still installed and will start again at its next launch or login; both apps would then react to the talk key.' }
    }

    # 2. Stop the native app and make sure nothing holds the install folder.
    Stop-Procs (Get-ProcsUnder $InstallDir)
    $unreadable = @(Get-CimInstance Win32_Process -Filter "Name='Voxa.exe'" | Where-Object { -not $_.ExecutablePath })
    $m = $null
    if ($unreadable.Count -gt 0 -or [Threading.Mutex]::TryOpenExisting('VoxaNative.SingleInstance', [ref]$m)) {
        if ($m) { $m.Dispose() }
        throw 'A Voxa instance is still running that this script cannot stop (maybe elevated). Close Voxa from its tray icon and run this again.'
    }

    # 3. Clear stale files and copy the build output. Nothing else is touched if this fails.
    Write-Host "Installing to $InstallDir"
    try {
        New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
        Get-ChildItem -LiteralPath $InstallDir -Force | Remove-Item -Recurse -Force
        Copy-Item -Path (Join-Path $out '*') -Destination $InstallDir -Recurse -Force
    } catch { throw "Could not update $InstallDir (a file is in use?). Close Voxa from its tray icon and run this again. $($_.Exception.Message)" }
    $exe = Join-Path $InstallDir 'Voxa.exe'

    # 4. Shortcuts named "Voxa" (after the old uninstaller, which deletes shortcuts with that name).
    function New-VoxaShortcut([string]$dir) {
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $dir 'Voxa.lnk'))
        $lnk.TargetPath = $exe
        $lnk.WorkingDirectory = $InstallDir
        $lnk.IconLocation = "$exe,0"
        $lnk.Save()
        Write-Host "Shortcut: $(Join-Path $dir 'Voxa.lnk')"
    }
    if ($ShortcutDir) {
        New-VoxaShortcut $ShortcutDir
    } else {
        New-VoxaShortcut (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs')
        New-VoxaShortcut ([Environment]::GetFolderPath('Desktop'))
    }

    # 5. Start.
    if (-not $NoStart) {
        Start-Process -FilePath $exe -WorkingDirectory $InstallDir
        Write-Host 'Voxa started. Look for it in the system tray.'
    }
    Write-Host 'Done.'
} catch {
    Write-Host "Install failed: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
