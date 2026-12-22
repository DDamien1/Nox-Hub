Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!ifndef PAYLOAD
 !error "Provide /DPAYLOAD=path to the published application"
!endif
!ifndef MANIFEST
 !error "Provide /DMANIFEST=path to generated uninstaller file list"
!endif
!ifndef OUTPUT
 !define OUTPUT "NOX-Hub-Setup-2.1.1-x64.exe"
!endif
!ifndef VERSION
 !define VERSION "2.1.1"
!endif
!ifndef ESTIMATED_KB
 !define ESTIMATED_KB 195000
!endif
Name "NOX Hub ${VERSION}"
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\NOX Hub"
RequestExecutionLevel user
SetCompressor /SOLID zlib
ShowInstDetails show
ShowUninstDetails show
BrandingText "NOX Hub | Midnight Cyberpunk"
VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1036 "ProductName" "NOX Hub"
VIAddVersionKey /LANG=1036 "FileDescription" "Programme d'installation NOX Hub"
VIAddVersionKey /LANG=1036 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1036 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1036 "CompanyName" "NOX Hub"
VIAddVersionKey /LANG=1036 "LegalCopyright" "NOX Hub"
!ifndef ICON_PATH
 !define ICON_PATH "..\src\nox.ico"
!endif
!define MUI_ICON "${ICON_PATH}"
!define MUI_UNICON "${ICON_PATH}"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Bienvenue dans NOX Hub"
!define MUI_WELCOMEPAGE_TEXT "Installez NOX Hub ${VERSION} et ses cinq modules Midnight Cyberpunk.$\r$\n$\r$\nLes paramètres et les connexions existantes sont conservés. Le runtime .NET est inclus.$\r$\n$\r$\nFermez NOX Hub avant de poursuivre."
!define MUI_FINISHPAGE_RUN "$INSTDIR\NOX Hub.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Lancer NOX Hub"
!define MUI_FINISHPAGE_TEXT "NOX Hub est installé. Retrouvez-le dans le menu Démarrer.$\r$\n$\r$\nPour certains capteurs CPU, utilisez la relance administrateur proposée par le module Système."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "French"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\NOX Hub"
!define RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"

Function .onInit
  SetShellVarContext current
  SetRegView 64
  StrCpy $INSTDIR "$LOCALAPPDATA\Programs\NOX Hub"
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "NOX Hub nécessite Windows 64 bits."
    Abort
  ${EndIf}
  Call CheckClosed
FunctionEnd

Function CheckClosed
  retry:
  FindWindow $0 "" "NOX Hub"
  ${If} $0 != 0
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Fermez NOX Hub avant de poursuivre. Cliquez ensuite sur Réessayer." IDRETRY retry
    Abort
  ${EndIf}
FunctionEnd

Section "NOX Hub (requis)" SEC_APP
  SectionIn RO
  Call CheckClosed
  SetOutPath "$INSTDIR"
  SetOverwrite on
  ClearErrors
  File /r /x "*.pdb" "${PAYLOAD}\*"
  IfErrors install_failed
  WriteUninstaller "$INSTDIR\Desinstaller.exe"
  IfErrors install_failed
  CreateDirectory "$SMPROGRAMS\NOX Hub"
  CreateShortCut "$SMPROGRAMS\NOX Hub\NOX Hub.lnk" "$INSTDIR\NOX Hub.exe" "" "$INSTDIR\NOX Hub.exe" 0
  CreateShortCut "$SMPROGRAMS\NOX Hub\Désinstaller NOX Hub.lnk" "$INSTDIR\Desinstaller.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "NOX Hub"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "NOX Hub"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\NOX Hub.exe,0"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '$\"$INSTDIR\Desinstaller.exe$\"'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "EstimatedSize" ${ESTIMATED_KB}
  ; Preserve existing user's startup choice but update the executable path.
  ClearErrors
  ReadRegStr $0 HKCU "${RUN_KEY}" "NoxHub"
  ${IfNot} ${Errors}
    ${If} $0 != ""
      WriteRegStr HKCU "${RUN_KEY}" "NoxHub" '$\"$INSTDIR\NOX Hub.exe$\"'
    ${EndIf}
  ${EndIf}
  Goto install_done
  install_failed:
    MessageBox MB_ICONSTOP "Installation incomplète. Fermez NOX Hub et relancez l'installateur."
    Abort
  install_done:
SectionEnd

Section "Raccourci sur le Bureau" SEC_DESKTOP
  CreateShortCut "$DESKTOP\NOX Hub.lnk" "$INSTDIR\NOX Hub.exe" "" "$INSTDIR\NOX Hub.exe" 0
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SEC_APP} "Application Windows x64, runtime .NET inclus et raccourci dans le menu Démarrer."
  !insertmacro MUI_DESCRIPTION_TEXT ${SEC_DESKTOP} "Ajoute une icône NOX Hub sur le Bureau."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Function un.onInit
  SetShellVarContext current
  SetRegView 64
  ; Do not accept an arbitrary uninstall directory.
  StrCpy $INSTDIR "$LOCALAPPDATA\Programs\NOX Hub"
  retry:
  FindWindow $0 "" "NOX Hub"
  ${If} $0 != 0
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Fermez NOX Hub avant de désinstaller." IDRETRY retry
    Abort
  ${EndIf}
FunctionEnd

Section "Uninstall"
  ClearErrors
  !include "${MANIFEST}"
  ; Never delete settings, credentials or other files outside the installed payload.
  IfErrors un_failed
  ReadRegStr $0 HKCU "${RUN_KEY}" "NoxHub"
  ${If} $0 == '$\"$INSTDIR\NOX Hub.exe$\"'
    DeleteRegValue HKCU "${RUN_KEY}" "NoxHub"
  ${EndIf}
  Delete "$SMPROGRAMS\NOX Hub\NOX Hub.lnk"
  Delete "$SMPROGRAMS\NOX Hub\Désinstaller NOX Hub.lnk"
  RMDir "$SMPROGRAMS\NOX Hub"
  ; Delete only desktop links that were installed by this product.
  Delete "$DESKTOP\NOX Hub.lnk"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
  Delete "$INSTDIR\Desinstaller.exe"
  RMDir "$INSTDIR"
  Goto un_done
  un_failed:
    MessageBox MB_ICONSTOP "Certains fichiers n'ont pas pu être supprimés. Fermez NOX Hub et réessayez."
    Abort
  un_done:
SectionEnd
