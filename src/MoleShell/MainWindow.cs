using System.Runtime.InteropServices;
using MoleShell.Activation;
using MoleShell.Automation;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace MoleShell;

internal sealed partial class MainWindow : Form
{
    private readonly string _directory;
    private readonly Preferences _settings;
    private readonly ProcessWatcher _watcher = new();
    private readonly List<Session> _sessions = [];
    private readonly Timer _poll = new() { Interval = 1000 };
    private readonly Timer _flush = new() { Interval = 20 };
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _open = new(), _newPowerShell = new(), _newCmd = new(), _quit = new();
    private bool _quitting, _polling, _ready;
    private string? _notice;
    private WebView2? _web;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    public MainWindow(string directory, bool showTray = true, RegistryKey? user = null)
    {
        _directory = directory;
        _settings = new Preferences(directory, user);
        ApplyLanguage(_settings.ReadLanguage());
        Text = "MoleShell";
        BackColor = Color.FromArgb(23, 22, 36);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        // WebView2 sizes the page in logical pixels. Keep it usable on scaled
        // displays and small remote desktops, including the initial window.
        var area = Screen.FromControl(this).WorkingArea;
        var desired = LogicalToDeviceUnits(new Size(1080, 690));
        var minimum = LogicalToDeviceUnits(new Size(780, 550));
        MinimumSize = new Size(Math.Min(area.Width, minimum.Width), Math.Min(area.Height, minimum.Height));
        ClientSize = new Size(Math.Min(area.Width, desired.Width), Math.Min(area.Height, desired.Height));
        Size = new Size(Math.Min(area.Width, Width), Math.Min(area.Height, Height));
        var dark = 1;
        var caption = 0x241617;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        DwmSetWindowAttribute(Handle, 35, ref caption, 4);

        _tray = new NotifyIcon { Icon = Icon, Text = "MoleShell", ContextMenuStrip = _menu, Visible = showTray };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Reveal(); };
        _open.Click += (_, _) => Reveal();
        _newPowerShell.Click += (_, _) => Quick("auto");
        _newCmd.Click += (_, _) => Quick("cmd");
        _quit.Click += (_, _) => Quit();
        _menu.Items.AddRange(new ToolStripItem[] { _open, _newPowerShell, _newCmd, new ToolStripSeparator(), _quit });
        _poll.Tick += async (_, _) => await PollAsync();
        _flush.Tick += (_, _) => Flush();
        VisibleChanged += (_, _) => UpdateFlush();
        Activated += (_, _) => Post(new { type = "focus" });
    }

    private void ApplyLanguage(string language)
    {
        UiText.Select(language);
        _open.Text = UiText.Open;
        _newPowerShell.Text = UiText.NewPowerShell;
        _newCmd.Text = UiText.NewCmd;
        _quit.Text = UiText.Quit;
    }

    public void Start(LaunchRequest request)
    {
        try { _settings.Load(); }
        catch (Exception e) { Error($"{UiText.LoadFailed} {e.Message}"); }
        foreach (var profile in _settings.Profiles.Where(p => p.Enabled && p.OnStartup))
            Open(profile, true, UiText.Startup);
        Receive(request);
        _poll.Start();
        _ = PollAsync();
    }

    private void OnUi(Action work)
    {
        if (!IsHandleCreated || IsDisposed) return;
        try { BeginInvoke(() => { if (!_quitting) work(); }); }
        catch (InvalidOperationException) { /* Already closing. */ }
    }

    public void Enqueue(LaunchRequest request) => OnUi(() => Receive(request));

    private void Receive(LaunchRequest request)
    {
        if (request.Show) Reveal();
        if (request.Event == null) return;
        foreach (var profile in _settings.Profiles.Where(p => p.Enabled))
        {
            if (NamedEvent.Matches(profile.StartEvent, request.Event))
                Open(profile, true, () => UiText.Event(request.Event));
            else if (NamedEvent.Matches(profile.StopEvent, request.Event))
                StopProfile(profile.Id);
        }
    }

    private async Task PollAsync()
    {
        if (_polling || _quitting) return;
        _polling = true;
        try
        {
            var snapshot = _settings.Profiles;
            var triggers = await Task.Run(() => _watcher.Poll(snapshot));
            if (_quitting) return;
            foreach (var trigger in triggers)
            {
                var p = _settings.Profiles.FirstOrDefault(p => p.Id == trigger.Profile.Id);
                if (p == null || !p.Enabled || p.Process != trigger.Profile.Process) continue;
                if (trigger.Start) Open(p, true, () => Path.GetFileName(p.Process));
                else if (p.StopOnExit) StopProfile(p.Id);
            }
        }
        catch (Exception e) { Error($"{UiText.MonitorFailed} {e.Message}"); }
        finally { _polling = false; }
    }

    private void Reveal()
    {
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        if (_web == null) _ = CreateViewAsync();
        else _web.Focus();
        Post(new { type = "focus" });
    }

    private void Quick(string shell)
    {
        Reveal();
        Open(new Profile { Shell = shell }, false, UiText.Manual, true);
    }

    private void Open(Profile profile, bool saved, Func<string> reason, bool focus = false)
    {
        var previous = saved ? _sessions.Find(s => s.ProfileId == profile.Id) : null;
        if (previous is { Running: true })
        {
            if (focus) State(previous.Id);
            return;
        }

        try
        {
            var session = new Session(profile, saved, reason, (s, code) => OnUi(() =>
            {
                if (!_sessions.Contains(s)) return;
                s.MarkExited(code);
                State();
                if (code != 0 && !Visible)
                    _tray.ShowBalloonTip(4000, "MoleShell", UiText.Exited(s.Name, code), ToolTipIcon.Warning);
            }));
            if (previous != null) Remove(previous);
            _sessions.Add(session);
            State(focus ? session.Id : null);
        }
        catch (Exception e)
        {
            var name = saved ? profile.Name : profile.Shell == "cmd" ? "CMD" : "PowerShell";
            Error($"{UiText.SessionFailed(name)} {e.Message}");
        }
    }

    private void StopProfile(string id)
    {
        if (_sessions.Find(s => s.ProfileId == id && s.Running) is { } current)
        {
            Remove(current);
            State();
        }
    }

    private void Remove(Session session)
    {
        _sessions.Remove(session);
        session.Dispose();
    }

    internal void Quit(bool confirm = true)
    {
        var count = _sessions.Count(s => s.Running);
        if (confirm && count > 0 && !Dialogs.Confirm(Visible ? this : null, UiText.Quit, UiText.ConfirmQuit(count), UiText.Quit))
            return;
        _quitting = true;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_quitting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
        else _quitting = true;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _quitting = true;
            _poll.Dispose();
            _flush.Dispose();
            _tray.Dispose();
            _menu.Dispose();
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
        }
        base.Dispose(disposing);
    }
}
