using System.Text;

namespace MoleShell.Automation;

/// <summary>Arguments exclude the executable. Pass these separately to CreateProcessW.</summary>
public sealed record ShellLaunch(string Executable, string Arguments, string WorkingDirectory)
{
    public static ShellLaunch Resolve(Profile profile)
    {
        var command = Profile.ValidateCommand(profile.Command, profile.Shell);
        var directory = Profile.ValidateDirectory(profile.Directory);
        var workingDirectory = directory == ""
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : Path.GetFullPath(Environment.ExpandEnvironmentVariables(directory));
        if (!Directory.Exists(workingDirectory))
            throw new DirectoryNotFoundException($"{UiText.MissingDirectory} {workingDirectory}");

        var windowsPowerShell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var executable = profile.Shell switch
        {
            "auto" => FindPwsh() ?? windowsPowerShell,
            "pwsh" => FindPwsh() ?? throw new FileNotFoundException(UiText.MissingPowerShell),
            "powershell" => windowsPowerShell,
            "cmd" => Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            _ => throw new ArgumentException(UiText.InvalidShell)
        };
        if (!File.Exists(executable))
            throw new FileNotFoundException($"{UiText.MissingShell} {executable}");

        // /S /C strips only the enclosing pair of quotes. Retain the user's
        // original inner quoting, including a quoted executable as the first token.
        if (profile.Shell == "cmd")
            return new(executable, command == "" ? "" : $"/D /S /C \"{command}\"", workingDirectory);

        // A blank command starts a normal interactive session with its profile.
        // Both PowerShell editions accept UTF-16LE for -EncodedCommand.
        var arguments = command == "" ? "-NoLogo"
            : "-NoLogo -NoProfile -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
        return new(executable, arguments, workingDirectory);
    }

    private static string? FindPwsh()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var directories = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);

        // Prefer a standard installation or Windows app execution alias. Never
        // implicitly search the directory supplied by an activation request.
        foreach (var part in directories.Prepend(Path.Combine(local, @"Microsoft\WindowsApps"))
                                        .Prepend(Path.Combine(programFiles, @"PowerShell\7")))
        {
            var directory = part.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(directory))
                continue;
            var candidate = Path.Combine(directory, "pwsh.exe");
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }
}
