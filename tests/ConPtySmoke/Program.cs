using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using MoleShell.Terminal;

var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
var pwsh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Microsoft", "WindowsApps", "pwsh.exe");
var cwd = Directory.CreateTempSubdirectory("MoleShell 테스트 ");
try
{
    CheckInteractiveCmd();
    CheckInteractivePowerShell(powershell);
    if (File.Exists(pwsh))
    {
        // Store PowerShell shares a package job. The second tab must still be
        // launchable and closing it must not terminate the original session.
        using var one = new Probe(pwsh, "-NoProfile -NoLogo -Command \"Write-Output ready; Start-Sleep 30\"", cwd.FullName);
        one.WaitFor("ready");
        using var process = Process.GetProcessById(one.Pty.ProcessId);
        CheckInteractivePowerShell(pwsh);
        Require(!process.HasExited, "Store PowerShell isolation");
        Console.WriteLine("PASS simultaneous Store PowerShell sessions");
    }
    CheckIndependentSessions();
    CheckSingleCommand();
    CheckProcessTree();
    CheckHeavyOutput();
    CheckMissingExecutable();
}
finally
{
    cwd.Delete();
}

void CheckInteractiveCmd()
{
    using var probe = new Probe(cmd, "/d /q", cwd.FullName);
    probe.Pty.Write("echo LOCATION-%CD%\r");
    probe.WaitFor($"LOCATION-{cwd.FullName}");
    probe.Pty.Write("echo ANSWER-%RANDOM%\rexit 21\r");
    Require(probe.WaitForExit() == 21, "cmd exit code");
    Require(Regex.IsMatch(probe.Text, "ANSWER-[0-9]+"), "cmd final output delivered before exit");
    Console.WriteLine("PASS interactive CMD, working directory, final output and exit code");
}

void CheckInteractivePowerShell(string exe)
{
    using var probe = new Probe(exe, "-NoLogo -NoProfile -NoExit -Command \"Remove-Module PSReadLine -ErrorAction Ignore; function prompt { 'READY> ' }\"", cwd.FullName);
    probe.WaitFor("READY>");
    probe.Pty.Write("Write-Output ('몰쉘' + '열림')\r");
    probe.WaitFor("몰쉘열림");
    probe.Pty.Resize(111, 33);
    probe.Pty.Write("'SIZE={0}x{1}' -f [Console]::WindowWidth,[Console]::WindowHeight\r");
    probe.WaitFor("SIZE=111x33");
    probe.Pty.Write("Write-Output ('Sleep' + 'ing'); Start-Sleep 60\r");
    probe.WaitFor("Sleeping");
    probe.Pty.Write("\x03");
    probe.WaitForPattern(new Regex("Sleeping[\\s\\S]*READY>"));
    probe.Pty.Write("exit 17\r");
    Require(probe.WaitForExit() == 17, "PowerShell exit code");
    Console.WriteLine($"PASS interactive {Path.GetFileName(exe)}, Unicode, resize and Ctrl+C");
}

void CheckIndependentSessions()
{
    using var first = new Probe(cmd, "/d /q", cwd.FullName);
    using var second = new Probe(cmd, "/d /q", cwd.FullName);
    first.Pty.Write("set MOLE_TEST=1\recho FIRST-%MOLE_TEST%\r");
    second.Pty.Write("set MOLE_TEST=2\recho OTHER-%MOLE_TEST%\r");
    first.WaitFor("FIRST-1");
    second.WaitFor("OTHER-2");
    first.Pty.Dispose();
    first.WaitForExit();
    second.Pty.Write("echo ACTIVE-%MOLE_TEST%\r");
    second.WaitFor("ACTIVE-2");
    Require(!second.Text.Contains("FIRST-1"), "session output isolation");
    Console.WriteLine("PASS two independent sessions and closing one while the other keeps running");
}

