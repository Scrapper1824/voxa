# Builds a signed release APK of Voxa for Android.
#   powershell -ExecutionPolicy Bypass -File android\build-release.ps1
# The key lives outside the repo (default: %USERPROFILE%\.android-keys\voxa-release.jks).
# The password is asked for each time and only passed to Gradle through this process's environment.
param(
    [string]$Keystore = (Join-Path $env:USERPROFILE '.android-keys\voxa-release.jks'),
    [string]$Alias = 'voxa'
)
$ErrorActionPreference = 'Stop'
try {
    if (-not (Test-Path $Keystore)) { throw "Signing key not found: $Keystore" }
    $secure = Read-Host 'Keystore password' -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try {
        $env:VOXA_KEYSTORE_PASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
    } finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }
    $env:VOXA_KEYSTORE = $Keystore
    $env:VOXA_KEY_ALIAS = $Alias

    Push-Location $PSScriptRoot
    try {
        & .\gradlew.bat :app:testDebugUnitTest :app:assembleRelease --no-daemon -q
        if ($LASTEXITCODE -ne 0) { throw "Gradle failed (exit $LASTEXITCODE)." }
    } finally { Pop-Location }

    $apk = Join-Path $PSScriptRoot 'app\build\outputs\apk\release\app-release.apk'
    if (-not (Test-Path $apk)) { throw "No signed APK was produced (expected $apk)." }
    Write-Host "Signed APK: $apk" -ForegroundColor Green
} catch {
    Write-Host "Release build failed: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
} finally {
    Remove-Item Env:VOXA_KEYSTORE_PASSWORD -ErrorAction SilentlyContinue
}
