using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using MoleShell.Automation;

namespace MoleShell;

internal sealed partial class MainWindow
{
    private const string Origin = "https://moleshell.invalid/index.html";

    private async Task CreateViewAsync()
    {
        var view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor, AllowExternalDrop = false };
        _web = view;
        Controls.Add(view);
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(_directory, "WebView2"));
            if (_quitting) return;
            await view.EnsureCoreWebView2Async(environment);
            if (_quitting) return;
            var core = view.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.AreDefaultScriptDialogsEnabled = false;
            core.SetVirtualHostNameToFolderMapping("moleshell.invalid", Path.Combine(AppContext.BaseDirectory, "wwwroot"),
                CoreWebView2HostResourceAccessKind.Deny);
            core.NavigationStarting += (_, e) =>
            {
                if (e.Uri != Origin) e.Cancel = true;
                else { _ready = false; UpdateFlush(); }
            };
            core.FrameNavigationStarting += (_, e) => e.Cancel = true;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.WebMessageReceived += (_, e) =>
            {
                if (e.Source != Origin) return;
                // Dispatch native dialogs after returning from the WebView callback.
                var json = e.WebMessageAsJson;
                OnUi(() => HandleMessage(json));
            };
            core.ProcessFailed += (_, e) =>
            {
                if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or
                    CoreWebView2ProcessFailedKind.RenderProcessExited) OnUi(() => ViewFailed(view, "화면 프로세스가 중단됐습니다."));
            };
            core.NavigationCompleted += (_, e) =>
            {
                if (!e.IsSuccess) OnUi(() => ViewFailed(view, "화면 리소스를 읽을 수 없습니다."));
            };
            core.Navigate(Origin);
        }
        catch (Exception e)
        {
            if (!_quitting) ViewFailed(view, "WebView2 런타임과 앱 파일을 확인해 주세요.\n" + e.Message);
        }
    }

    private void ViewFailed(WebView2 view, string message)
    {
        if (_web != view || _quitting) return;
        _ready = false;
        UpdateFlush();
        _web = null;
        view.Dispose();
        Hide();
        MessageBox.Show(message + "\n트레이 아이콘을 눌러 다시 열 수 있습니다.", "MoleShell", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void UpdateFlush() => _flush.Enabled = Visible && _ready && !_quitting && _sessions.Count > 0;

    private void Flush()
    {
        foreach (var session in _sessions)
            if (session.Take() is { } data) Post(new { type = "output", id = session.Id, data });
    }

    private void Post(object payload)
    {
        if (!_ready || _quitting || _web?.CoreWebView2 is not { } core) return;
        try
        {
            if (core.Source == Origin) core.PostWebMessageAsJson(JsonSerializer.Serialize(payload, Preferences.Json));
        }
        catch (InvalidOperationException) { /* Controller closed. */ }
    }

    private void State(string? focus = null, bool saved = false)
    {
        int count = _sessions.Count(s => s.Running);
        _tray.Text = count == 0 ? "MoleShell" : $"MoleShell · 세션 {count}개 실행 중";
        UpdateFlush();
        if (!_ready) return;
        Post(new
        {
            type = "state", focus, saved, login = Preferences.LoginEnabled,
            windowsBuild = Environment.OSVersion.Version.Build,
            profiles = _settings.Profiles,
            sessions = _sessions.Select(s => new { s.Id, s.Name, s.ProfileId, s.Shell, s.Pid, s.ExitCode, s.Reason })
        });
    }

    private void Error(string message)
    {
        if (_ready && Visible) Post(new { type = "error", message });
        else
        {
            _notice = message;
            _tray.ShowBalloonTip(5000, "MoleShell", message, ToolTipIcon.Warning);
        }
    }

    private void HandleMessage(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var message = document.RootElement;
            string TextOf(string key) => message.GetProperty(key).GetString() ?? "";
            var action = TextOf("type");
            if (!_ready && action != "ready") return;
            switch (action)
            {
                case "ready":
                    if (_ready) return;
                    _ready = true;
                    foreach (var s in _sessions) s.ResetRenderer();
                    State();
                    if (_notice != null) { Error(_notice); _notice = null; }
                    break;
                case "new":
                    Quick(TextOf("shell"));
                    break;
                case "run":
                    var profile = _settings.Profiles.Single(p => p.Id == TextOf("id"));
                    Open(profile, true, "직접 실행", true);
                    break;
                case "save":
                    var next = message.GetProperty("profile").Deserialize<Profile>(Preferences.Json)
                        ?? throw new ArgumentException("프로필 내용을 확인해 주세요.");
                    var profiles = _settings.Profiles.ToList();
                    var index = profiles.FindIndex(p => p.Id == next.Id);
                    if (index < 0) profiles.Add(next);
                    else profiles[index] = next;
                    _settings.Save(profiles);
                    State(saved: true);
                    break;
                case "delete":
                    string id = TextOf("id");
                    _settings.Save(_settings.Profiles.Where(p => p.Id != id));
                    StopProfile(id);
                    State(saved: true);
                    break;
                case "login":
                    Preferences.SetLogin(message.GetProperty("enabled").GetBoolean());
                    State();
                    break;
                case "browse":
                    Browse(TextOf("field"));
                    break;
                case "hide":
                    Hide();
                    break;
                default:
                    if (_sessions.Find(s => s.Id == TextOf("id")) is { } session)
                        TerminalMessage(action, session, message);
                    break;
            }
        }
        catch (Exception e) { Error(e.Message); }
    }

    private void TerminalMessage(string type, Session session, JsonElement message)
    {
        switch (type)
        {
            case "close":
                Remove(session);
                State();
                break;
            case "restart" when !session.Running:
                if (session.ProfileId is { } id)
                {
                    var profile = _settings.Profiles.SingleOrDefault(p => p.Id == id) ?? session.Profile;
                    Open(profile, true, "다시 실행", true);
                }
                else
                {
                    Remove(session);
                    Open(session.Profile, false, "다시 실행", true);
                    State();
                }
                break;
            case "resize":
                session.Resize(message.GetProperty("cols").GetInt32(), message.GetProperty("rows").GetInt32());
                break;
            case "input":
                session.Input(message.GetProperty("data").GetString() ?? "");
                break;
            case "ack":
                session.Acknowledge();
                break;
            case "copy" when Visible:
                if (message.GetProperty("data").GetString() is { Length: > 0 } text) Clipboard.SetText(text);
                break;
            case "paste" when Visible && session.Running:
                var data = Clipboard.GetText();
                if (data.Length == 0) break;
                if (data.Length > 250000) throw new ArgumentException("한 번에 25만 자 이하로 붙여넣어 주세요.");
                if (data.Any(c => char.IsControl(c) && c != '\t') &&
                    MessageBox.Show(this, "여러 줄 또는 제어 문자를 붙여넣으면 명령이 실행될 수 있습니다. 계속할까요?",
                        "터미널에 붙여넣기", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes) break;
                Post(new { type = "paste", session.Id, data });
                break;
        }
    }

    private void Browse(string field)
    {
        if (field == "directory")
        {
            using var folder = new FolderBrowserDialog { Description = "시작 폴더 선택", UseDescriptionForTitle = true };
            if (folder.ShowDialog(this) == DialogResult.OK) Post(new { type = "path", field, path = folder.SelectedPath });
        }
        else if (field == "process")
        {
            using var app = new OpenFileDialog { Title = "감시할 앱 선택", Filter = "실행 파일 (*.exe)|*.exe" };
            if (app.ShowDialog(this) == DialogResult.OK) Post(new { type = "path", field, path = app.FileName });
        }
    }
}
