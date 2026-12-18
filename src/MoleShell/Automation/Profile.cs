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
                throw new ArgumentException(UiText.InvalidProfile);

            var id = Guid.NewGuid();
            if ((!string.IsNullOrWhiteSpace(profile.Id) && !Guid.TryParse(profile.Id, out id)) ||
                id == Guid.Empty || !ids.Add(id))
                throw new ArgumentException(UiText.InvalidId);

            var name = profile.Name?.Trim() ?? "";
            if (name.Length is 0 or > 80 || name.Any(char.IsControl))
                throw new ArgumentException(UiText.InvalidName);

            var shell = profile.Shell?.Trim().ToLowerInvariant();
            if (shell is not ("auto" or "powershell" or "pwsh" or "cmd"))
                throw new ArgumentException(UiText.InvalidShell);

            var start = ValidateEvent(profile.StartEvent);
            var stop = ValidateEvent(profile.StopEvent);
            if (NamedEvent.Matches(start, stop))
                throw new ArgumentException(UiText.IdenticalEvents);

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
            throw new ArgumentException(UiText.InvalidCommand);
        if (shell == "cmd" && value.IndexOfAny(['\r', '\n']) != -1)
            throw new ArgumentException(UiText.MultilineCmd);
        return value;
    }

    private static string ValidateEvent(string? value)
    {
        var name = value?.Trim() ?? "";
        if (name != "" && !NamedEvent.IsValid(name))
            throw new ArgumentException(UiText.InvalidEvent);
        return name;
    }

    private static string CleanPath(string? value)
    {
        var path = value?.Trim() ?? "";
        if (path is ['"', .., '"'])
            path = path[1..^1];
        if (path.Length > 1024 || path.IndexOfAny(Path.GetInvalidPathChars()) != -1)
            throw new ArgumentException(UiText.InvalidPath);
        return path;
    }

    internal static string ValidateDirectory(string? value)
    {
        var path = CleanPath(value);
        if (path != "" && !Path.IsPathFullyQualified(Environment.ExpandEnvironmentVariables(path)))
            throw new ArgumentException(UiText.RelativeDirectory);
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
            throw new ArgumentException(UiText.InvalidProcess);

        return absolute ? Path.GetFullPath(path) : file;
    }
}
