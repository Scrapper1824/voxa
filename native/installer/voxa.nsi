; Voxa for Windows (native) setup. Build with:
;   makensis /DVERSION=2.0.0 native\installer\voxa.nsi
; Input: the Release build in native\Voxa\bin\Release\net48. Output: dist\Voxa-Setup-<version>.exe

Unicode true
!ifndef VERSION
  !define VERSION "2.0.0"
!endif
!define APP "Voxa"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\VoxaNative"
!define SRC "..\Voxa\bin\Release\net48"

Name "${APP}"
OutFile "..\..\dist\Voxa-Setup-${VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\VoxaNative"
RequestExecutionLevel user
SetCompressor /SOLID lzma
Icon "..\Voxa\voxa.ico"
UninstallIcon "..\Voxa\voxa.ico"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${APP}"
VIAddVersionKey "FileDescription" "${APP} setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"

!include "MUI2.nsh"
!include "LogicLib.nsh"
!define MUI_ICON "..\Voxa\voxa.ico"
!define MUI_UNICON "..\Voxa\voxa.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\Voxa.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Start Voxa"
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

!macro StopVoxa
  ; Two copies would fight over the talk key, so any running Voxa is closed first.
  nsExec::Exec 'taskkill /F /IM Voxa.exe'
  Pop $0
  Sleep 800
!macroend

Section "Install"
  !insertmacro StopVoxa

  ; The old Electron Voxa (same talk key, same data folder). Offer to remove it.
  ${If} ${FileExists} "$LOCALAPPDATA\Programs\voxa\Uninstall Voxa.exe"
    MessageBox MB_YESNO|MB_ICONQUESTION "The old Electron version of Voxa is installed. Remove it? (Recommended: both would react to your talk key.)" IDNO skipOld
      DetailPrint "Removing the old Electron Voxa..."
      ExecWait '"$LOCALAPPDATA\Programs\voxa\Uninstall Voxa.exe" /S _?=$LOCALAPPDATA\Programs\voxa'
      Delete "$LOCALAPPDATA\Programs\voxa\Uninstall Voxa.exe"
      RMDir "$LOCALAPPDATA\Programs\voxa"
    skipOld:
  ${EndIf}

  ; Fresh copy: clear files from an older version (only our own fixed folder).
  ${If} ${FileExists} "$INSTDIR\Voxa.exe"
    RMDir /r "$INSTDIR"
  ${EndIf}

  SetOutPath "$INSTDIR"
  File "${SRC}\Voxa.exe"
  File "${SRC}\Voxa.exe.config"
  File "${SRC}\Newtonsoft.Json.dll"
  File "${SRC}\Microsoft.Web.WebView2.Core.dll"
  File "${SRC}\Microsoft.Web.WebView2.WinForms.dll"
  File "${SRC}\WebView2Loader.dll"
  File /r "${SRC}\runtimes"
  File /r "${SRC}\web"
  WriteUninstaller "$INSTDIR\Uninstall Voxa.exe"

  CreateShortCut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\Voxa.exe"
  CreateShortCut "$DESKTOP\${APP}.lnk" "$INSTDIR\Voxa.exe"

  WriteRegStr HKCU "${KEY}" "DisplayName" "${APP}"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${KEY}" "Publisher" "Voxa"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\Voxa.exe"
  WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall Voxa.exe"'
  WriteRegStr HKCU "${KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall Voxa.exe" /S'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${KEY}" "EstimatedSize" 3000
SectionEnd

Section "Uninstall"
  !insertmacro StopVoxa
  Delete "$SMPROGRAMS\${APP}.lnk"
  Delete "$DESKTOP\${APP}.lnk"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "VoxaNative"
  DeleteRegKey HKCU "${KEY}"
  RMDir /r "$LOCALAPPDATA\VoxaNative"
  ; Only remove the folder if it really is Voxa's. Your data in %USERPROFILE%\.voxa is kept.
  ${If} ${FileExists} "$INSTDIR\Voxa.exe"
    RMDir /r "$INSTDIR"
  ${EndIf}
SectionEnd
