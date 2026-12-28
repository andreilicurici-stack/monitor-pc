; Windows installer: the app plus the official PawnIO driver installer.
; Defines: VERSION, APP (PcMonitor.exe), DRIVER (PawnIO_setup.exe), LICENSE_FILE (PawnIO's COPYING), OUT.
; With TEST it installs into the temp folder without administrator rights, even while the app runs, and leaves out the driver.
Unicode true
!include MUI2.nsh
!include Sections.nsh
!include x64.nsh
!include LogicLib.nsh

Name "Monitor PC"
OutFile "${OUT}"
SetCompressor zlib
BrandingText "Monitor PC ${VERSION}"
!ifdef TEST
  RequestExecutionLevel user
  !define ROOT HKCU
  !define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\MonitorPC-test"
  !define LINK "Monitor PC test"
  InstallDir "$TEMP\MonitorPC-test"
!else
  RequestExecutionLevel admin
  !define ROOT HKLM
  !define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\MonitorPC"
  !define LINK "Monitor PC"
  InstallDir "$PROGRAMFILES64\Monitor PC"
!endif

VIProductVersion "${VERSION}.0"
VIAddVersionKey ProductName "Monitor PC"
VIAddVersionKey FileDescription "Instalare Monitor PC"
VIAddVersionKey FileVersion "${VERSION}"
VIAddVersionKey LegalCopyright ""

!define MUI_ICON "..\icon.ico"
!define MUI_UNICON "..\icon.ico"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_SMALLDESC
!define MUI_FINISHPAGE_RUN "$INSTDIR\PcMonitor.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Pornește Monitor PC"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Romanian"

; The app holds this mutex while it runs, and Windows does not let a running program be replaced.
!macro WaitUntilClosed
  ${Do}
    System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\PcMonitor.Single") p .r0'
    ${If} $0 P= 0
      ${ExitDo}
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r0)'
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Monitor PC este pornit. Închide-l, apoi apasă Reîncearcă." /SD IDCANCEL IDRETRY +2
    Abort
  ${Loop}
!macroend

Section "Monitor PC" SecApp
  SectionIn RO
!ifndef TEST
  !insertmacro WaitUntilClosed
!endif
!ifndef TEST
  SetShellVarContext all
!endif
  SetOutPath "$INSTDIR"
  File "/oname=PcMonitor.exe" "${APP}"
  WriteUninstaller "$INSTDIR\Dezinstalare.exe"
  CreateShortcut "$SMPROGRAMS\${LINK}.lnk" "$INSTDIR\PcMonitor.exe"
  WriteRegStr ${ROOT} "${KEY}" DisplayName "${LINK}"
  WriteRegStr ${ROOT} "${KEY}" DisplayVersion "${VERSION}"
  WriteRegStr ${ROOT} "${KEY}" DisplayIcon "$INSTDIR\PcMonitor.exe"
  WriteRegStr ${ROOT} "${KEY}" InstallLocation "$INSTDIR"
  WriteRegStr ${ROOT} "${KEY}" UninstallString '"$INSTDIR\Dezinstalare.exe"'
  WriteRegStr ${ROOT} "${KEY}" URLInfoAbout "https://github.com/andreilicurici-stack/monitor-pc"
  WriteRegDWORD ${ROOT} "${KEY}" NoModify 1
  WriteRegDWORD ${ROOT} "${KEY}" NoRepair 1
  SectionGetSize ${SecApp} $0
  WriteRegDWORD ${ROOT} "${KEY}" EstimatedSize $0
SectionEnd

!ifndef TEST
Section "Driver PawnIO" SecDriver
  SetOutPath "$INSTDIR\PawnIO"
  File "/oname=LICENTA.txt" "${LICENSE_FILE}"
  FileOpen $0 "$INSTDIR\PawnIO\CITESTE.txt" w
  FileWriteUTF16LE /BOM $0 "PawnIO, Copyright namazso, licență GPL versiunea 2 sau mai nouă (LICENTA.txt), distribuit nemodificat.$\r$\nCodul sursă: https://github.com/andreilicurici-stack/monitor-pc/raw/download/PawnIO-2.2.0-sursa.tar.gz$\r$\nPagina oficială: https://pawnio.eu/$\r$\n"
  FileClose $0
  SetOutPath "$PLUGINSDIR"
  File "/oname=PawnIO_setup.exe" "${DRIVER}"
  DetailPrint "Se instalează driverul PawnIO..."
  ExecWait '"$PLUGINSDIR\PawnIO_setup.exe" -install -silent' $0
  SetOutPath "$INSTDIR"
  DetailPrint "Instalarea PawnIO s-a încheiat cu codul $0"
  ${If} $0 = 3010
    SetRebootFlag true
  ${ElseIf} $0 <> 0
    MessageBox MB_OK|MB_ICONEXCLAMATION "Driverul PawnIO nu s-a putut instala (cod $0). Monitor PC merge și fără el, dar poate lipsi temperatura procesorului. Îl poți instala mai târziu de pe pawnio.eu." /SD IDOK
  ${EndIf}
SectionEnd
!endif

Section /o "Scurtătură pe desktop" SecDesktop
  CreateShortcut "$DESKTOP\${LINK}.lnk" "$INSTDIR\PcMonitor.exe"
SectionEnd

LangString DESC_App ${LANG_ROMANIAN} "Programul și scurtătura din meniul Start."
LangString DESC_Driver ${LANG_ROMANIAN} "Necesar pentru temperatura procesorului și ventilatoarele plăcii de bază. Debifat dacă îl ai deja."
LangString DESC_Desktop ${LANG_ROMANIAN} "Pune Monitor PC pe desktop."
!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecApp} $(DESC_App)
!ifndef TEST
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDriver} $(DESC_Driver)
!endif
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} $(DESC_Desktop)
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Function .onInit
  InitPluginsDir
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "Monitor PC are nevoie de Windows pe 64 de biți." /SD IDOK
    Abort
  ${EndIf}
!ifndef TEST
  ; Leave a driver that is already there alone: it may be newer, and other programs use it.
  SetRegView 64
  ReadRegStr $0 HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO" "DisplayVersion"
  ${If} $0 != ""
    !insertmacro UnselectSection ${SecDriver}
  ${EndIf}
  ReadRegStr $0 HKLM "${KEY}" "InstallLocation"
  ${If} $0 != ""
    StrCpy $INSTDIR $0
  ${EndIf}
!endif
FunctionEnd

Function un.onInit
!ifndef TEST
  SetRegView 64
  SetShellVarContext all
!endif
FunctionEnd

Section Uninstall
!ifndef TEST
  !insertmacro WaitUntilClosed
  ExecWait '"$INSTDIR\PcMonitor.exe" --uninstall'
!endif
  Delete "$INSTDIR\PcMonitor.exe"
  Delete "$INSTDIR\PawnIO\LICENTA.txt"
  Delete "$INSTDIR\PawnIO\CITESTE.txt"
  RMDir "$INSTDIR\PawnIO"
  Delete "$INSTDIR\Dezinstalare.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${LINK}.lnk"
  Delete "$DESKTOP\${LINK}.lnk"
  DeleteRegKey ${ROOT} "${KEY}"
  ; The driver and the user's settings stay.
SectionEnd
