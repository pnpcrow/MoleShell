using System.Globalization;

namespace MoleShell;

/// <summary>
/// Process-wide display language for the single tray host. Read translations
/// when rendering, without changing thread cultures or child process settings.
/// </summary>
internal static class UiText
{
    public static string Language { get; private set; } = "auto";
    public static string Locale { get; private set; } = Resolve("auto", CultureInfo.CurrentUICulture);

    public static bool Supports(string language) => language is "auto" or "ko" or "en" or "ja";

    public static string Resolve(string language, CultureInfo uiCulture) =>
        (language == "auto" ? uiCulture.TwoLetterISOLanguageName : language) switch
        {
            "ko" => "ko",
            "ja" => "ja",
            _ => "en"
        };

    public static void Select(string language)
    {
        if (!Supports(language)) throw new ArgumentException(UnknownLanguage);
        Language = language;
        Locale = Resolve(language, CultureInfo.CurrentUICulture);
    }

    private static string Pick(string ko, string en, string ja) => Locale switch
    {
        "ko" => ko,
        "ja" => ja,
        _ => en
    };

    public static string UnknownLanguage => Pick("지원하지 않는 언어입니다.", "Unsupported language.", "対応していない言語です。");
    public static string LanguageSaveFailed => Pick(
        "언어 설정을 저장하지 못했습니다.", "Could not save the language setting.", "言語設定を保存できませんでした。");
    public static string Open => Pick("몰쉘 열기", "Open MoleShell", "MoleShell を開く");
    public static string NewPowerShell => Pick("새 PowerShell", "New PowerShell", "新しい PowerShell");
    public static string NewCmd => Pick("새 CMD", "New CMD", "新しい CMD");
    public static string Quit => Pick("몰쉘 종료", "Quit MoleShell", "MoleShell を終了");
    public static string Cancel => Pick("취소", "Cancel", "キャンセル");
    public static string Ok => Pick("확인", "OK", "OK");
    public static string Running(int count) => Pick(
        $"MoleShell · 세션 {count}개 실행 중", count == 1 ? "MoleShell · 1 session running" : $"MoleShell · {count} sessions running",
        $"MoleShell · {count} 件のセッションを実行中");
    public static string ConfirmQuit(int count) => Pick(
        $"실행 중인 세션 {count}개와 하위 프로그램을 모두 종료할까요?",
        count == 1 ? "End the running session and its child processes?" : $"End all {count} sessions and their child processes?",
        $"実行中の {count} 件のセッションと子プロセスをすべて終了しますか？");

    public static string Startup() => Pick("몰쉘 시작", "MoleShell startup", "MoleShell 起動時");
    public static string Manual() => Pick("직접 실행", "Manual", "手動起動");
    public static string Restart() => Pick("다시 실행", "Restart", "再起動");
    public static string Event(string name) => Pick("이벤트", "Event", "イベント") + " · " + name;
    public static string Exited(string name, int code) => Pick(
        $"{name} 세션 종료 · 코드 {code}", $"{name} exited with code {code}.", $"{name} が終了しました（終了コード {code}）。");
    public static string SessionFailed(string name) => Pick(
        $"{name} 실행 실패", $"Could not start {name}.", $"{name} を起動できませんでした。");
    public static string AppFailed => Pick(
        "몰쉘에서 오류가 발생했습니다.", "MoleShell encountered an error.", "MoleShell でエラーが発生しました。");
    public static string MonitorFailed => Pick("앱 감시 오류", "App monitoring failed.", "アプリの監視に失敗しました。");
    public static string LoadFailed => Pick(
        "프로필을 불러오지 못했습니다.", "Could not load your profiles.", "プロファイルを読み込めませんでした。");
    public static string ViewStopped => Pick(
        "화면 프로세스가 중단됐습니다.", "The window's rendering process stopped.", "画面の描画プロセスが停止しました。");
    public static string ResourcesMissing => Pick(
        "화면 리소스를 읽을 수 없습니다.", "Could not load the interface files.", "画面の表示に必要なファイルを読み込めませんでした。");
    public static string CheckRuntime => Pick(
        "WebView2 런타임과 앱 파일을 확인해 주세요.", "Check the WebView2 Runtime and application files.",
        "WebView2 ランタイムとアプリのファイルを確認してください。");
    public static string Reopen => Pick(
        "트레이 아이콘을 눌러 다시 열 수 있습니다.", "Click the tray icon to reopen the window.",
        "トレイアイコンをクリックすると、ウィンドウを再度開けます。");
    public static string Truncated => Pick(
        "[몰쉘] 출력이 많아 이전 기록 일부를 생략했습니다.", "[MoleShell] Output buffer full. Some earlier lines were omitted.",
        "[MoleShell] 出力が多いため、古い履歴の一部を省略しました。");
    public static string Paste => Pick("붙여넣기", "Paste", "貼り付け");
    public static string PasteTitle => Pick("터미널에 붙여넣기", "Paste into terminal", "ターミナルに貼り付け");
    public static string ConfirmPaste => Pick(
        "여러 줄 또는 제어 문자를 붙여넣으면 명령이 실행될 수 있습니다. 계속할까요?",
        "Pasting multiple lines or control characters may execute commands. Continue?",
        "複数行のテキストや制御文字を貼り付けると、コマンドが実行される場合があります。続けますか？");
    public static string PasteTooLong => Pick(
        "한 번에 25만 자 이하로 붙여넣어 주세요.", "Paste up to 250,000 characters at a time.",
        "一度に貼り付けられるのは 250,000 文字までです。");
    public static string ChooseDirectory => Pick("시작 폴더 선택", "Choose a starting folder", "開始フォルダーを選択");
    public static string ChooseProcess => Pick("감시할 앱 선택", "Choose an app to monitor", "監視するアプリを選択");
    public static string Executables => Pick("실행 파일", "Executables", "実行ファイル");
    public static string LoginPathTooLong => Pick(
        "자동 시작에 등록할 실행 파일 경로가 너무 깁니다.", "The executable path is too long to register for startup.",
        "実行ファイルのパスが長すぎるため、自動起動に登録できません。");
    public static string MissingUser => Pick(
        "Windows 사용자 ID를 찾을 수 없습니다.", "Could not find the Windows user ID.", "Windows ユーザー ID が見つかりません。");
    public static string AlreadyListening => Pick(
        "기본 인스턴스에서 한 번만 수신을 시작할 수 있습니다.", "Only the primary instance can start listening, and only once.",
        "受信を開始できるのはメインインスタンスで一度だけです。");
    public static string UnsupportedWindows => Pick(
        "ConPTY는 Windows 10 버전 1809 이상에서 지원됩니다.", "ConPTY requires Windows 10 version 1809 or later.",
        "ConPTY には Windows 10 バージョン 1809 以降が必要です。");
    public static string InputFull => Pick(
        "터미널 입력이 너무 많습니다. 잠시 후 더 작은 단위로 입력해 주세요.",
        "The terminal input buffer is full. Try again with less text.",
        "ターミナルの入力バッファーがいっぱいです。少し待ってから短く区切って入力してください。");

