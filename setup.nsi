Unicode true
RequestExecutionLevel user
!include "MUI2.nsh"
!include "FileFunc.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"
Name "Flow"
OutFile "build\Flow-Setup-x64.exe"
InstallDir "$LOCALAPPDATA\Programs\Flow"
Icon "Flow.ico"
UninstallIcon "Flow.ico"
SetCompressor zlib
ShowInstDetails nevershow
Var VerifyMode
Var LinkFolder
!define UNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Flow.LocalDictation"
!define MUI_ICON "Flow.ico"
!define MUI_UNICON "Flow.ico"
!define MUI_WELCOMEPAGE_TITLE "Flow for Windows"
!define MUI_WELCOMEPAGE_TEXT "Install Flow for your account. Speech recognition and Light cleanup work offline.$\r$\n$\r$\nOpen the Flow desktop shortcut to change settings, download Qwen or import a local model.$\r$\n$\r$\nQuit any running copy of Flow before updating."
!define MUI_FINISHPAGE_RUN "$INSTDIR\Flow.exe"
!define MUI_FINISHPAGE_RUN_PARAMETERS "--settings"
!define MUI_FINISHPAGE_RUN_TEXT "Open Flow settings"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
Function .onInit
  SetShellVarContext current
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "Flow needs 64-bit Windows."
    Abort
  ${EndIf}
  StrCpy $VerifyMode 0
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/FLOWTEST" $1
  ${IfNot} ${Errors}
    StrCpy $VerifyMode 1
  ${EndIf}
FunctionEnd
Section "Flow, Phonon and Light cleanup" SecFlow
  SectionIn RO
  SetOutPath "$INSTDIR"
  StrCpy $LinkFolder "$DESKTOP"
  ${If} $VerifyMode == 1
    StrCpy $LinkFolder "$INSTDIR"
  ${EndIf}
  ${If} ${FileExists} "$INSTDIR\Flow.exe"
    ClearErrors
    FileOpen $0 "$INSTDIR\Flow.exe" a
    ${If} ${Errors}
      MessageBox MB_ICONSTOP "Quit Flow from the tray and run setup again." /SD IDOK
      Abort
    ${EndIf}
    FileClose $0
  ${EndIf}
  File /r "build\stage\*.*"
  SetOutPath "$INSTDIR"
  ClearErrors
  CreateShortcut "$LinkFolder\Flow.lnk" "$INSTDIR\Flow.exe" "--settings" "$INSTDIR\Flow.exe" 0 SW_SHOWNORMAL "" "Configure Flow dictation"
  ${If} ${Errors}
    MessageBox MB_ICONEXCLAMATION "Windows could not create the desktop shortcut. Open Flow from the Start menu." /SD IDOK
  ${EndIf}
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  ${If} $VerifyMode == 0
    CreateShortcut "$SMPROGRAMS\Flow.lnk" "$INSTDIR\Flow.exe" "--settings"
    WriteRegStr HKCU "${UNKEY}" "DisplayName" "Flow - local dictation"
    WriteRegStr HKCU "${UNKEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${UNKEY}" "DisplayIcon" "$INSTDIR\Flow.exe"
    WriteRegStr HKCU "${UNKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegDWORD HKCU "${UNKEY}" "NoModify" 1
    WriteRegDWORD HKCU "${UNKEY}" "NoRepair" 1
  ${EndIf}
SectionEnd
Section "Start Flow at sign-in" SecStartup
  ${If} $VerifyMode == 0
    CreateShortcut "$SMSTARTUP\Flow.lnk" "$INSTDIR\Flow.exe" "--login"
  ${EndIf}
SectionEnd
!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecFlow} "Includes the app, local runtime, speech model and OpenWhispr 0.8B. Qwen is an optional download in settings."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecStartup} "Run quietly in the tray when you sign in. You can change this later."
!insertmacro MUI_FUNCTION_DESCRIPTION_END
Section "Uninstall"
  SetShellVarContext current
  ReadRegStr $0 HKCU "${UNKEY}" "InstallLocation"
  ${If} $0 == "$INSTDIR"
    Delete "$DESKTOP\Flow.lnk"
    Delete "$SMSTARTUP\Flow.lnk"
    Delete "$SMPROGRAMS\Flow.lnk"
    DeleteRegKey HKCU "${UNKEY}"
  ${EndIf}
  !include "build\remove.nsh"
  Delete "$INSTDIR\cleanup-status.txt"
  Delete "$INSTDIR\cleanup\qwen.gguf"
  RMDir "$INSTDIR\cleanup"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
