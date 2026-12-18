using System.Diagnostics;
using System.Text;
using MoleShell.Automation;

if (args is ["--wait"])
{
    Console.ReadLine();
    return;
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new Exception(message);
}

static void Reject<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception($"Expected {typeof(T).Name}");
}

static void CheckEvents()
{
    foreach (var name in new[] { "go", "1", "work.tunnel_off-2", new string('a', 64) })
    {
        Check(NamedEvent.TryParse(["--event", name], out var fromExe) && fromExe == name, "EXE activation");
        Check(NamedEvent.TryParse(["MoleShell://EVENT/" + name], out var fromUri) && fromUri == name, "URI activation");
        Check(NamedEvent.Matches(name, name.ToUpperInvariant()), "Event comparison");
    }

    Check(!NamedEvent.Matches("", ""), "Empty names cannot activate");
    string[][] malformed = [
        [], ["--event"], ["go"], ["--event=go"], ["--event", "go", "x"], ["--event", "--event"],
        ["moleshell://event/go", "x"], ["moleshell://event"], ["moleshell://other/go"],
        ["moleshell://user@event/go"], ["moleshell://event:80/go"], ["moleshell:///event/go"],
        ["moleshell://event//go"], ["moleshell://event/go/"], ["moleshell://event/../go"]
    ];
    foreach (var call in malformed)
        Check(!NamedEvent.TryParse(call, out var result) && result == "", "Bad activation accepted");
    foreach (var name in new[] { "", "-go", ".x", "run ssh", "x?query", "a#b", "a:b", "z\n", "한글",
        "a/b", "a\\b", "a&b", "run|cmd", "a%26b", "%2ego", "x\"y", "x\0y", new string('1', 65) })
    {
        Check(!NamedEvent.TryParse(["--event", name], out _), "Invalid EXE event name");
        Check(!NamedEvent.TryParse(["moleshell://event/" + name], out _), "Invalid URI event name");
    }
    Console.WriteLine("PASS  Event grammar and rejected external input");
}

static void CheckProfiles()
{
    var profile = new Profile
    {
        Name = "  터널  ", Shell = " PwSh ", Process = "\"%SystemRoot%/System32/cmd.exe\"",
        StartEvent = "  ssh.on  ", StopEvent = "ssh.off", Directory = "%USERPROFILE%"
    };
    var normalized = Profile.Normalize([profile]).Single();
    Check(normalized.Name == "터널" && normalized.Shell == "pwsh" && normalized.StartEvent == "ssh.on", "Normalization");
    Check(normalized.Process.Equals(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
        StringComparison.OrdinalIgnoreCase), "Full process path");
    Check(normalized == Profile.Normalize([normalized]).Single(), "Normalization must be stable");
    Check(Guid.TryParseExact(Profile.Normalize([profile with { Id = "" }]).Single().Id, "D", out _), "New GUID");
    Reject<ArgumentException>(() => Profile.Normalize([profile, profile with { Id = profile.Id.ToUpperInvariant() }]));
    Reject<ArgumentException>(() => Profile.Normalize([null!]));
    foreach (var invalid in new[] {
        profile with { Id = "invalid" }, profile with { Id = Guid.Empty.ToString() },
        profile with { Name = "" }, profile with { Name = null! }, profile with { Name = new string('x', 81) },
        profile with { Shell = "malware.exe" }, profile with { Command = "no\0command" },
        profile with { Command = new string('x', 8001) }, profile with { Shell = "cmd", Command = "echo 1\necho 2" },
        profile with { Directory = @"..\folder" }, profile with { Process = "bad.bat" },
        profile with { Process = "a/b.exe" }, profile with { Process = "*.exe" },
        profile with { StartEvent = ";whoami" }, profile with { StopEvent = "SSH.ON" }
    })
        Reject<ArgumentException>(() => Profile.Normalize([invalid]));
    Console.WriteLine("PASS  Profile normalization, validation and duplicate IDs");
}

static async Task<string> Run(ShellLaunch launch)
{
    using var process = Process.Start(new ProcessStartInfo(launch.Executable, launch.Arguments)
    {
        UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
        RedirectStandardError = true, WorkingDirectory = launch.WorkingDirectory
    })!;
    var output = process.StandardOutput.ReadToEndAsync();
    var errors = process.StandardError.ReadToEndAsync();
    try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20)); }
    finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
    Check(process.ExitCode == 0, $"Exit {process.ExitCode}: {await errors}");
    return (await output).Trim();
}

