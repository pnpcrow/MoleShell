namespace MoleShell.Automation;

public sealed record Profile
{
    public string Id { get; init; } = Guid.NewGuid().ToString("D");
    public string Name { get; init; } = "";
    public string Shell { get; init; } = "auto";
    public string Command { get; init; } = "";
    public string Directory { get; init; } = "";
    public bool Enabled { get; init; } = true;
    public bool OnStartup { get; init; }
    public string Process { get; init; } = "";
    public bool StopOnExit { get; init; } = true;
    public string StartEvent { get; init; } = "";
    public string StopEvent { get; init; } = "";

    public static Profile[] Normalize(IEnumerable<Profile> profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        var ids = new HashSet<Guid>();
        var result = new List<Profile>();
        foreach (var profile in profiles)
        {
            if (profile is null)
                throw new ArgumentException("프로필을 읽을 수 없습니다.");

            var id = Guid.NewGuid();
            if ((!string.IsNullOrWhiteSpace(profile.Id) && !Guid.TryParse(profile.Id, out id)) ||
                id == Guid.Empty || !ids.Add(id))
                throw new ArgumentException("프로필 ID가 잘못되었거나 중복되었습니다.");

            var name = profile.Name?.Trim() ?? "";
            if (name.Length is 0 or > 80 || name.Any(char.IsControl))
                throw new ArgumentException("프로필 이름은 1~80자로 입력해 주세요.");

            var shell = profile.Shell?.Trim().ToLowerInvariant();
            if (shell is not ("auto" or "powershell" or "pwsh" or "cmd"))
                throw new ArgumentException("지원하지 않는 셸입니다.");

            var start = ValidateEvent(profile.StartEvent);
            var stop = ValidateEvent(profile.StopEvent);
            if (NamedEvent.Matches(start, stop))
                throw new ArgumentException("시작 이벤트와 종료 이벤트는 서로 달라야 합니다.");

            result.Add(profile with
            {
                Id = id.ToString("D"),
                Name = name,
                Shell = shell,
                Command = ValidateCommand(profile.Command, shell),
                Directory = ValidateDirectory(profile.Directory),
                Process = ValidateProcess(profile.Process),
                StartEvent = start,
                StopEvent = stop
            });
        }

        return result.ToArray();
    }

    internal static string ValidateCommand(string? value, string shell)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";
        if (value.Length > 8000 || value.Contains('\0'))
            throw new ArgumentException("명령은 8,000자 이내로 입력해 주세요. 널 문자는 사용할 수 없습니다.");
        if (shell == "cmd" && value.IndexOfAny(['\r', '\n']) != -1)
            throw new ArgumentException("CMD 명령은 한 줄로 입력해 주세요.");
        return value;
    }

    private static string ValidateEvent(string? value)
    {
        var name = value?.Trim() ?? "";
        if (name != "" && !NamedEvent.IsValid(name))
            throw new ArgumentException("이벤트 이름은 영문자나 숫자로 시작하는 1~64자의 영문자, 숫자, 점, 하이픈, 밑줄만 허용합니다.");
        return name;
    }

    private static string CleanPath(string? value)
    {
        var path = value?.Trim() ?? "";
        if (path is ['"', .., '"'])
            path = path[1..^1];
        if (path.Length > 1024 || path.IndexOfAny(Path.GetInvalidPathChars()) != -1)
            throw new ArgumentException("경로는 1,024자 이내여야 하며 올바른 문자만 허용합니다.");
        return path;
    }

    internal static string ValidateDirectory(string? value)
    {
        var path = CleanPath(value);
        if (path != "" && !Path.IsPathFullyQualified(Environment.ExpandEnvironmentVariables(path)))
            throw new ArgumentException("시작 폴더는 절대 경로로 입력해 주세요.");
        return path;
    }

    private static string ValidateProcess(string? value)
    {
        var path = Environment.ExpandEnvironmentVariables(CleanPath(value));
        if (path == "")
            return "";

        var file = Path.GetFileName(path);
        var absolute = Path.IsPathFullyQualified(path);
        if ((!absolute && file != path) || file.Length <= 4 || file.Length > 255 ||
            file.IndexOfAny(Path.GetInvalidFileNameChars()) != -1 ||
            !file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("감시할 앱의 실행 파일 이름(예: code.exe)이나 절대 경로를 입력해 주세요.");

        return absolute ? Path.GetFullPath(path) : file;
    }
}
