; Earshot installer (NSIS 3, Unicode). Per-user: no administrator rights, installs to
; %LOCALAPPDATA%\Programs\Earshot (where "earshot update" keeps replacing the executable).
;
; Build:  makensis /INPUTCHARSET UTF8 /DVERSION=1.2.3 /DEXE=path\to\earshot.exe [/DAPPEXE=path\to\earshot-app.exe] /DOUTFILE=path\to\earshot-setup.exe installer\earshot.nsi
;
; With APPEXE the Earshot app (a window over the same recorder, for people who prefer not to use a terminal)
; is installed next to earshot.exe and the shortcuts open it; "earshot" keeps working in terminals.
;
; Silent:  earshot-setup.exe /S [/D=C:\other\folder]     (the folder must be the last argument)
;          uninstall.exe /S                              (keeps settings, models and recordings)
;          uninstall.exe /S /DELETEDATA                  (deletes them too; transcripts are always kept)

Unicode true
ManifestDPIAware true
RequestExecutionLevel user
SetCompressor /SOLID lzma

!ifndef VERSION
  !define VERSION "0.0.0"
!endif
!ifndef EXE
  !define EXE "..\publish\earshot.exe"
!endif
!ifndef OUTFILE
  !define OUTFILE "earshot-setup.exe"
!endif
; What the shortcuts open: the app when it is part of the installer, else the command line.
!ifdef APPEXE
  !define SHORTCUT_EXE "earshot-app.exe"
!else
  !define SHORTCUT_EXE "earshot.exe"
!endif

!define APP "Earshot"
!define REPO "https://github.com/altair-sossai/earshot"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot"
; Lets Win+R and the Start menu search run "earshot" (the PATH entry below covers terminals).
!define APP_PATHS_KEY "Software\Microsoft\Windows\CurrentVersion\App Paths\earshot.exe"
; Overridable so a test build never touches the real start-with-Windows entry or PATH.
!ifndef RUN_KEY
  !define RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"
!endif
!ifndef ENV_KEY
  !define ENV_KEY "Environment"
!endif

!include "MUI2.nsh"
!include "WinMessages.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "StrFunc.nsh"
!include "Sections.nsh"
${StrStr}
${UnStrStr}

Name "${APP}"
Caption "${APP} ${VERSION}"
OutFile "${OUTFILE}"
InstallDir "$LOCALAPPDATA\Programs\Earshot"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"
BrandingText "${APP} ${VERSION}"

!searchparse /noerrors "${VERSION}-" "" NUMVERSION "-" ; "1.2.3-rc.1" -> "1.2.3" (file versions are numeric)
VIProductVersion "${NUMVERSION}.0"
VIAddVersionKey /LANG=0 "ProductName" "${APP}"
VIAddVersionKey /LANG=0 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "FileDescription" "${APP} setup"
VIAddVersionKey /LANG=0 "CompanyName" "Earshot contributors"
VIAddVersionKey /LANG=0 "LegalCopyright" "MIT No Attribution (MIT-0)"

!define MUI_ICON "..\src\Earshot.Cli\favicon.ico"
!define MUI_UNICON "..\src\Earshot.Cli\favicon.ico"
!define MUI_ABORTWARNING
!define MUI_UNABORTWARNING

; No folder page: %LOCALAPPDATA%\Programs\Earshot suits everyone (and /D= still picks another folder).
!define MUI_WELCOMEPAGE_TEXT "$(WelcomeText)"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TEXT "$(FinishText)"
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "$(LaunchText)"
!define MUI_FINISHPAGE_RUN_FUNCTION Launch
!define MUI_FINISHPAGE_SHOWREADME
!define MUI_FINISHPAGE_SHOWREADME_TEXT "$(ManualText)"
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION OpenManual
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_COMPONENTS
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "PortugueseBR"
!insertmacro MUI_LANGUAGE "Spanish"

