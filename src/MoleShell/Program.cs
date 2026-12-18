using MoleShell.Activation;

namespace MoleShell;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var request = LaunchRequest.Parse(args);
        if (request == null) return 2;
        ApplicationConfiguration.Initialize();
        try
        {
            using var instance = new SingleInstance("dev.pnpcrow.MoleShell");
            if (!instance.IsPrimary) return instance.Send(request) ? 0 : 3;
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MoleShell");
            using var host = new MainWindow(directory);
            using var context = new ApplicationContext();
            host.FormClosed += (_, _) => context.ExitThread();
            instance.Listen(host.Enqueue);
            host.Start(request);
            Application.Run(context);
            return 0;
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "MoleShell", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
