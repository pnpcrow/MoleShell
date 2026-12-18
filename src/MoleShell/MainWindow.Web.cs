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
                    CoreWebView2ProcessFailedKind.RenderProcessExited) OnUi(() => ViewFailed(view, UiText.ViewStopped));
            };
            core.NavigationCompleted += (_, e) =>
            {
                if (!e.IsSuccess) OnUi(() => ViewFailed(view, UiText.ResourcesMissing));
            };
            core.Navigate(Origin);
        }
        catch (Exception e)
        {
            if (!_quitting) ViewFailed(view, $"{UiText.CheckRuntime}\n{e.Message}");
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
        Dialogs.Warn($"{message}\n{UiText.Reopen}");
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
        _tray.Text = count == 0 ? "MoleShell" : UiText.Running(count);
        UpdateFlush();
        if (!_ready) return;
        Post(new
        {
            type = "state", focus, saved, login = _settings.LoginEnabled,
            language = UiText.Language, locale = UiText.Locale,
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
                    Open(profile, true, UiText.Manual, true);
                    break;
                case "save":
                    var next = message.GetProperty("profile").Deserialize<Profile>(Preferences.Json)
                        ?? throw new ArgumentException(UiText.InvalidProfile);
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
                    _settings.SetLogin(message.GetProperty("enabled").GetBoolean());
                    State();
                    break;
                case "language":
                    var language = TextOf("language");
                    _settings.SaveLanguage(language);
                    ApplyLanguage(language);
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
                    Open(profile, true, UiText.Restart, true);
                }
                else
                {
                    Remove(session);
                    Open(session.Profile, false, UiText.Restart, true);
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
                if (data.Length > 250000) throw new ArgumentException(UiText.PasteTooLong);
                if (data.Any(c => char.IsControl(c) && c != '\t') &&
                    !Dialogs.Confirm(this, UiText.PasteTitle, UiText.ConfirmPaste, UiText.Paste)) break;
                Post(new { type = "paste", session.Id, data });
                break;
        }
    }

    private void Browse(string field)
    {
        if (field == "directory")
        {
            using var folder = new FolderBrowserDialog { Description = UiText.ChooseDirectory, UseDescriptionForTitle = true };
            if (folder.ShowDialog(this) == DialogResult.OK) Post(new { type = "path", field, path = folder.SelectedPath });
        }
        else if (field == "process")
        {
            using var app = new OpenFileDialog { Title = UiText.ChooseProcess, Filter = $"{UiText.Executables} (*.exe)|*.exe" };
            if (app.ShowDialog(this) == DialogResult.OK) Post(new { type = "path", field, path = app.FileName });
        }
    }
}