static async Task CheckShells()
{
    var folder = Directory.CreateTempSubdirectory("MoleShell 자동화 ");
    try
    {
        var bare = new Profile { Name = "PowerShell", Directory = "%USERPROFILE%" };
        var auto = ShellLaunch.Resolve(bare);
        Check(auto.Arguments == "-NoLogo" && Path.IsPathFullyQualified(auto.Executable), "Interactive PowerShell");
        Check(auto.WorkingDirectory == Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Home");
        Check(ShellLaunch.Resolve(bare with { Shell = "cmd" }).Arguments == "", "Interactive CMD");
        Reject<ArgumentException>(() => ShellLaunch.Resolve(bare with { Shell = "arbitrary.exe" }));
        Reject<DirectoryNotFoundException>(() => ShellLaunch.Resolve(bare with { Directory = Path.Combine(folder.FullName, "missing") }));
        foreach (var shell in new[] { "powershell", "pwsh" })
        {
            ShellLaunch launch;
            try
            {
                launch = ShellLaunch.Resolve(bare with
                {
                    Shell = shell, Directory = folder.FullName,
                    Command = "$x = '한글 \"two\" & ''one'''\n[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(\"$PWD|$x\"))"
                });
            }
            catch (FileNotFoundException) when (shell == "pwsh")
            {
                Check(auto.Executable.EndsWith("powershell.exe", StringComparison.OrdinalIgnoreCase), "Fallback shell");
                Console.WriteLine("SKIP  Optional pwsh.exe is absent");
                continue;
            }
            if (shell == "pwsh")
                Check(auto.Executable == launch.Executable, "Prefer PowerShell 7");
            var result = Encoding.UTF8.GetString(Convert.FromBase64String(await Run(launch)));
            Check(result == $"{folder.FullName}|한글 \"two\" & 'one'", $"Quoting, Unicode and cwd: {result}");
            Console.WriteLine($"PASS  {shell} command including Unicode and nested quotes");
        }

        var cmd = ShellLaunch.Resolve(bare with
        {
            Shell = "cmd", Directory = folder.FullName, Command = "\"%ComSpec%\" /D /C echo \"a & b\""
        });
        Check(await Run(cmd) == "\"a & b\"", "CMD nested quoting");
        Console.WriteLine("PASS  CMD nested quoting and exit");
    }
    finally { folder.Delete(); }
}

static Process StartFixture(string path) =>
    Process.Start(new ProcessStartInfo(path, "--wait")
    {
        UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true
    })!;

static void StopFixture(Process process)
{
    process.StandardInput.Close();
    if (!process.WaitForExit(10000))
    {
        process.Kill();
        throw new TimeoutException("Fixture timeout");
    }
    process.Dispose();
}

static void CheckWatcher()
{
    // Private apphost name keeps these tests independent of all real applications.
    var name = $"MoleShell.Test Child {Guid.NewGuid():N}.exe";
    var path = Path.Combine(AppContext.BaseDirectory, name);
    File.Copy(Path.Combine(AppContext.BaseDirectory, "AutomationSmoke.exe"), path);
    try
    {
        var watcher = new ProcessWatcher();
        var byName = new Profile { Name = "By name", Process = name.ToUpperInvariant() };
        var byPath = new Profile { Name = "By path", Process = path };
        var noStop = new Profile { Name = "No stop", Process = name, StopOnExit = false };
        var watched = Profile.Normalize([byName, byPath, noStop,
            new Profile { Name = "Wrong path", Process = Path.Combine(Environment.SystemDirectory, name) },
            new Profile { Name = "Disabled", Process = name, Enabled = false }]);
        Check(watcher.Poll(watched).Length == 0, "No initial exits");

        var first = StartFixture(path);
        try
        {
            var started = watcher.Poll(watched);
            Check(started.Length == 3 && started.All(t => t.Start) &&
                started.Select(t => t.Profile).ToHashSet().SetEquals([byName, byPath, noStop]), "First instance starts rules");
            Check(new ProcessWatcher().Poll(watched).Length == 3, "Already running at startup");
            var multipleApps = new ProcessWatcher().Poll([
                byPath, new Profile { Name = "Second app", Process = Path.GetFileName(Environment.ProcessPath!) }]);
            Check(multipleApps.Length == 2 && multipleApps.All(t => t.Start), "Multiple target applications");
            Check(watcher.Poll(watched).Length == 0, "No repeat on next tick");
            var second = StartFixture(path);
            try { Check(watcher.Poll(watched).Length == 0, "No repeat on second instance"); }
            finally { StopFixture(second); }
            Check(watcher.Poll(watched).Length == 0, "First instance still alive");

            var edit = new ProcessWatcher();
            Check(edit.Poll([byName]).Length == 1, "Initial start");
            Check(edit.Poll([byName with { Name = "Rename" }]).Length == 0, "Rename preserves state");
            Check(edit.Poll([byName with { Process = "absent-" + name }]).Length == 0, "Edit without spurious stop");
            Check(edit.Poll([byName]).Length == 1, "New match after edit");
            Check(edit.Poll([byName with { Enabled = false }]).Length == 0, "Disable without stop");
            Check(edit.Poll([byName]).Length == 1, "Re-enable when running");
            Check(edit.Poll([]).Length == 0, "Remove without spurious stop");
        }
        finally { StopFixture(first); }
        var stopped = watcher.Poll(watched);
        Check(stopped.Length == 2 && stopped.All(t => !t.Start) &&
            stopped.Select(t => t.Profile).ToHashSet().SetEquals([byName, byPath]), "Stop on final exit");
        Check(watcher.Poll(watched).Length == 0, "No repeated exits");
        Console.WriteLine("PASS  Real app lifecycle, multi-instance, path and settings changes");
    }
    finally { File.Delete(path); }
}

CheckEvents();
CheckProfiles();
await CheckShells();
CheckWatcher();
