; 가벼운 캡처 설치 프로그램 (NSIS 3, 유니코드)
; makensis -INPUTCHARSET UTF8 -DVER=1.0.0 -DSRC=<LiteCapture.exe·app.ico가 있는 폴더> -DOUT=<결과 exe> installer.nsi
; 관리자 권한 없이 사용자 폴더(%LOCALAPPDATA%\Programs\LiteCapture)에 설치 → 앱이 스스로 업데이트할 수 있음

Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"

!ifndef VER
  !define VER "1.0.0"
!endif
!ifndef SRC
  !define SRC "."
!endif
!ifndef OUT
  !define OUT "LiteCapture_Setup.exe"
!endif
!define UNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\LiteCapture"

Name "가벼운 캡처"
Caption "가벼운 캡처 v${VER} 설치"
OutFile "${OUT}"
InstallDir "$LOCALAPPDATA\Programs\LiteCapture"
InstallDirRegKey HKCU "Software\LiteCapture" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "가벼운 캡처 (LiteCapture) v${VER}"
ShowInstDetails nevershow
ShowUninstDetails nevershow

!define MUI_ICON "${SRC}\app.ico"
!define MUI_UNICON "${SRC}\app.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "가벼운 캡처 v${VER} 설치"
!define MUI_WELCOMEPAGE_TEXT "화면 영역과 스크롤되는 문서 전체를 캡처하고, 도형과 글자로 표시하는 프로그램을 이 PC에 설치합니다.$\r$\n$\r$\n관리자 권한 없이 내 사용자 폴더에 설치되며, 새 버전이 GitHub에 나오면 프로그램이 스스로 업데이트합니다.$\r$\n$\r$\n설치한 뒤에는 작업 표시줄 오른쪽 아래에서 실행되며, Ctrl+Alt+1(영역), Ctrl+Alt+2(문서 전체)로 캡처합니다."
!define MUI_FINISHPAGE_RUN "$INSTDIR\LiteCapture.exe"
!define MUI_FINISHPAGE_RUN_TEXT "가벼운 캡처 실행"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Korean"

VIProductVersion "${VER}.0"
VIAddVersionKey /LANG=${LANG_KOREAN} "ProductName" "가벼운 캡처 (LiteCapture)"
VIAddVersionKey /LANG=${LANG_KOREAN} "FileDescription" "가벼운 캡처 설치"
VIAddVersionKey /LANG=${LANG_KOREAN} "FileVersion" "${VER}"
VIAddVersionKey /LANG=${LANG_KOREAN} "ProductVersion" "${VER}"
VIAddVersionKey /LANG=${LANG_KOREAN} "LegalCopyright" "© 2026 jkwoo"

Section "가벼운 캡처 (필수)" SecMain
  SectionIn RO
  SetOutPath "$INSTDIR"
  ; 켜져 있으면 끝내 달라고 알림 (저장하지 않은 표시가 있으면 프로그램이 먼저 물어봄)
  IfFileExists "$INSTDIR\LiteCapture.exe" 0 +2
    ExecWait '"$INSTDIR\LiteCapture.exe" /quit'
  ; 그래도 켜져 있으면 옛 exe는 이름만 바꿔 둠 (다음에 켤 때 프로그램이 지움)
  Delete "$INSTDIR\LiteCapture.old.exe"
  IfFileExists "$INSTDIR\LiteCapture.exe" 0 +2
    Rename "$INSTDIR\LiteCapture.exe" "$INSTDIR\LiteCapture.old.exe"
  File "${SRC}\LiteCapture.exe"
  WriteUninstaller "$INSTDIR\uninstall.exe"
  CreateShortcut "$SMPROGRAMS\가벼운 캡처.lnk" "$INSTDIR\LiteCapture.exe" "" "$INSTDIR\LiteCapture.exe" 0
  WriteRegStr HKCU "Software\LiteCapture" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "${UNKEY}" "DisplayName" "가벼운 캡처 (LiteCapture)"
  WriteRegStr HKCU "${UNKEY}" "DisplayVersion" "${VER}"
  WriteRegStr HKCU "${UNKEY}" "Publisher" "jkwoo"
  WriteRegStr HKCU "${UNKEY}" "DisplayIcon" "$INSTDIR\LiteCapture.exe"
  WriteRegStr HKCU "${UNKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNKEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKCU "${UNKEY}" "QuietUninstallString" '"$INSTDIR\uninstall.exe" /S'
  WriteRegStr HKCU "${UNKEY}" "URLInfoAbout" "https://github.com/todayplus/LiteCapture"
  WriteRegDWORD HKCU "${UNKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNKEY}" "EstimatedSize" "$0"
SectionEnd

Section "바탕화면 바로가기" SecDesktop
  CreateShortcut "$DESKTOP\가벼운 캡처.lnk" "$INSTDIR\LiteCapture.exe" "" "$INSTDIR\LiteCapture.exe" 0
SectionEnd

Section "윈도우를 켤 때 자동 실행" SecRun
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "LiteCapture" '"$INSTDIR\LiteCapture.exe" /tray'
SectionEnd

LangString DESC_RUN ${LANG_KOREAN} "PC를 켜면 바로 단축키로 캡처할 수 있습니다"
LangString DESC_MAIN ${LANG_KOREAN} "프로그램과 시작 메뉴 바로가기"
LangString DESC_DESK ${LANG_KOREAN} "바탕화면에 바로가기를 만듭니다"
!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} $(DESC_MAIN)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} $(DESC_DESK)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecRun} $(DESC_RUN)
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
  ExecWait '"$INSTDIR\LiteCapture.exe" /quit'
  ; 방금 끝난 프로그램의 파일은 잠시 지워지지 않을 수 있어 몇 번 더 해 봄
  StrCpy $0 0
  retry:
    Delete "$INSTDIR\LiteCapture.exe"
    IfFileExists "$INSTDIR\LiteCapture.exe" 0 gone
    IntOp $0 $0 + 1
    Sleep 500
    IntCmp $0 12 0 retry 0
    MessageBox MB_ICONEXCLAMATION|MB_OK "가벼운 캡처가 실행 중입니다. 작업 표시줄 오른쪽 아래 아이콘에서 끝낸 뒤 다시 지워 주세요." /SD IDOK
    Abort
  gone:
  Delete "$INSTDIR\LiteCapture.old*.exe"
  Delete "$INSTDIR\uninstall.exe"
  RMDir /r "$INSTDIR\~update"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\가벼운 캡처.lnk"
  Delete "$DESKTOP\가벼운 캡처.lnk"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "LiteCapture"
  DeleteRegKey HKCU "${UNKEY}"
  DeleteRegKey HKCU "Software\LiteCapture"
  ; 설정(%APPDATA%\LiteCapture)은 남김 — 다시 설치하면 그대로 이어짐
SectionEnd
