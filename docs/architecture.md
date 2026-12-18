# Windows 터미널 구현 조사

## 실제 셸을 탭 안에서 실행하는 방법

| 후보 | 장점과 제약 |
| --- | --- |
| 표준 입출력 리디렉션 | 단발성 명령 결과를 수집하기 쉽다. 콘솔과 다른 동작을 하는 대화형 프로그램, 커서 이동, 화면 크기 처리가 문제다. |
| 외부 콘솔 창을 찾아 붙이기 | 콘솔 호스트와 창 수명, DPI, 포커스가 결합된다. 백그라운드 탭의 화면과 프로세스 관리를 분리하기 어렵다. |
| Windows ConPTY와 자체 화면 | 실제 셸이 Windows 콘솔에 연결된다. 호스트가 UTF-8 입출력, VT 시퀀스 해석, 창 크기와 종료를 맡는다. |

MoleShell은 [Windows Pseudoconsole](https://learn.microsoft.com/windows/console/pseudoconsoles)을 사용한다. [Microsoft의 세션 생성 절차](https://learn.microsoft.com/windows/console/creating-a-pseudoconsole-session)에 따라 양방향 파이프를 만들고 가상 콘솔을 연결한 다음 실제 pwsh.exe, powershell.exe 또는 cmd.exe를 실행한다. Windows 10 1809부터 ConPTY API가 제공된다. 배포 대상은 WebView2가 설치된 Windows 10/11 x64다.

- 탭 하나당 ConPTY와 Job Object를 하나씩 둔다. [Job Object](https://learn.microsoft.com/windows/win32/procthread/job-objects)를 통해 종료한 탭에서 실행하던 SSH 같은 하위 프로세스도 정리한다. 창을 숨기면 프로세스와 탭 모두 유지된다.
- 동기식 입출력을 서로 다른 스레드에서 처리한다. [ClosePseudoConsole](https://learn.microsoft.com/windows/console/closepseudoconsole)은 구버전 Windows에서 대기할 수 있으므로 UI 스레드에서 기다리지 않고 출력 파이프를 계속 비운다.
- WinForms가 트레이와 창을 관리한다. 로컬 WebView2 안에서 xterm.js가 VT 화면, 선택, 스크롤, 키 입력을 처리한다. [xterm.js의 흐름 제어 지침](https://xtermjs.org/docs/guides/flowcontrol/)에 맞춰 처리 대기 중인 출력과 스크롤 기록에 한도를 둔다.
- [WebView2 보안 지침](https://learn.microsoft.com/microsoft-edge/webview2/concepts/security)에 따라 로컬 UI만 허용하고 메시지 출처를 검사한다. 터미널 출력은 화면 데이터로만 취급한다. 외부 호출은 미리 등록한 이벤트 이름만 전달한다.

## 트리거와 실행 범위

현재 사용자 권한으로 동작한다. Windows 자동 시작은 [HKCU Run](https://learn.microsoft.com/windows/win32/setupapi/run-and-runonce-registry-keys)을 선택적으로 등록한다. 실행 시점은 로그인 후이며 Windows가 실행을 지연할 수 있다. 로그인 전 부팅 단계에서 터널이 필요한 경우 별도의 서비스와 계정 및 자격 증명 설계가 필요하다.

세션을 시작하는 조건은 합집합이다. 시작 이벤트가 중복돼도 같은 프로필의 실행 중 세션은 하나만 둔다. 종료 이벤트는 해당 프로필만 정리한다. 프로세스 감시는 같은 Windows 세션에서 처음 발견했을 때 시작하고 마지막 인스턴스가 사라졌을 때 종료한다. 짧게 실행되는 앱에는 명시적인 이벤트가 적합하다.

터널은 사용자가 등록한 명령이 살아 있는 동안 유지된다. 종료 시간을 강제하지 않으며 네트워크가 끊어져 SSH가 종료된 경우 재접속 정책은 해당 명령이 결정한다. 로그오프, PC 재시작, 앱 완전 종료 시 기존 프로세스는 정리된다.
