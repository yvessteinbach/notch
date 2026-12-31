Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!ifndef VERSION
  !error "Pass the project VERSION"
!endif
!ifndef SOURCE
  !define SOURCE "..\dist\Notch"
!endif

Name "Notch"
OutFile "..\dist\Notch-windows-x64-Setup.exe"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\Notch"
SetCompressor /SOLID lzma
SetCompressorDictSize 32
BrandingText "Notch ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "Notch"
VIAddVersionKey "FileDescription" "Notch Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "Copyright 2026 Yves Steinbach"
!define REGKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Notch"
!define MUI_ICON "..\assets\notch.ico"
!define MUI_UNICON "..\assets\notch.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "..\assets\installer\welcome.bmp"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Install Notch"
!define MUI_WELCOMEPAGE_TEXT "Notch ${VERSION} will be installed for your account in:$\r$\n$\r$\n$INSTDIR$\r$\n$\r$\nSetup adds Notch to your Start menu. Your settings will be kept.$\r$\n$\r$\nQuit Notch from the system tray before continuing."
!define MUI_WELCOMEPAGE_BUTTON "Install"
!define MUI_PAGE_CUSTOMFUNCTION_LEAVE CheckClosed
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\Notch.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Launch Notch"
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

!macro CheckRunning
  System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Notch-6f1d2c") p.r0'
  ${If} $0 != 0
    System::Call 'kernel32::CloseHandle(p r0)'
    MessageBox MB_ICONEXCLAMATION|MB_OK "Quit Notch from the system tray first." /SD IDOK
    Abort
  ${EndIf}
!macroend

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "Notch requires 64-bit Windows." /SD IDOK
    Abort
  ${EndIf}
  StrCpy $INSTDIR "$LOCALAPPDATA\Programs\Notch"
FunctionEnd

Function CheckClosed
  !insertmacro CheckRunning
FunctionEnd

Section "Notch"
  Call CheckClosed
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  File "${SOURCE}\Notch.exe"
  File "${SOURCE}\LICENSE"
  File "${SOURCE}\THIRD_PARTY_LICENSES.md"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Notch.lnk" "$INSTDIR\Notch.exe"
  WriteRegStr HKCU "${REGKEY}" "DisplayName" "Notch"
  WriteRegStr HKCU "${REGKEY}" "Publisher" "Yves Steinbach"
  WriteRegStr HKCU "${REGKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${REGKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${REGKEY}" "DisplayIcon" "$INSTDIR\Notch.exe"
  WriteRegStr HKCU "${REGKEY}" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
  WriteRegDWORD HKCU "${REGKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${REGKEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  !insertmacro CheckRunning
  SetShellVarContext current
  ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Notch"
  ${If} $0 == '$\"$INSTDIR\Notch.exe$\"'
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Notch"
  ${EndIf}
  Delete "$SMPROGRAMS\Notch.lnk"
  Delete "$INSTDIR\Notch.exe"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\THIRD_PARTY_LICENSES.md"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${REGKEY}"
SectionEnd
