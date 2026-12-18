# MoleShell 설치 프로그램

[RS Installer Studio](https://github.com/pnpcrow/rs-installer) 0.11.1로 만드는 Windows x64용 설치 마법사입니다. 현재 사용자에게만 설치하며 기본 위치는 `%LOCALAPPDATA%\Programs\MoleShell`입니다. 앱과 설치 화면 모두 Microsoft Edge WebView2 런타임이 필요합니다.

`MoleShell-Setup-x64.exe` 한 파일로 한국어, [English](preview-en.png), [日本語](preview-ja.png)를 모두 지원합니다. 첫 화면 오른쪽 위에서 언어를 바꾸면 안내와 버튼이 바로 바뀝니다. 기존 버전이 있으면 업데이트나 복구를 선택하는 화면에서 바꿀 수 있습니다.

- 처음 설치할 때는 Windows 표시 언어를 따릅니다. 지원하지 않는 언어에서는 영어로 시작합니다.
- 업데이트와 복구에서는 이전에 설치할 때 저장한 언어를 우선 사용합니다.
- 실행할 때 `MoleShell-Setup-x64.exe --language ja`처럼 `ko`, `en`, `ja` 중 하나를 지정하면 해당 언어로 고정되어 선택 메뉴가 숨겨집니다.
- 앱의 표시 언어는 [앱 설정](../README.md#표시-언어)에서 별도로 선택합니다. Windows 자체 대화상자와 진단 로그 일부에는 다른 언어가 표시될 수 있습니다.

![몰쉘의 여성 캐릭터와 라벤더색 시작 버튼이 있는 설치 화면](preview.png)

## 실행 중인 몰쉘 종료와 재시작

업데이트·복구·재설치·다운그레이드 시 [설치 내용 확인 화면](preview-review.png)에서 종료 경고를 읽고 작업을 저장하세요. 진행하면 설치 프로그램이 기존 설치 기록과 일치하는 실행 파일에 정상 종료를 요청합니다. **15초 뒤에도 실행 중이면 강제 종료하므로 저장하지 않은 작업을 잃을 수 있고, 터미널 세션과 SSH 터널이 끊깁니다.** 몰쉘 0.2.0은 창을 닫으면 트레이로 숨습니다. 정상 종료하려면 진행 전에 트레이에서 **몰쉘 종료**를 선택하세요.

설치 프로그램이 앱을 종료하고 설치된 `MoleShell.exe`를 확인하면 [완료 화면](preview-restart.png)에 **앱 다시 시작**이 기본으로 선택됩니다. 선택한 채로 **닫기**를 누르면 앱을 한 번 실행합니다. 종료된 터미널 세션은 복원되지 않습니다. 새 설치 또는 앱을 미리 종료한 경우에는 재시작 선택란이 나타나지 않습니다.

- 같은 버전에서 새 설치 프로그램을 등록하려면 **재설치**를 선택하세요. **복구**는 누락된 파일만 복원하고 기존 유지 관리용 설치 프로그램을 유지합니다.
- 일반 `--silent` 실행은 경고와 완료 화면 없이 종료 정책을 적용하며 앱을 다시 실행하지 않습니다. 사용자가 작업을 저장하고 세션을 종료한 뒤 실행하세요.
- `--autoupdate`는 더 높은 버전에서만 사용할 수 있습니다. 별도 확인 창에서 같은 경고를 표시하며 동의 후 진행합니다. 공지 확인이 필요해 `--autoupdate --silent` 조합은 중단됩니다.

## 만들기

처음 빌드할 때는 아래 표의 첫 번째 명령을 사용하세요. 설치 스크립트는 `artifacts\publish\MoleShell.exe`와 같은 폴더의 모든 파일 및 하위 폴더를 포함합니다. 설치 그림과 아이콘은 `assets\mascot.png`, `assets\MoleShell.ico`에서 가져옵니다.

| 작업 | 저장소 루트에서 실행할 명령 |
| --- | --- |
| 앱 빌드, 통합 테스트, 게시, 설치 파일 생성 및 설치 계획 검사 | `.\scripts\build.ps1 -Test -Installer` |
| 이미 게시한 앱으로 설치 파일 재생성 및 설치 계획 검사 | `.\installer\build.ps1 -Test` |

결과물은 `artifacts\MoleShell-Setup-x64.exe`와 `artifacts\MoleShell-Setup-x64.exe.sha256`입니다.

`-Rsi` 인수, `RSI_EXE` 환경 변수, 이웃 저장소의 `..\rs-installer\target\release\rsi.exe`, PATH의 `rsi.exe` 순으로 도구를 찾습니다. 빌드에는 PowerShell 7을 권장합니다. 패키지를 처음 만들 때는 Windows PowerShell 5.1과 .NET Framework 4.8을 사용해 로컬 개발용 인증서를 생성합니다.

스크립트는 `rsi language --import`로 번역을 병합하고 `--export`로 내보내 누락된 문구와 `{name}` 같은 변수의 불일치를 검사합니다. 빌드 후에는 서명 인증서 지문, SHA-256, 내장 언어와 선택 메뉴 설정을 확인합니다. `-Test`를 지정하면 `ko-KR`, `en-US`, `ja-JP`로 설치 계획을 생성해 번역과 설치 동작, 경로, 권한, 레지스트리, 바로가기를 대조합니다. 서명된 파일의 재시작 대상과 강제 종료 설정, 언어별 경고의 대기 시간도 검사합니다. 설치 계획 검사는 실행 중인 앱을 종료하거나 파일을 설치하지 않습니다.

- [installer.ko.json](installer.ko.json)에서 버전과 공통 설정, 한국어 문구를 관리합니다. 영어는 [strings.en.json](strings.en.json)과 마법사 기본 문구를 사용합니다. [strings.ja.json](strings.ja.json)에는 일본어 공통 문구와 몰쉘 전용 문구가 모두 들어 있습니다.
- `installer\installer.json`과 `installer\.inputs`는 빌드 중에만 존재합니다. 다른 빌드가 진행 중이거나 이 경로가 이미 있으면 덮어쓰지 않고 중단합니다. 강제 종료 후 파일이 남았다면 이전 빌드의 임시 파일인지 확인한 뒤 정리하세요.
- 기존 언어별 설치 파일과 같은 앱 ID와 서명 키를 사용합니다. `installer\.rs-installer`에 보관되는 개발용 서명 키는 커밋하거나 배포하지 마세요. 같은 사용자가 이 키를 유지해야 후속 빌드로 기존 설치를 업데이트할 수 있습니다.
- 개발용 자체 서명은 Windows에서 신뢰되지 않을 수 있습니다. 정식 배포용 인증서는 [RS Installer 서명 안내](https://github.com/pnpcrow/rs-installer/blob/main/docs/signing.md)에 따라 설정하세요.

## GitHub Releases에 게시하기

v0.2.0부터 새 버전마다 `vX.Y.Z` 태그로 [GitHub Releases](https://github.com/pnpcrow/MoleShell/releases)에 설치 파일과 SHA-256 파일을 함께 게시합니다. 서명 키는 빌드하는 Windows PC에 보관합니다.

1. 앱 프로젝트, `package.json`과 잠금 파일, `installer.ko.json`의 버전을 맞추고 [릴리스 노트](../docs/releases/v0.2.0.md)를 참고해 `docs/releases/vX.Y.Z.md`를 작성합니다.
2. 변경 사항을 커밋하고 `main`에 푸시합니다. GitHub CLI에 저장소 쓰기 권한이 있는 계정으로 로그인합니다.
3. 서명용 PC의 저장소 루트에서 PowerShell 7로 `.\scripts\release.ps1 -Build`를 실행합니다. 기본적으로 이웃 저장소 `..\rs-installer`의 소스를 Cargo로 빌드하며 컴파일러에 기록되는 사용자 폴더 경로를 치환합니다. 이미 준비한 도구가 있다면 `-Rsi`로 지정할 수 있습니다. 앱 통합 테스트와 패키징이 끝나면 버전, 서명 인증서 지문, 설치 파일 해시, 원격 커밋과 태그를 확인합니다.
4. 설치 화면을 확인한 뒤 `.\scripts\release.ps1 -Publish`로 게시합니다. 스크립트가 현재 커밋에 태그를 만들고 업로드된 두 파일의 해시를 대조합니다. 이미 있는 태그에는 덮어쓰지 않습니다.

`-Build -Publish`를 함께 지정하면 빌드부터 게시까지 순서대로 실행합니다. 일반 개발 빌드와 커밋은 릴리스를 게시하지 않습니다.

## 설치 전 확인

다음 두 명령은 앱을 설치하지 않고 서명 및 설치 계획을 확인합니다.

```powershell
$rsi = '..\rs-installer\target\release\rsi.exe'
$package = '.\artifacts\MoleShell-Setup-x64.exe'
& $rsi verify $package
& $rsi plan $package --language ja-JP
```

계획에는 사용자 범위(`scope: user`), 일반 권한(`requires_admin: false`), 시작 메뉴 바로가기와 `HKCU\Software\Classes\moleshell` 아래의 URI 처리기 값 4개가 표시됩니다. 등록 명령은 `"{directory}\MoleShell.exe" "%1"`입니다. 같은 URI 처리기가 이미 다른 경로에 등록되어 있다면 충돌 여부를 먼저 확인하세요.

## 설치와 제거 확인

테스트용 Windows 사용자 계정에서 다음 순서로 확인할 수 있습니다.

1. 첫 화면에서 한국어, 영어, 일본어로 전환한 뒤 설치 경로, 바로가기, URI 등록 안내가 선택한 언어로 표시되는지 확인합니다. 완료 화면에서 바탕화면 아이콘 생성 여부를 선택합니다.
2. 설치 파일을 다시 열어 직전에 선택한 언어로 복구 화면이 열리는지 확인한 다음 취소합니다.
3. 시작 메뉴에서 MoleShell을 엽니다. 테스트용 프로필의 시작 이벤트를 `demo.start`로 설정하고 실행 창에서 `moleshell://event/demo.start`를 열어 연결된 탭이 시작되는지 확인합니다.
4. 창을 닫은 뒤 트레이 아이콘을 한 번 눌러 같은 세션이 열리는지 확인합니다.
5. 로그인 시 자동 시작을 켰다면 **앱 설정에서 먼저 끕니다.** 트레이에서 몰쉘을 완전히 종료한 다음 Windows 설정의 설치된 앱 목록에서 제거합니다. 시작 메뉴 바로가기와 URI 실행 명령이 제거되었는지 확인합니다.

설치 프로그램은 직접 등록한 값만 관리합니다. 앱이 나중에 만든 자동 시작 값(`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`의 `MoleShell`)과 설치 폴더 밖의 사용자 설정은 제거 후에도 남을 수 있습니다.
