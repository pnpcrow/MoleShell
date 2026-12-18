# MoleShell · 몰쉘

[Windows x64 설치 파일 다운로드](https://github.com/pnpcrow/MoleShell/releases/latest/download/MoleShell-Setup-x64.exe) · [릴리스 노트 및 SHA-256](https://github.com/pnpcrow/MoleShell/releases/latest) · [English](docs/languages.md#english) · [日本語](docs/languages.md#日本語)

PowerShell과 CMD를 한 창의 탭으로 실행하는 Windows 트레이 터미널입니다. 자주 쓰는 명령을 프로필에 저장하고 로그인, 앱 실행 또는 외부 이벤트에 맞춰 세션을 열고 닫을 수 있습니다.

![몰쉘 시작 화면](docs/home.png)

## 시작하기

1. Windows 10/11 x64에서 `MoleShell-Setup-x64.exe`를 실행합니다. [첫 화면](installer/preview.png) 오른쪽 위에서 **한국어 · English · 日本語** 중 설치 언어를 선택할 수 있습니다. .NET 런타임이 포함되어 있으며 [Microsoft Edge WebView2 런타임](https://developer.microsoft.com/microsoft-edge/webview2/)이 필요합니다. 기본 설치 위치는 `%LOCALAPPDATA%\Programs\MoleShell`입니다.
2. 시작 메뉴에서 **MoleShell**을 열고 **PowerShell** 또는 **명령 프롬프트**를 누릅니다. 자동 선택은 PowerShell 7을 먼저 찾고, 없으면 Windows PowerShell을 사용합니다. 상단의 펼침 버튼으로 버전을 직접 고를 수도 있습니다.
3. 창의 닫기 버튼은 몰쉘을 트레이로 숨깁니다. 아이콘을 한 번 누르거나 앱을 다시 실행하면 같은 탭이 열립니다. **탭 닫기**는 해당 셸과 하위 프로그램을 종료합니다. 트레이 아이콘을 우클릭하고 **몰쉘 종료**를 선택하면 모든 세션이 종료됩니다.

**업데이트나 재설치 전에는 작업을 저장하세요.** 설치 프로그램이 실행 중인 몰쉘에 종료를 요청하고 15초 뒤에도 실행 중이면 강제 종료합니다. 터미널 세션과 SSH 터널이 끊깁니다. 미리 정상 종료하려면 트레이에서 **몰쉘 종료**를 선택하세요. 설치 프로그램이 몰쉘을 종료했다면 [완료 화면에서 다시 시작](installer/README.md#실행-중인-몰쉘-종료와-재시작)할 수 있습니다.

## 표시 언어

오른쪽 위 톱니바퀴 또는 `Ctrl+,`로 [설정](docs/settings.png)을 열고 **표시 언어**에서 한국어, English, 日本語 중 하나를 선택합니다. 기본값인 **Windows 설정 따르기**는 Windows 표시 언어를 사용하며, 지원하지 않는 언어에서는 영어로 표시됩니다.

변경 사항은 탭과 프로필, 트레이 메뉴, 몰쉘 알림에 바로 적용됩니다. 실행 중인 셸과 입력 중인 명령은 유지됩니다. 언어 선택은 `%LOCALAPPDATA%\MoleShell\language.txt`에 별도로 저장합니다. 셸 출력과 Windows 자체 대화상자의 일부 문구는 해당 프로그램과 운영체제의 언어를 따릅니다.

| 단축키 | 동작 |
| --- | --- |
| Ctrl+Shift+T | 새 PowerShell |
| Ctrl+Tab / Ctrl+Shift+Tab | 다음 탭 / 이전 탭 |
| Ctrl+Shift+W | 탭 닫기 |
| Ctrl+Shift+C / Ctrl+Shift+V | 터미널에서 복사 / 붙여넣기 |
| Ctrl+, | 설정 |

## SSH 터널을 프로필로 저장하기

**새 프로필 만들기**를 누르고 이름과 셸을 고릅니다. 다음은 로컬 포트 15432에서 `my-server`가 보는 `localhost:5432`까지 연결하는 예입니다. `my-server`를 실제 SSH 설정의 호스트 별칭 또는 `사용자@서버`로 바꾸세요.

```powershell
ssh -N -o ExitOnForwardFailure=yes -o ServerAliveInterval=30 -L 127.0.0.1:15432:localhost:5432 my-server
```

먼저 터미널에서 직접 실행해 서버 지문과 인증 절차를 확인하세요. 자동으로 연결하려면 키와 SSH 에이전트 등 해당 환경에서 무인 인증이 가능한 구성을 사용하세요. 암호를 입력해야 하면 트레이에서 탭을 열어 입력할 수 있습니다. 프로필 명령은 `%LOCALAPPDATA%\MoleShell\profiles.json`과 직전 저장본 `profiles.json.bak`에 평문으로 저장되므로 암호나 비밀 키를 넣지 마세요.

- **로그인과 함께 실행**하려면 설정에서 **Windows 로그인 시 트레이에서 시작**을 켜고, 프로필의 **몰쉘을 시작할 때 실행**도 켭니다. 첫 옵션은 몰쉘을 실행하고 두 번째 옵션은 해당 세션을 엽니다. 로그인 전에는 실행되지 않습니다.
- **앱에 연결**하려면 감시할 앱에 `Code.exe` 또는 전체 경로를 지정합니다. 전체 경로를 선택하면 이름이 같은 다른 프로그램을 구분할 수 있습니다. 이미 실행 중인 앱도 감지하며, **해당 앱이 모두 닫히면 세션 종료**를 켜면 마지막 인스턴스가 사라질 때 종료합니다. 같은 Windows 로그인 세션을 약 1초마다 확인하므로 매우 짧은 실행은 놓칠 수 있습니다.
- **직접 실행**하려면 저장한 프로필을 누릅니다. 프로필의 자동 실행을 꺼도 직접 실행할 수 있습니다. 새 설정은 다음 실행부터 적용되며 기존 셸을 즉시 교체하지 않습니다.

여러 조건이 동시에 맞아도 한 프로필의 실행 중 탭은 하나만 유지합니다. 시간을 정해 종료하지 않습니다. SSH 자체가 끊어지거나 명령이 끝나면 종료 코드가 표시되며 **다시 실행**으로 새 세션을 엽니다. 자동 재연결은 명령에서 별도로 구성해야 합니다. 명령을 비우면 대화형 셸이 열립니다.

[프로필 편집 화면](docs/editor.png) · [탭 화면 예시](docs/terminal.png) · [OpenSSH 포트 전달 옵션](https://man.openbsd.org/ssh.1) · [연결 유지 옵션](https://man.openbsd.org/ssh_config.5)

## Antigravity와 함께 Multigravity Gateway 실행하기

아래처럼 프로필을 설정하면 Antigravity를 열 때 몰쉘이 새 탭에서 Multigravity Gateway(`mgy`)를 자동으로 실행합니다. 마지막 `Antigravity.exe` 프로세스가 종료되면 해당 탭도 닫힙니다.

![Antigravity를 실행하자 몰쉘에 Multigravity Gateway 탭이 자동으로 열리고, Antigravity를 닫자 세션이 종료되는 모습](docs/mgy-demo.gif)

*몰쉘의 실제 화면을 사용한 시뮬레이션입니다. 왼쪽의 Antigravity 창과 터미널 출력은 동작을 설명하기 위한 예시입니다.*

### 프로필 설정

먼저 PowerShell에서 `mgy` 명령을 실행할 수 있는지 확인하세요. 몰쉘에서 **새 프로필 만들기**를 열고 **실행 명령**에 `mgy`, **다음 앱이 실행되면 시작**에 `Antigravity.exe`를 입력합니다. **해당 앱이 모두 닫히면 세션 종료**를 켜고 **저장**합니다. 시작·종료 이벤트는 비워 두세요.

<p align="center">
  <a href="docs/mgy-profile.png"><img src="docs/mgy-profile.png" width="540" alt="몰쉘 새 프로필 화면. 실행 명령은 mgy, 감시할 앱은 Antigravity.exe이며 해당 앱이 모두 닫히면 세션 종료가 켜져 있습니다."></a>
</p>

<details>
<summary>프로필 설정값을 표로 보기</summary>

| 설정 항목 | 값 |
| --- | --- |
| 프로필 이름 | Multigravity Gateway |
| 셸 | PowerShell (자동 선택) |
| 실행 명령 | `mgy` |
| 자동 실행 → 사용 | 켜기 |
| 몰쉘을 시작할 때 실행 | 끄기 |
| 다음 앱이 실행되면 시작 | `Antigravity.exe` |
| 해당 앱이 모두 닫히면 세션 종료 | 켜기 |

</details>

몰쉘을 트레이에 두어도 같은 규칙이 적용됩니다. Antigravity 창을 여러 개 열어도 `mgy` 세션은 하나만 실행됩니다. 창을 모두 닫은 뒤에도 `Antigravity.exe`가 백그라운드에 남아 있으면 프로세스가 끝날 때까지 세션이 유지됩니다.

## 외부 이벤트 호출

예를 들어 프로필의 **시작 이벤트**에 `work.start`, **종료 이벤트**에 `work.stop`을 저장합니다. 두 호출 방식은 같은 이벤트를 전달합니다. 아래 명령 중 필요한 한 줄을 실행하면 됩니다.

```powershell
& "$env:LOCALAPPDATA\Programs\MoleShell\MoleShell.exe" --event work.start
& "$env:LOCALAPPDATA\Programs\MoleShell\MoleShell.exe" --event work.stop
Start-Process 'moleshell://event/work.start'
Start-Process 'moleshell://event/work.stop'
```

설치 프로그램은 현재 계정에 URI 처리기를 등록합니다. 게시 폴더에서 직접 실행하는 경우에는 EXE 인자를 쓰세요. 인자 없이 실행하면 창이 표시되고, `--background`를 쓰면 트레이에서 시작합니다. 실행 중인 인스턴스가 있으면 요청만 전달합니다. 새로 시작하는 경우에는 몰쉘 시작 조건도 적용됩니다.

이벤트 이름은 영문자나 숫자로 시작하는 1~64자의 영문자·숫자·점·하이픈·밑줄 조합입니다. 대소문자를 구별하지 않습니다. URI로 명령이나 파일 경로를 받지 않습니다. 이벤트 이름을 아는 다른 앱과 웹사이트도 호출을 시도할 수 있으므로 의도한 자동화만 연결하세요. 같은 이벤트 이름을 여러 프로필에 설정하면 각 프로필이 반응합니다.

## 개발과 검증

Windows x64, .NET 8 SDK, Node.js 22 이상, npm 및 WebView2가 필요합니다. 개발 중에는 아래처럼 실행합니다.

```powershell
npm ci
npm run build
dotnet run --project src/MoleShell
```

다음 명령은 UI를 빌드하고 Windows 통합 테스트 5종을 실행한 뒤, .NET 런타임이 포함된 앱을 게시하고 rs-installer 0.11.1로 다국어 설치 파일을 만듭니다. 마지막으로 세 언어의 설치 계획을 비교합니다. `-Installer`를 생략하면 rs-installer 없이도 게시 폴더까지 만들 수 있습니다.

```powershell
.\scripts\build.ps1 -Test -Installer
```

결과는 `artifacts\publish\MoleShell.exe`와 세 언어가 모두 포함된 `artifacts\MoleShell-Setup-x64.exe`입니다. 설치 파일 옆에 SHA-256 확인용 `.sha256` 파일도 생성됩니다. 게시 폴더로 실행할 때는 해당 폴더 전체를 유지하세요. 설치 파일은 로컬 개발용 인증서로 서명되며 Windows에서 게시자 경고가 표시될 수 있습니다. 제거 전에는 앱 설정에서 로그인 자동 시작을 끄고 트레이에서 종료하세요.

실제 셸, 하위 프로세스 정리, 이벤트 전달, 앱 감시, 트레이 상태의 세션 유지와 WebView2 탭 동작을 시험합니다. 문서의 터미널 화면은 실제 PowerShell에서 출력한 데모입니다. 화면을 다시 캡처하려면 `dotnet run --project tests/ViewSmoke -c Release -- --screenshots artifacts/screenshots`를 실행하세요.

v0.2.0부터 새 버전을 배포할 때는 [GitHub Releases 게시 절차](installer/README.md#github-releases에-게시하기)에 따라 설치 파일과 체크섬을 함께 올립니다.

[Windows 터미널 구현 조사와 설계](docs/architecture.md) · [rs-installer 빌드와 제거](installer/README.md) · [캐릭터 원화](assets/mascot.png) · [아이콘 원본](assets/icon.svg)
