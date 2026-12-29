; Installateur de RMXP Plus. Se compile avec creer-setup.ps1, qui fournit VERSION, SOURCE, OUTPUT et UNLIST.
Unicode true
SetCompressor /SOLID lzma
!include MUI2.nsh
!include x64.nsh
!include WinVer.nsh
!include FileFunc.nsh

!define NAME "RMXP Plus"
!define EXE "RPGMakerXP.Modern.App.exe"
!define UNINST "Software\Microsoft\Windows\CurrentVersion\Uninstall\RMXPPlus"

Name "${NAME}"
OutFile "${OUTPUT}"
; Installation pour l'utilisateur seul : aucun droit administrateur nécessaire.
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

!define MUI_ICON "..\src\RPGMakerXP.Modern.App\Assets\logo.ico"
!define MUI_UNICON "..\src\RPGMakerXP.Modern.App\Assets\logo.ico"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_NODESC
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
; Lancé par l'éditeur avec /MAJ : aucune question, juste la progression, puis l'éditeur se rouvre.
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
; La langue suit Windows ; la première sert à toutes les autres.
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

; Un exécutable en cours d'utilisation ne peut pas être ouvert en écriture.
!macro WAIT_CLOSED
  StrCpy $1 0
  retry:
  IfFileExists "$INSTDIR\${EXE}" 0 closed
  ClearErrors
  FileOpen $0 "$INSTDIR\${EXE}" a
  IfErrors 0 free
    ; Après /MAJ, l'éditeur finit de se fermer : on lui laisse vingt secondes.
    ${If} $Update == 1
    ${AndIf} $1 < 40
      IntOp $1 $1 + 1
      Sleep 500
      Goto retry
    ${EndIf}
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(RUNNING)" /SD IDCANCEL IDRETRY retry
    SetErrorLevel 2
    Quit
  free:
  FileClose $0
  closed:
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
  !insertmacro WAIT_CLOSED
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
    ; Un raccourci que l'utilisateur a supprimé ne revient pas à chaque mise à jour.
    ${IfNot} ${FileExists} "$DESKTOP\${NAME}.lnk"
      !insertmacro UnselectSection ${DesktopSection}
    ${EndIf}
  ${EndIf}
FunctionEnd

Section "Uninstall"
  !insertmacro WAIT_CLOSED
  ; Seuls les fichiers installés sont retirés : un projet rangé dans ce dossier reste intact.
  !include "${UNLIST}"
  Delete "$INSTDIR\Desinstaller.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${NAME}.lnk"
  Delete "$DESKTOP\${NAME}.lnk"
  DeleteRegKey HKCU "${UNINST}"
SectionEnd
