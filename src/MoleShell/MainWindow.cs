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
    private bool _quitting, _polling, _ready;
    private string? _notice;
    private WebView2? _web;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    public MainWindow(string directory, bool showTray = true, RegistryKey? user = null)
    {
        _directory = directory;
        _settings = new Preferences(directory, user);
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
        _menu.Items.Add("몰쉘 열기", null, (_, _) => Reveal());
        _menu.Items.Add("새 PowerShell", null, (_, _) => Quick("auto"));
        _menu.Items.Add("새 CMD", null, (_, _) => Quick("cmd"));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("몰쉘 종료", null, (_, _) => Quit());
        _poll.Tick += async (_, _) => await PollAsync();
        _flush.Tick += (_, _) => Flush();
        VisibleChanged += (_, _) => UpdateFlush();
        Activated += (_, _) => Post(new { type = "focus" });
    }

    public void Start(LaunchRequest request)
    {
        try { _settings.Load(); }
        catch (Exception e) { Error("프로필을 불러오지 못했습니다. " + e.Message); }
        foreach (var profile in _settings.Profiles.Where(p => p.Enabled && p.OnStartup))
            Open(profile, true, "몰쉘 시작");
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
                Open(profile, true, "이벤트 · " + request.Event);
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
                if (trigger.Start) Open(p, true, Path.GetFileName(p.Process));
                else if (p.StopOnExit) StopProfile(p.Id);
            }
        }
        catch (Exception e) { Error("앱 감시 오류 · " + e.Message); }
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
        Open(new Profile { Shell = shell }, false, "직접 실행", true);
    }

    private void Open(Profile profile, bool saved, string reason, bool focus = false)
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
                    _tray.ShowBalloonTip(4000, "MoleShell", $"{s.Name} 세션 종료 · 코드 {code}", ToolTipIcon.Warning);
            }));
            if (previous != null) Remove(previous);
            _sessions.Add(session);
            State(focus ? session.Id : null);
        }
        catch (Exception e) { Error($"{profile.Name} 실행 실패 · {e.Message}"); }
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
        if (confirm && count > 0 && MessageBox.Show(
            $"실행 중인 세션 {count}개와 하위 프로그램을 모두 종료할까요?", "몰쉘 종료",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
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