LangString WelcomeText ${LANG_ENGLISH} "This installs ${APP} ${VERSION}, which records your online meetings and transcribes them on this computer.$\r$\n$\r$\nNo administrator rights are needed. If ${APP} is open, it is closed while it is updated and opened again at the end; a meeting being recorded is kept and transcribed afterwards."
LangString WelcomeText ${LANG_PORTUGUESEBR} "Isto instala o ${APP} ${VERSION}, que grava suas reuniões online e as transcreve neste computador.$\r$\n$\r$\nNão precisa de permissão de administrador. Se o ${APP} estiver aberto, ele é fechado durante a atualização e aberto de novo no fim; uma reunião sendo gravada é guardada e transcrita depois."
LangString WelcomeText ${LANG_SPANISH} "Esto instala ${APP} ${VERSION}, que graba tus reuniones en línea y las transcribe en este equipo.$\r$\n$\r$\nNo necesita permisos de administrador. Si ${APP} está abierto, se cierra mientras se actualiza y se abre de nuevo al final; una reunión que se esté grabando se guarda y se transcribe después."
; Short: the page cuts what does not fit above its two boxes.
LangString FinishText ${LANG_ENGLISH} "${APP} is installed.$\r$\n$\r$\nThe first time it opens, three quick steps prepare it and the speech recognition is downloaded (about 1 GB, only once)."
LangString FinishText ${LANG_PORTUGUESEBR} "O ${APP} está instalado.$\r$\n$\r$\nNa primeira vez que abrir, três passos rápidos preparam tudo e o reconhecimento de fala é baixado (cerca de 1 GB, só uma vez)."
LangString FinishText ${LANG_SPANISH} "${APP} está instalado.$\r$\n$\r$\nLa primera vez que se abra, tres pasos rápidos lo preparan todo y se descarga el reconocimiento de voz (cerca de 1 GB, solo una vez)."
LangString LaunchText ${LANG_ENGLISH} "Open ${APP}"
LangString LaunchText ${LANG_PORTUGUESEBR} "Abrir o ${APP}"
LangString LaunchText ${LANG_SPANISH} "Abrir ${APP}"
LangString ManualText ${LANG_ENGLISH} "Read the user guide"
LangString ManualText ${LANG_PORTUGUESEBR} "Ler o manual de uso"
LangString ManualText ${LANG_SPANISH} "Leer el manual de uso"
LangString ManualName ${LANG_ENGLISH} "${APP} user guide"
LangString ManualName ${LANG_PORTUGUESEBR} "Manual do ${APP}"
LangString ManualName ${LANG_SPANISH} "Manual de ${APP}"
LangString ManualUrl ${LANG_ENGLISH} "${REPO}/blob/main/docs/manual.md"
LangString ManualUrl ${LANG_PORTUGUESEBR} "${REPO}/blob/main/docs/manual.pt-BR.md"
LangString ManualUrl ${LANG_SPANISH} "${REPO}/blob/main/docs/manual.es.md"
LangString UninstallName ${LANG_ENGLISH} "Uninstall ${APP}"
LangString UninstallName ${LANG_PORTUGUESEBR} "Desinstalar o ${APP}"
LangString UninstallName ${LANG_SPANISH} "Desinstalar ${APP}"
LangString DataSection ${LANG_ENGLISH} "Also delete settings, models, voices and recordings"
LangString DataSection ${LANG_PORTUGUESEBR} "Apagar também configurações, modelos, vozes e gravações"
LangString DataSection ${LANG_SPANISH} "Borrar también la configuración, los modelos, las voces y las grabaciones"
LangString DataDescription ${LANG_ENGLISH} "Deletes ${APP}'s own folders (settings, downloaded models, known voices, logs and recordings kept in the default place). Your transcripts are never deleted."
LangString DataDescription ${LANG_PORTUGUESEBR} "Apaga as pastas do próprio ${APP} (configurações, modelos baixados, vozes conhecidas, logs e gravações no local padrão). Suas transcrições nunca são apagadas."
LangString DataDescription ${LANG_SPANISH} "Borra las carpetas propias de ${APP} (configuración, modelos descargados, voces conocidas, registros y grabaciones en el lugar predeterminado). Tus transcripciones nunca se borran."

