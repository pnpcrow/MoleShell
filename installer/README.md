# MoleShell 설치 프로그램

[RS Installer Studio](https://github.com/pnpcrow/rs-installer) 0.10.1로 만드는 Windows x64용 설치 마법사입니다. 현재 사용자에게만 설치하며 기본 위치는 `%LOCALAPPDATA%\Programs\MoleShell`입니다. 앱과 설치 화면 모두 Microsoft Edge WebView2 런타임이 필요합니다.

설치 화면은 한국어가 기본이며 영어판도 만들 수 있습니다. RS Installer 0.10.1에서 지원하는 마법사 언어는 한국어와 영어입니다. 어느 설치 파일을 사용해도 앱에서 한국어, 영어, 일본어를 선택할 수 있습니다.

짙은 남색 배경에 밝은 라벤더 버튼과 로즈 핑크 포인트를 사용했습니다. 포스터 왼쪽에는 몰쉘의 여성 캐릭터가, 오른쪽에는 각 단계의 안내와 버튼이 표시됩니다.

![몰쉘의 여성 캐릭터와 라벤더색 시작 버튼이 있는 설치 화면](preview.png)

## 만들기

저장소 루트에서 앱을 먼저 게시하세요. 빌드 스크립트는 `artifacts\publish\MoleShell.exe`와 같은 폴더의 모든 파일 및 하위 폴더를 포함합니다. 설치 그림과 아이콘은 `assets\mascot.png`, `assets\MoleShell.ico`에서 가져옵니다.

| 설치 화면 | 빌드 명령 | 결과 파일 |
| --- | --- | --- |
| 한국어 | `.\installer\build.ps1` | `artifacts\MoleShell-Setup-x64.exe` |
| 영어 | `.\installer\build.ps1 -Language en` | `artifacts\MoleShell-Setup-x64-en.exe` |

`-Rsi` 인수, `RSI_EXE` 환경 변수, 이웃 저장소의 `..\rs-installer\target\release\rsi.exe`, PATH의 `rsi.exe` 순으로 도구를 찾습니다. PowerShell 5.1과 7에서 실행할 수 있습니다. 패키지를 처음 만들 때는 Windows PowerShell 5.1과 .NET Framework 4.8을 사용해 로컬 개발용 인증서를 생성합니다.

두 언어를 빌드할 때는 위 명령을 하나씩 실행하세요. 스크립트는 프로젝트 검사와 EXE 빌드 후 서명 인증서 지문, SHA-256, 설치 언어를 대조합니다. 빌드 과정에서는 앱을 설치하거나 실행하지 않습니다.

- [installer.ko.json](installer.ko.json)에서 버전과 공통 설정, 한국어 문구를 관리합니다. 영어 빌드 시 [strings.en.json](strings.en.json)에서 단계별 번역을 읽습니다.
- `installer\installer.json`과 `installer\.inputs`는 빌드 중에만 존재합니다. 다른 빌드가 진행 중이거나 이 경로가 이미 있으면 덮어쓰지 않고 중단합니다. 강제 종료 후 파일이 남았다면 이전 빌드의 임시 파일인지 확인한 뒤 정리하세요.
- 두 설치 파일은 동일한 앱 ID와 서명 키를 사용합니다. `installer\.rs-installer`에 보관되는 개발용 서명 키는 커밋하거나 배포하지 마세요. 같은 사용자가 이 키를 유지해야 후속 빌드로 기존 설치를 업데이트할 수 있습니다.
- 개발용 자체 서명은 Windows에서 신뢰되지 않을 수 있습니다. 정식 배포용 인증서는 [RS Installer 서명 안내](https://github.com/pnpcrow/rs-installer/blob/main/docs/signing.md)에 따라 설정하세요.

## 설치 전 확인

다음 두 명령은 앱을 설치하지 않고 서명 및 설치 계획을 확인합니다.

```powershell
$rsi = '..\rs-installer\target\release\rsi.exe'
$package = '.\artifacts\MoleShell-Setup-x64.exe'
& $rsi verify $package
& $rsi plan $package
```

계획에는 사용자 범위(`scope: user`), 일반 권한(`requires_admin: false`), 시작 메뉴 바로가기와 `HKCU\Software\Classes\moleshell` 아래의 URI 처리기 값 4개가 표시됩니다. 등록 명령은 `"{directory}\MoleShell.exe" "%1"`입니다. 같은 URI 처리기가 이미 다른 경로에 등록되어 있다면 충돌 여부를 먼저 확인하세요.

## 설치와 제거 확인

테스트용 Windows 사용자 계정에서 다음 순서로 확인할 수 있습니다.

1. 설치 프로그램을 실행하고 설치 경로, 바로가기, URI 등록 안내를 확인합니다. 완료 화면에서 바탕화면 아이콘 생성 여부를 선택합니다.
2. 시작 메뉴에서 MoleShell을 엽니다. 테스트용 프로필의 시작 이벤트를 `demo.start`로 설정하고 실행 창에서 `moleshell://event/demo.start`를 열어 연결된 탭이 시작되는지 확인합니다.
3. 창을 닫은 뒤 트레이 아이콘을 한 번 눌러 같은 세션이 열리는지 확인합니다.
4. 로그인 시 자동 시작을 켰다면 **앱 설정에서 먼저 끕니다.** 트레이에서 몰쉘을 완전히 종료한 다음 Windows 설정의 설치된 앱 목록에서 제거합니다. 시작 메뉴 바로가기와 URI 실행 명령이 제거되었는지 확인합니다.

설치 프로그램은 직접 등록한 값만 관리합니다. 앱이 나중에 만든 자동 시작 값(`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`의 `MoleShell`)과 설치 폴더 밖의 사용자 설정은 제거 후에도 남을 수 있습니다.
