<img src="docs/icon.png" width="64" align="right" alt="">

# 가벼운 캡처 (LiteCapture)

Windows 10·11용 화면 캡처 앱입니다. 영역이나 **스크롤되는 문서 전체**를 캡처하고, 도형과 글자로 바로 표시합니다.

![편집 창](docs/editor.png)

## 내려받기

[Releases](../../releases/latest)에서 받습니다.

- **설치(권장)**: `LiteCapture_Setup.zip`의 압축을 풀고 `LiteCapture_Setup.exe`를 실행합니다. 관리자 권한이 필요 없고, 새 버전이 나오면 스스로 업데이트합니다.
- **설치 없이**: `LiteCapture.zip`의 압축을 풀고 `LiteCapture.exe`를 실행합니다.

Windows에 기본으로 들어 있는 .NET Framework 4로 동작합니다. 처음 실행할 때 "Windows의 PC 보호" 창이 뜨면 **추가 정보 → 실행**을 누르세요. 서명이 없는 개인용 프로그램이라 나오는 안내입니다.

## 기능

| 기능 | 기본 단축키 |
|---|---|
| 영역 캡처 (클릭하면 창 캡처) | Ctrl+Alt+1 |
| 문서 전체 캡처 (자동 스크롤) | Ctrl+Alt+2 |
| 전체 화면 캡처 | Ctrl+Alt+3 |

- 직사각형·타원·원·글자·화살표·지시선(도면부호)·번호·형광펜·모자이크, 자르기
- 8가지 색과 다른 색, 굵기·글자 크기, 옮기기·크기 바꾸기·되돌리기
- 캡처하면 바로 클립보드에 복사, PNG·JPG·PDF(A4로 나눔) 저장, 글자 인식, 화면에 고정, 이번에 찍은 캡처 목록
- 문서 전체 캡처: 붙박이 머리글·바닥글은 한 번만, 스크롤 막대는 잘라 냄

자세한 사용법은 앱의 트레이 메뉴 → 사용설명서([docs/manual.html](docs/manual.html))에 있습니다.

## 새 버전 내기

1. `src/Program.cs`의 버전 세 곳, `docs/manual.html`의 버전 표시, `RELEASE_NOTES.md`를 고칩니다.
2. `main`에 올리면 GitHub Actions가 윈도우에서 빌드·시험하고, 통과하면 릴리스를 자동으로 만듭니다.
3. 설치된 앱이 최신 릴리스의 `LiteCapture.zip`을 받아 스스로 바꿉니다. **저장소가 공개여야** 앱이 릴리스를 볼 수 있습니다.

## 직접 빌드

`build.bat`을 더블클릭하면 Windows에 있는 C# 컴파일러로 `LiteCapture.exe`가 만들어집니다.

## 데이터 위치

`%APPDATA%\LiteCapture` — `settings.ini`, `error.log`. 캡처한 그림은 밖으로 보내지 않습니다.

## 버전 기록

| 버전 | 날짜 | 내용 |
|---|---|---|
| 1.1.0 | 2026-12-31 | 번호·화살표·지시선, 모자이크, PDF 저장, 형광펜·자르기, 글자 인식, 화면에 고정 |
| 1.0.0 | 2026-12-31 | 첫 버전 |

---

© 2026 jkwoo. All rights reserved. 이 프로그램은 있는 그대로 제공되며, 사용으로 생긴 문제에 대해 책임지지 않습니다.