Var WasRunning

; Stops the Earshot of this installation (it finishes the current recording first). $0 = 1 when it was running.
!macro StopEarshot UN
  StrCpy $0 0
  ${If} ${FileExists} "$INSTDIR\earshot.exe"
    nsExec::ExecToStack '"$INSTDIR\earshot.exe" stop'
    Pop $1
    Pop $2
    ${${UN}StrStr} $3 $2 "stopped"
    ${If} $3 != ""
      StrCpy $0 1
    ${EndIf}
  ${EndIf}
!macroend

; Adds or removes the install folder in the user's PATH, so "earshot ..." works in any new terminal. Done by
; path.ps1: NSIS strings are cut at 1024 characters, which would truncate a long PATH.
!macro UserPath ACTION
  InitPluginsDir
  File "/oname=$PLUGINSDIR\path.ps1" "path.ps1"
  nsExec::Exec '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$PLUGINSDIR\path.ps1" ${ACTION} "$INSTDIR" "${ENV_KEY}"'
  Pop $0
  SendMessage ${HWND_BROADCAST} ${WM_SETTINGCHANGE} 0 "STR:Environment" /TIMEOUT=5000
!macroend

Section "-Install"
  SetOutPath "$INSTDIR"
  !insertmacro StopEarshot ""
  StrCpy $WasRunning $0

  ; A Windows executable can be renamed while it runs: if Earshot is still finishing, it takes the new
  ; version at its next start (and deletes the old one, as after "earshot update").
  Delete "$INSTDIR\earshot.exe.old"
  Rename "$INSTDIR\earshot.exe" "$INSTDIR\earshot.exe.old"
  File "/oname=earshot.exe" "${EXE}"
!ifdef APPEXE
  ; An open app window keeps running the old version and reopens itself as the new one.
  Delete "$INSTDIR\earshot-app.exe.old"
  Rename "$INSTDIR\earshot-app.exe" "$INSTDIR\earshot-app.exe.old"
  File "/oname=earshot-app.exe" "${APPEXE}"
!endif
  WriteUninstaller "$INSTDIR\uninstall.exe"
  !insertmacro UserPath add

  CreateDirectory "$SMPROGRAMS\${APP}"
  ; Their names are in the language of the installer, which an update can bring in another one.
  Delete "$SMPROGRAMS\${APP}\*.lnk"
  Delete "$SMPROGRAMS\${APP}\*.url"
  CreateShortcut "$SMPROGRAMS\${APP}\${APP}.lnk" "$INSTDIR\${SHORTCUT_EXE}" "" "$INSTDIR\${SHORTCUT_EXE}" 0
  WriteINIStr "$SMPROGRAMS\${APP}\$(ManualName).url" "InternetShortcut" "URL" "$(ManualUrl)"
  CreateShortcut "$SMPROGRAMS\${APP}\$(UninstallName).lnk" "$INSTDIR\uninstall.exe"
  CreateShortcut "$DESKTOP\${APP}.lnk" "$INSTDIR\${SHORTCUT_EXE}" "" "$INSTDIR\${SHORTCUT_EXE}" 0

  WriteRegStr HKCU "${APP_PATHS_KEY}" "" "$INSTDIR\earshot.exe"
  WriteRegStr HKCU "${APP_PATHS_KEY}" "Path" "$INSTDIR"

  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "${APP}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "Earshot contributors"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\earshot.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "URLInfoAbout" "${REPO}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "EstimatedSize" "$0"

  ; A silent update puts back the Earshot it closed (the finish page offers it otherwise).
  ${If} ${Silent}
  ${AndIf} $WasRunning == 1
    Exec '"$INSTDIR\earshot.exe" run --background'
  ${EndIf}
SectionEnd

; Opens Earshot: the app (its own first-run setup, then the window); without the app, the command line's
; first-run setup when it was never configured, otherwise in the background (tray icon).
Function Launch
!ifdef APPEXE
  Exec '"$INSTDIR\earshot-app.exe"'
  Return
