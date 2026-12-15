<#
Installs Voxa (native) for the current user.
Run:  powershell -ExecutionPolicy Bypass -File native\install.ps1
Parameters (all optional, mainly for testing):
  -InstallDir   target folder      (default %LOCALAPPDATA%\Programs\VoxaNative)
  -ShortcutDir  folder for the shortcuts; when set, only one "Voxa.lnk" goes there
                (default: Start menu Programs folder and the Desktop)
  -OldVoxaDir   folder of the Electron Voxa (default %LOCALAPPDATA%\Programs\voxa)
  -SkipOldVoxa  do not offer to remove the Electron Voxa
  -NoBuild      do not run dotnet build, use the existing Release output
  -NoStart      do not start Voxa.exe at the end
#>
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\VoxaNative'),
    [string]$ShortcutDir,
    [string]$OldVoxaDir = (Join-Path $env:LOCALAPPDATA 'Programs\voxa'),
    [switch]$SkipOldVoxa,
    [switch]$NoBuild,
    [switch]$NoStart
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$sln = Join-Path $root 'Voxa.sln'
$out = Join-Path $root 'Voxa\bin\Release\net48'

if (-not $NoBuild) {
    Write-Host 'Building (Release)...'
    & dotnet build $sln -c Release --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'dotnet build failed' }
}
if (-not (Test-Path (Join-Path $out 'Voxa.exe'))) { throw "Build output not found: $out" }

function Stop-NativeVoxa([string]$dir) {
    $prefix = [IO.Path]::GetFullPath($dir).TrimEnd('\') + '\'
    $procs = @(Get-Process -Name Voxa -ErrorAction SilentlyContinue | Where-Object {
        $p = $null; try { $p = $_.Path } catch {}
        $p -and $p.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)
    })
    foreach ($p in $procs) {
        Write-Host "Stopping Voxa (pid $($p.Id))"
        try { $p.Kill() } catch {}
        [void]$p.WaitForExit(10000)
    }
}

# 1. Stop the running native app so its files can be replaced.
Stop-NativeVoxa $InstallDir

# 2. Offer to remove the Electron Voxa. Done before the shortcuts are made,
#    because its uninstaller deletes shortcuts that are also named "Voxa".
if (-not $SkipOldVoxa) {
    $uninst = Join-Path $OldVoxaDir 'Uninstall Voxa.exe'
    if (Test-Path $uninst) {
        $answer = Read-Host 'Remove the old Electron Voxa? (y/n)'
        if ($answer -match '^\s*y') {
            Write-Host 'Removing the old Electron Voxa...'
            Start-Process -FilePath $uninst -ArgumentList '/S' -Wait
            # The silent uninstaller hands off to a temp copy; wait for it to finish.
            $deadline = (Get-Date).AddSeconds(60)
            while ((Test-Path (Join-Path $OldVoxaDir 'Voxa.exe')) -and (Get-Date) -lt $deadline) {
                Start-Sleep -Milliseconds 500
            }
            if (Test-Path (Join-Path $OldVoxaDir 'Voxa.exe')) {
                Write-Warning 'The old Voxa is still there (it may be running). Close it and uninstall it from Windows Settings.'
            }
        }
    }
}

# 3. Copy the build output.
Write-Host "Installing to $InstallDir"
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item -Path (Join-Path $out '*') -Destination $InstallDir -Recurse -Force
$exe = Join-Path $InstallDir 'Voxa.exe'

# 4. Shortcuts named "Voxa".
function New-VoxaShortcut([string]$dir) {
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $ws = New-Object -ComObject WScript.Shell
    $lnk = $ws.CreateShortcut((Join-Path $dir 'Voxa.lnk'))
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
