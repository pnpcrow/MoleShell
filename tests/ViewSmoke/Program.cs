using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;
using MoleShell;

namespace ViewSmoke;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var screenshots = args switch
        {
            [] => null,
            ["--screenshots", var path] => Path.GetFullPath(path),
            _ => throw new ArgumentException("Usage: ViewSmoke [--screenshots directory]")
        };
        foreach (var asset in new[] { "index.html", "app.js", "style.css", "mascot.png" })
            if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot", asset)))
                throw new FileNotFoundException($"Missing {asset}. Run npm run build, then rebuild ViewSmoke.");

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Console.WriteLine("WebView2 " + CoreWebView2Environment.GetAvailableBrowserVersionString());
        var temp = Directory.CreateTempSubdirectory("MoleShell-ViewSmoke-");
        // The login switch must never touch the test user's actual startup list.
        var sandbox = @"Software\MoleShell-Test-" + Guid.NewGuid().ToString("N");
        try
        {
            using var user = Registry.CurrentUser.CreateSubKey(sandbox);
            Run(temp.FullName, screenshots, user);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(sandbox, throwOnMissingSubKey: false);
            Cleanup(temp);
        }
    }

    private static void Run(string directory, string? screenshots, RegistryKey user)
    {
        // Visible to WebView2's compositor but outside the virtual desktop.
        using var host = new MainWindow(directory, showTray: false, user: user)
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(SystemInformation.VirtualScreen.Left - 4000, SystemInformation.VirtualScreen.Top)
        };
        using var context = new ApplicationContext();
        host.FormClosed += (_, _) => context.ExitThread();
        Exception? failure = null;
        bool completed = false;
        host.BeginInvoke(new Action(async () =>
        {
            try
            {
                host.Start(new(true, null));
                if (host.Bounds.IntersectsWith(SystemInformation.VirtualScreen))
                    throw new InvalidOperationException("Expected an off-screen form");
                var view = host.Controls.OfType<WebView2>().Single();
                var timer = Stopwatch.StartNew();
                while (view.CoreWebView2?.Source != "https://moleshell.invalid/index.html")
                {
                    if (timer.Elapsed > TimeSpan.FromSeconds(30))
                        throw new TimeoutException("Waiting for the local application UI");
                    await Task.Delay(100);
                }
                await new Scenario(view.CoreWebView2, host, directory, screenshots, user).Run();
                completed = true;
            }
            catch (Exception error) { failure = error; }
            finally { host.Quit(false); }
        }));
        Application.Run(context);
        if (failure != null)
            throw new Exception("WebView integration failed", failure);
        if (!completed)
            throw new Exception("Test window closed before the scenario completed");
    }

    private static void Cleanup(DirectoryInfo temp)
    {
        // Only remove our own uniquely generated profile. WebView2 may still
        // hold browser files briefly after its last control is disposed.
        var parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        if (!temp.Name.StartsWith("MoleShell-ViewSmoke-", StringComparison.Ordinal) ||
            !string.Equals(temp.Parent?.FullName, parent, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected temporary profile directory");
        for (int attempt = 0; ; attempt++)
        {
            try { temp.Delete(recursive: true); return; }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 100)
            {
                Thread.Sleep(100);
            }
        }
    }
}