!endif
  ReadEnvStr $0 "EARSHOT_HOME"
  ${If} $0 == ""
    StrCpy $0 "$APPDATA\Earshot"
  ${EndIf}
  ${If} ${FileExists} "$0\config.json"
    Exec '"$INSTDIR\earshot.exe" run --background'
  ${Else}
    Exec '"$INSTDIR\earshot.exe"'
  ${EndIf}
FunctionEnd

Function OpenManual
  ExecShell "open" "$(ManualUrl)"
FunctionEnd

Section "-un.Program"
  !insertmacro StopEarshot "Un"
  ; While the folder still exists, so a short (8.3) or long spelling of it is recognized.
  !insertmacro UserPath remove

  ; Start with Windows: only the entry of this installation.
  ReadRegStr $0 HKCU "${RUN_KEY}" "${APP}"
  ${UnStrStr} $1 $0 "$INSTDIR\earshot.exe"
  ${If} $1 != ""
    DeleteRegValue HKCU "${RUN_KEY}" "${APP}"
  ${EndIf}

  ; The app window of this installation, if open (closing it never stops a recording).
  nsExec::Exec `"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command "Get-Process earshot-app -ErrorAction SilentlyContinue | Where-Object { $$_.Path -like '$INSTDIR\earshot-app.exe*' } | Stop-Process -Force"`
  Pop $0

  ; Claude and Codex no longer look for the meetings here (only the entries that point to this installation).
  nsExec::Exec '"$INSTDIR\earshot.exe" connect all --remove'
  Pop $0
  ; Nor do the agents keep Earshot's skill (one the user changed stays).
  nsExec::Exec '"$INSTDIR\earshot.exe" skill remove'
  Pop $0

  Delete "$INSTDIR\earshot.exe"
  Delete "$INSTDIR\earshot.exe.old*"
  Delete "$INSTDIR\earshot-app.exe"
  Delete "$INSTDIR\earshot-app.exe.old*"
  Delete "$INSTDIR\earshot-app.exe.new"
  Delete "$INSTDIR\uninstall.exe"
  RMDir "$INSTDIR"

  Delete "$SMPROGRAMS\${APP}\*.lnk"
  Delete "$SMPROGRAMS\${APP}\*.url"
  RMDir "$SMPROGRAMS\${APP}"
  Delete "$DESKTOP\${APP}.lnk"
  DeleteRegKey HKCU "${APP_PATHS_KEY}"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
SectionEnd

; Unticked by default (and in a silent uninstall). Transcripts are never deleted: they may be anywhere.
Section /o "un.$(DataSection)" SecData
  ReadEnvStr $0 "EARSHOT_HOME"
  ${If} $0 != ""
    RMDir /r "$0\models"
    RMDir /r "$0\recordings"
    RMDir /r "$0\logs"
    RMDir /r "$0\updates"
    Delete "$0\*.json"
  ${Else}
    RMDir /r "$LOCALAPPDATA\Earshot\models"
    RMDir /r "$LOCALAPPDATA\Earshot\recordings"
    RMDir /r "$LOCALAPPDATA\Earshot\logs"
    RMDir /r "$LOCALAPPDATA\Earshot\updates"
    Delete "$LOCALAPPDATA\Earshot\*.json"
    RMDir "$LOCALAPPDATA\Earshot"
    Delete "$APPDATA\Earshot\*.json"
    RMDir "$APPDATA\Earshot"
  ${EndIf}
SectionEnd

; "uninstall.exe /S /DELETEDATA" ticks the box above (for a silent uninstall).
Function un.onInit
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/DELETEDATA" $1
  ${IfNot} ${Errors}
    !insertmacro SelectSection ${SecData}
  ${EndIf}
FunctionEnd

!insertmacro MUI_UNFUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecData} "$(DataDescription)"
!insertmacro MUI_UNFUNCTION_DESCRIPTION_END
