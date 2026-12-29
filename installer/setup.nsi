; RMXP Plus installer. Compiled by build-installer.ps1, which provides VERSION, SOURCE, OUTPUT and UNLIST.
Unicode true
SetCompressor /SOLID lzma
!include MUI2.nsh
!include x64.nsh
!include WinVer.nsh
!include FileFunc.nsh

!define NAME "RMXP Plus"
!define EXE "RMXP Plus.exe"
; Name of the executable up to 1.2.0.
!define FORMER "RPGMakerXP.Modern.App"
!define UNINST "Software\Microsoft\Windows\CurrentVersion\Uninstall\RMXPPlus"

Name "${NAME}"
OutFile "${OUTPUT}"
; Per-user install: no administrator rights needed.
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\${NAME}"
InstallDirRegKey HKCU "${UNINST}" "InstallLocation"
BrandingText "${NAME} ${VERSION}"
ManifestDPIAware true

VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${NAME}"
VIAddVersionKey "FileDescription" "Installation de ${NAME}"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" ""

!define MUI_ICON "..\src\RmxpPlus.App\Assets\logo.ico"
!define MUI_UNICON "..\src\RmxpPlus.App\Assets\logo.ico"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_NODESC
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
; Started by the editor with /MAJ: no questions, just the progress, then the editor reopens.
Var Update
!macro SKIP_ON_UPDATE
  !define MUI_PAGE_CUSTOMFUNCTION_PRE SkipOnUpdate
!macroend
!insertmacro SKIP_ON_UPDATE
!insertmacro MUI_PAGE_WELCOME
!insertmacro SKIP_ON_UPDATE
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro SKIP_ON_UPDATE
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro SKIP_ON_UPDATE
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
; The language follows Windows; the first one is used for all the others.
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "French"
!insertmacro MUI_LANGUAGE "Spanish"
LangString RUNNING ${LANG_ENGLISH} "${NAME} is running. Save your work, close it, then click Retry."
LangString RUNNING ${LANG_FRENCH} "${NAME} est ouvert. Enregistrez votre travail, fermez-le, puis cliquez sur Réessayer."
LangString RUNNING ${LANG_SPANISH} "${NAME} está abierto. Guarda tu trabajo, ciérralo y haz clic en Reintentar."
LangString NEEDS_WINDOWS ${LANG_ENGLISH} "${NAME} needs 64-bit Windows 10 or 11."
LangString NEEDS_WINDOWS ${LANG_FRENCH} "${NAME} nécessite Windows 10 ou 11 en 64 bits."
LangString NEEDS_WINDOWS ${LANG_SPANISH} "${NAME} necesita Windows 10 u 11 de 64 bits."
LangString DESKTOP_ICON ${LANG_ENGLISH} "Desktop shortcut"
LangString DESKTOP_ICON ${LANG_FRENCH} "Raccourci sur le Bureau"
LangString DESKTOP_ICON ${LANG_SPANISH} "Acceso directo en el escritorio"

; A running executable cannot be opened for writing.
!macro WAIT_CLOSED FILE ID
  StrCpy $1 0
  retry${ID}:
  IfFileExists "$INSTDIR\${FILE}" 0 closed${ID}
  ClearErrors
  FileOpen $0 "$INSTDIR\${FILE}" a
  IfErrors 0 free${ID}
    ; After /MAJ the editor is still closing: give it twenty seconds.
    ${If} $Update == 1
    ${AndIf} $1 < 40
      IntOp $1 $1 + 1
      Sleep 500
      Goto retry${ID}
    ${EndIf}
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(RUNNING)" /SD IDCANCEL IDRETRY retry${ID}
    SetErrorLevel 2
    Quit
  free${ID}:
  FileClose $0
  closed${ID}:
!macroend

Function SkipOnUpdate
  ${If} $Update == 1
    Abort
  ${EndIf}
FunctionEnd

Function .onInstSuccess
  ${If} $Update == 1
    Exec '"$INSTDIR\${EXE}"'
  ${EndIf}
FunctionEnd

Section "${NAME}"
  SectionIn RO
  !insertmacro WAIT_CLOSED "${EXE}" 1
  !insertmacro WAIT_CLOSED "${FORMER}.exe" 2
  Delete "$INSTDIR\${FORMER}.exe"
  Delete "$INSTDIR\${FORMER}.dll"
  Delete "$INSTDIR\${FORMER}.deps.json"
  Delete "$INSTDIR\${FORMER}.runtimeconfig.json"
  Delete "$INSTDIR\RPGMakerXP.Modern.Core.dll"
  SetOutPath "$INSTDIR"
  File /r "${SOURCE}\*.*"
  WriteUninstaller "$INSTDIR\Desinstaller.exe"
  CreateShortcut "$SMPROGRAMS\${NAME}.lnk" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${UNINST}" "DisplayName" "${NAME}"
  WriteRegStr HKCU "${UNINST}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINST}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${UNINST}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINST}" "UninstallString" '"$INSTDIR\Desinstaller.exe"'
  WriteRegStr HKCU "${UNINST}" "QuietUninstallString" '"$INSTDIR\Desinstaller.exe" /S'
  WriteRegDWORD HKCU "${UNINST}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINST}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINST}" "EstimatedSize" "$0"
SectionEnd


Section "$(DESKTOP_ICON)" DesktopSection
  CreateShortcut "$DESKTOP\${NAME}.lnk" "$INSTDIR\${EXE}"
SectionEnd

Function .onInit
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "$(NEEDS_WINDOWS)" /SD IDOK
    Quit
  ${EndIf}
  ClearErrors
  ${GetParameters} $0
  ${GetOptions} $0 "/MAJ" $1
  ${IfNot} ${Errors}
    StrCpy $Update 1
    SetAutoClose true
    ; A shortcut deleted by the user must not come back with every update.
    ${IfNot} ${FileExists} "$DESKTOP\${NAME}.lnk"
      !insertmacro UnselectSection ${DesktopSection}
    ${EndIf}
  ${EndIf}
FunctionEnd

Section "Uninstall"
  !insertmacro WAIT_CLOSED "${EXE}" 3
  ; Only installed files are removed: a project stored in this folder is left alone.
  !include "${UNLIST}"
  Delete "$INSTDIR\Desinstaller.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${NAME}.lnk"
  Delete "$DESKTOP\${NAME}.lnk"
  DeleteRegKey HKCU "${UNINST}"
SectionEnd