void CheckSingleCommand()
{
    string command = "Write-Output '한글 터널'; exit 9";
    string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
    using var probe = new Probe(powershell, "-NoLogo -NoProfile -EncodedCommand " + encoded, cwd.FullName);
    Require(probe.WaitForExit() == 9 && probe.Text.Contains("한글 터널"), "encoded command and final output");
    for (int i = 0; i < 5; ++i)
    {
        using var quick = new Probe(cmd, $"/d /s /c \"echo SHORT-{i}\"", cwd.FullName);
        Require(quick.WaitForExit() == 0 && quick.Text.Contains($"SHORT-{i}"), "quick process final output");
    }
    Console.WriteLine("PASS one-shot commands and rapid exits");
}

void CheckProcessTree()
{
    const string args = """
        -NoProfile -Command "$p = Start-Process -PassThru -NoNewWindow -FilePath ($PSHOME + '\powershell.exe') -ArgumentList '-NoProfile -Command Start-Sleep 60'; Write-Output ('child=' + $p.Id + '.'); Start-Sleep 60"
        """;
    using var probe = new Probe(powershell, args, cwd.FullName);
    var child = new Regex(@"child=(\d+)\.");
    probe.WaitForPattern(child);
    using var shell = Process.GetProcessById(probe.Pty.ProcessId);
    using var process = Process.GetProcessById(int.Parse(child.Match(probe.Text).Groups[1].Value));
    Require(!shell.HasExited && !process.HasExited, "persistent shell and child");
    probe.Pty.Dispose();
    probe.WaitForExit();
    Require(shell.WaitForExit(5000) && process.WaitForExit(5000), "job cleanup");
    Console.WriteLine("PASS long-running session and descendant cleanup");
}

void CheckHeavyOutput()
{
    using var probe = new Probe(cmd, "/d /q /c for /L %i in (1,1,999999) do @echo LINE-%i", cwd.FullName);
    probe.WaitFor("LINE-100");
    try
    {
        probe.Pty.Write(new string('x', 1024 * 1024 + 1));
        throw new Exception("Oversized input must be rejected");
    }
    catch (InvalidOperationException) { }
    probe.Pty.Write(new string('x', 512 * 1024));
    for (int i = 0; i < 100; ++i)
        probe.Pty.Resize(120 + i, 45);
    var timer = Stopwatch.StartNew();
    probe.Pty.Dispose();
    probe.Pty.Dispose();
    Require(timer.Elapsed < TimeSpan.FromSeconds(1), "nonblocking dispose");
    probe.WaitForExit();
    Console.WriteLine("PASS busy output, input limit, repeated resize and nonblocking close");
}

void CheckMissingExecutable()
{
    try
    {
        using var probe = new Probe(Path.Combine(cwd.FullName, "missing.exe"), "", cwd.FullName);
        throw new Exception("Missing executable should fail");
    }
    catch (Win32Exception ex) when (ex.NativeErrorCode == 2)
    {
        Console.WriteLine("PASS missing executable");
    }
}

static void Require(bool condition, string check)
{
    if (!condition)
        throw new Exception($"FAILED: {check}");
}

sealed class Probe : IDisposable
{
    private readonly StringBuilder _text = new();
    private readonly TaskCompletionSource<int> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public PtySession Pty { get; }
    public string Text { get { lock (_text) return _text.ToString(); } }

    public Probe(string exe, string args, string cwd)
    {
        Pty = PtySession.Start(exe, args, cwd, 130, 40, chunk =>
        {
            lock (_text)
                if (_text.Length < 65536)
                    _text.Append(chunk);
        }, code => _exit.SetResult(code));
    }

    public int WaitForExit() => _exit.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();

    public void WaitFor(string expected) => WaitForPattern(new Regex(Regex.Escape(expected)));

    public void WaitForPattern(Regex regex)
    {
        SpinWait.SpinUntil(() => regex.IsMatch(Text) || _exit.Task.IsCompleted, TimeSpan.FromSeconds(15));
        if (!regex.IsMatch(Text))
            throw new Exception($"Missing {regex}, received: {Text.Replace("\x1b", "<ESC>")}");
    }

    public void Dispose()
    {
        Pty.Dispose();
        WaitForExit();
    }
}