    public static string InvalidProfile => Pick(
        "프로필 내용을 확인해 주세요.", "Check the profile settings.", "プロファイルの設定を確認してください。");
    public static string InvalidProfileList => Pick(
        "프로필 목록을 읽을 수 없습니다.", "Could not read the profile list.", "プロファイル一覧を読み取れません。");
    public static string InvalidId => Pick(
        "프로필 ID가 잘못되었거나 중복되었습니다.", "Invalid or duplicate profile ID.", "プロファイル ID が無効か、重複しています。");
    public static string InvalidName => Pick(
        "프로필 이름은 1~80자로 입력해 주세요.", "Enter a profile name with 1–80 characters.",
        "プロファイル名は 1～80 文字で入力してください。");
    public static string InvalidShell => Pick("지원하지 않는 셸입니다.", "Unsupported shell.", "対応していないシェルです。");
    public static string IdenticalEvents => Pick(
        "시작 이벤트와 종료 이벤트는 서로 달라야 합니다.", "The start and stop events must be different.",
        "開始イベントと終了イベントには異なる名前を指定してください。");
    public static string InvalidCommand => Pick(
        "명령은 8,000자 이내로 입력해 주세요. 널 문자는 사용할 수 없습니다.",
        "Commands can contain up to 8,000 characters. Null characters are not allowed.",
        "コマンドは 8,000 文字以内で入力してください。ヌル文字は使用できません。");
    public static string MultilineCmd => Pick(
        "CMD 명령은 한 줄로 입력해 주세요.", "Enter the CMD command on one line.", "CMD コマンドは 1 行で入力してください。");
    public static string InvalidEvent => Pick(
        "이벤트 이름은 영문자나 숫자로 시작하는 1~64자의 영문자, 숫자, 점, 하이픈, 밑줄만 허용합니다.",
        "Use 1–64 characters. Start with A–Z, a–z or 0–9. Later characters may also include periods, hyphens and underscores.",
        "イベント名は半角英数字で始まる 1～64 文字で入力してください。半角英数字、ピリオド、ハイフン、アンダースコアが使えます。");
    public static string InvalidPath => Pick(
        "경로는 1,024자 이내여야 하며 올바른 문자만 허용합니다.", "Enter a valid path of up to 1,024 characters.",
        "有効なパスを 1,024 文字以内で入力してください。");
    public static string RelativeDirectory => Pick(
        "시작 폴더는 절대 경로로 입력해 주세요.", "Enter the full path to the starting folder.",
        "開始フォルダーは絶対パスで入力してください。");
    public static string InvalidProcess => Pick(
        "감시할 앱의 실행 파일 이름(예: Code.exe)이나 절대 경로를 입력해 주세요.",
        "Enter the app's executable name (such as Code.exe) or its full path.",
        "監視するアプリの実行ファイル名（Code.exe など）または絶対パスを入力してください。");
    public static string MissingDirectory => Pick(
        "시작 폴더를 찾을 수 없습니다.", "Starting folder not found.", "開始フォルダーが見つかりません。");
    public static string MissingPowerShell => Pick(
        "PowerShell 7(pwsh.exe)을 찾을 수 없습니다.", "PowerShell 7 (pwsh.exe) was not found.",
        "PowerShell 7（pwsh.exe）が見つかりません。");
    public static string MissingShell => Pick(
        "셸 실행 파일을 찾을 수 없습니다.", "Shell executable not found.", "シェルの実行ファイルが見つかりません。");
}
