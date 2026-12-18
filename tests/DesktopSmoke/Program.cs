using System.Diagnostics;
using MoleShell;
using MoleShell.Activation;
using MoleShell.Automation;

namespace DesktopSmoke;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--fixture"])
        {
            Console.ReadLine();
            return;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        var folder = Directory.CreateTempSubdirectory("MoleShell Desktop ");
        // The copied apphost loads the original test assembly beside it. A
        // unique name isolates the process rule from all installed programs.
        var app = Path.Combine(AppContext.BaseDirectory, $"MoleShell Fixture {Guid.NewGuid():N}.exe");
        var shells = new List<Process>();
        try
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "DesktopSmoke.exe"), app);
            RunHost(folder.FullName, app, shells);
            Check(shells.All(p => p.WaitForExit(5000)), "Quit left a PowerShell process alive");
            Console.WriteLine("PASS  Quit closes all remaining hidden sessions");
        }
        finally
        {
            foreach (var shell in shells)
                shell.Dispose();
            File.Delete(app);
            foreach (var file in folder.EnumerateFiles())
                file.Delete();
            folder.Delete();
        }
    }

    private static void RunHost(string directory, string app, List<Process> shells)
    {
        Profile Rule(string name) => new()
        {
            Name = name,
            Shell = "powershell",
            Directory = directory,
            // One marker per PID identifies duplicate launches even if they
            // terminate quickly. Sleep outlasts every test timeout.
            Command = $"[IO.File]::WriteAllText((Join-Path $PWD \"{name}-$PID.pid\"), [string]$PID); Start-Sleep -Seconds 120"
        };
        new Preferences(directory).Save([
            Rule("boot") with { OnStartup = true, StartEvent = "boot.start" },
            Rule("event") with { StartEvent = "work.on", StopEvent = "work.off" },
            Rule("watch") with { Process = app, StopOnExit = true },
            Rule("disabled") with { Enabled = false, OnStartup = true, StartEvent = "work.on", Process = app }
        ]);

        using var host = new MainWindow(directory, showTray: false);
        using var context = new ApplicationContext();
        host.FormClosed += (_, _) => context.ExitThread();
        bool revealed = false, completed = false;
        Exception? failure = null;
        host.VisibleChanged += (_, _) => revealed |= host.Visible;
        host.Start(new LaunchRequest(false, null));
        host.BeginInvoke(new Action(async () =>
        {
            try
            {
                await Exercise(host, directory, app, shells);
                Check(!revealed && !host.Visible && host.Controls.Count == 0,
                    "Background activity revealed the window or created the WebView");
                completed = true;
            }
            catch (Exception error) { failure = error; }
            finally { host.Quit(false); }
        }));
        // Passing host as the main form to Application.Run would show it.
        Application.Run(context);
        if (failure != null)
            throw new Exception("Hidden desktop scenario failed", failure);
        Check(completed, "The message loop ended before the scenario completed");
    }

    private static async Task Exercise(MainWindow host, string directory, string app, List<Process> shells)
    {
        string[] Markers(string name) => Directory.GetFiles(directory, $"{name}-*.pid");
        async Task<Process> Started(string name, int number = 1)
        {
            await Until(() => Markers(name).Length >= number, $"Start {name} #{number}");
            var ids = Markers(name).Select(path => int.Parse(Path.GetFileNameWithoutExtension(path).Split('-')[1]));
            var pid = ids.Single(id => !shells.Any(p => p.Id == id));
            var process = Process.GetProcessById(pid);
            shells.Add(process);
            Check(!process.HasExited && process.ProcessName.Equals("powershell", StringComparison.OrdinalIgnoreCase),
                $"Expected live Windows PowerShell for {name}");
            return process;
        }

        // Match the thread-pool delivery used by SingleInstance.Listen.
        Task Send(params string[] args) => Task.Run(() => host.Enqueue(LaunchRequest.Parse(args)!));

        var boot = await Started("boot");
        Check(Markers("event").Length == 0 && Markers("watch").Length == 0, "Untriggered profile launched");
        Console.WriteLine("PASS  Hidden startup executes a real PowerShell profile");

        await Send("--event", "BOOT.start");
        await Send("moleshell://event/work.on");
        var first = await Started("event");
        await Send("--event", "work.on");
        await Send("moleshell://event/work.on");
        await Send("--event", "unrelated");

        using var fixture = Process.Start(new ProcessStartInfo(app, "--fixture")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true
        })!;
        Process watch;
        try
        {
            watch = await Started("watch");
            Check(!first.HasExited && !boot.HasExited && !watch.HasExited, "Expected three concurrent shells");
            Check(Markers("boot").Length == 1 && Markers("event").Length == 1, "Duplicate event launched another shell");
            Console.WriteLine("PASS  App start, concurrent shells and duplicate event suppression");

            await Send("--event", "work.off");
            await Until(() => first.HasExited, "Stop event");
            Check(!boot.HasExited && !watch.HasExited, "Stop event affected another profile");
            await Send("moleshell://event/work.on");
            var second = await Started("event", 2);
            Check(!second.HasExited && !fixture.HasExited, "Restart failed");
            Console.WriteLine("PASS  Named stop and restart affect only the target profile");
        }
        finally
        {
            fixture.StandardInput.Close();
            if (!fixture.WaitForExit(5000))
            {
                fixture.Kill();
                fixture.WaitForExit();
                throw new TimeoutException("Fixture did not exit on EOF");
            }
        }

        await Until(() => watch.HasExited, "App exit stops the matching shell");
        Check(shells.Count(p => !p.HasExited) == 2 && !boot.HasExited, "App exit affected unrelated sessions");
        Check(Markers("disabled").Length == 0 && Markers("watch").Length == 1 &&
            Markers("boot").Length == 1 && Markers("event").Length == 2, "Unexpected profile launch");
        Console.WriteLine("PASS  App exit, disabled profiles and hidden session isolation");
    }

    private static async Task Until(Func<bool> condition, string description)
    {
        var elapsed = Stopwatch.StartNew();
        while (!condition())
        {
            if (elapsed.Elapsed > TimeSpan.FromSeconds(12))
                throw new TimeoutException(description);
            await Task.Delay(50);
        }
    }

    private static void Check(bool result, string description)
    {
        if (!result)
            throw new Exception(description);
    }
}
