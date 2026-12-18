using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using MoleShell;

namespace ViewSmoke;

internal sealed partial class Scenario(CoreWebView2 web, MainWindow host, string directory, string? screenshots, RegistryKey user)
{
    private const string Active = "document.querySelector('#tabs .active')?.dataset.id";
    private const string Count = "document.querySelectorAll('#tabs [data-id]').length";
    private const string Detail = "document.querySelector('#detail').textContent";
    private const string Rows = "(document.querySelector('.terminal-pane:not([hidden]) .xterm-rows')?.textContent ?? '').replaceAll('\\u00a0', ' ')";
    private const string Name = "개발 서버 터널";
    private const string Demo = """
        Write-Host ''
        Write-Host '  MoleShell   /   SSH tunnel demo' -ForegroundColor Cyan
        Write-Host ''
        Write-Host '  PS C:\Workspace> ssh -N -L 15432:localhost:5432 dev.example'
        Write-Host ''
        Write-Host '  [local]    127.0.0.1:15432' -ForegroundColor Green
        Write-Host '  [remote]   dev.example:5432' -ForegroundColor Green
        Write-Host ''
        Write-Host '  Press Ctrl+C to stop this demo.' -ForegroundColor DarkGray
        Start-Sleep -Seconds 120
        """;

    public async Task Run()
    {
        await Wait("""
            document.readyState === 'complete' && document.title === 'MoleShell' &&
            document.querySelector('#welcome h1')?.textContent === 'MoleShell' &&
            document.querySelector('#art img')?.naturalWidth > 0 &&
            document.fonts.status === 'loaded' && document.querySelector('#status')?.textContent.length > 0
            """, "Home screen");
        await Script("""
            window.smokeErrors = [];
            window.addEventListener('error', e => smokeErrors.push(e.message));
            window.addEventListener('unhandledrejection', e => smokeErrors.push(String(e.reason)));
            window.chrome.webview.addEventListener('message', e => {
                if (e.data.type === 'error') smokeErrors.push(e.data.message);
                if (e.data.type === 'state') window.smokeState = e.data;
            });
            """);
        Console.WriteLine("PASS  Local WebView2 home, mascot and host handshake");
        await TestLanguages();
        await TestLogin();
        if (screenshots != null) await CaptureMgyProfile(screenshots);
        await SaveProfile();
        await Click("#favorites .favorite");
        await Wait($"{Count} === 1 && {Rows}.includes('dev.example:5432')", "PowerShell profile output");
        var profileId = await Read<string>(Active);
        Console.WriteLine("PASS  Profile editor, persisted settings and PowerShell output");

        await Click("#choose");
        await Click("#chooser [data-shell=cmd]");
        await Wait($"{Count} === 2 && {Detail}.startsWith('CMD') && {Rows}.includes('>')", "CMD prompt");
        var cmdId = await Read<string>(Active);
        var cmdDetail = await Read<string>(Detail);
        await Input("set MOLE_VIEW_TEST=12345\rset /a MOLE_VIEW_TEST*2\r");
        await Wait($"{Rows}.includes('24690')", "CMD calculation");
        await Click($"#tabs [data-id='{profileId}'] .label");
        await Wait($"{Rows}.includes('dev.example:5432')", "Switch to saved terminal");
        await Capture("terminal");
        await Click($"#tabs [data-id='{cmdId}'] .label");
        await Wait($"{Rows}.includes('24690')", "Switch back to CMD");
        await TestLiveLanguageChanges(cmdId);
        await Click("#clear");
        await Wait($"!{Rows}.includes('24690')", "Clear the active terminal");
        Console.WriteLine("PASS  Multiple rendered xterm panes, CMD I/O, switching and clear");

        await Click("#hide");
        await Visibility(false);
        host.Enqueue(new(true, null));
        await Visibility(true);
        await Wait($"{Active} === '{cmdId}' && {Detail} === {Json(cmdDetail)}", "Restore same CMD tab and PID");
        await Input("set /a MOLE_VIEW_TEST*3\r");
        await Wait($"{Rows}.includes('37035')", "Persistent shell state");
        Console.WriteLine("PASS  Hide and restore retain PID and live shell variables");

        await Input("exit 0\r");
        await Wait("!document.querySelector('#stopped').hidden", "Exited session");
        await Click("#restart");
        await Wait($"{Count} === 2 && {Active} !== '{cmdId}' && {Detail}.startsWith('CMD') && {Rows}.includes('>')",
            "Restart in a fresh CMD session");
        await CloseActive(1);
        await CloseActive(0);
        await Wait("!document.querySelector('#welcome').hidden && !document.querySelector('.terminal-pane')",
            "Last tab returns to the home screen");
        await Click("#profiles");
        await Click("#list .profile-row > button:last-child");
        await Wait("document.querySelector('#editor').open", "Edit saved profile");
        await Click("#delete");
        await Click("#yes");
        await Wait("!document.querySelector('#editor').open && !document.querySelector('.favorite')", "Delete profile");
        var errors = await Read<string[]>("window.smokeErrors");
        if (errors.Length != 0)
            throw new Exception(string.Join(Environment.NewLine, errors));
        Console.WriteLine("PASS  Exit, restart, close, edit and delete without UI errors");
    }

    private async Task TestLogin()
    {
        await Click("#settings");
        await Wait("document.querySelector('#options').open && !document.querySelector('#login').checked", "Login defaults off");
        await Script("window.loginStates = []; window.chrome.webview.addEventListener('message', e => { if (e.data.type === 'state') loginStates.push(e.data.login) })");
        await Click("#login");
        await Wait("loginStates.at(-1) === true", "Enable login");
        using var run = user.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (run?.GetValue("MoleShell") as string != $"\"{Application.ExecutablePath}\" --background")
            throw new Exception("Unexpected login command or registry path");
        await Click("#login");
        await Wait("loginStates.at(-1) === false", "Disable login");
        if (run.GetValue("MoleShell") != null) throw new Exception("Startup command was not removed");
        await Click("#options [data-close]");
        Console.WriteLine("PASS  Login settings register and remove the quoted background command in an isolated registry tree");
    }

    private async Task SaveProfile()
    {
        await Click("#add");
        await Wait("document.querySelector('#editor').open", "Profile editor");
        // The example SSH command is previewed only. Save a local Write-Host
        // demonstration instead. No network connection or real host is used.
        await Script($$"""
            const form = document.querySelector('#form');
            const fields = form.elements;
            fields.namedItem('name').value = {{Json(Name)}};
            fields.namedItem('shell').value = 'powershell';
            fields.namedItem('command').value = 'ssh -N -L 15432:localhost:5432 dev.example';
            fields.namedItem('process').value = 'Code.exe';
            fields.namedItem('startEvent').value = 'work.start';
            fields.namedItem('stopEvent').value = 'work.stop';
            form.dispatchEvent(new Event('input', { bubbles: true }));
            """);
        if (screenshots != null)
        {
            // Give the complete automation form room in the documentation image.
            var original = host.ClientSize;
            host.ClientSize = new Size(original.Width, 970);
            await Capture("editor");
            host.ClientSize = original;
        }
        await Script($$"""
            const form = document.querySelector('#form');
            form.elements.namedItem('command').value = {{Json(Demo)}};
            form.elements.namedItem('process').value = '';
            form.dispatchEvent(new Event('input', { bubbles: true }));
            """);
        await Click("#form button[type=submit]");
        await Wait($"!document.querySelector('#editor').open && document.querySelector('.favorite')?.textContent.includes({Json(Name)})",
            "Save profile");
        var settings = new Preferences(directory);
        settings.Load();
        var saved = settings.Profiles.Single();
        if (saved.Name != Name || saved.Shell != "powershell" || saved.StartEvent != "work.start" ||
            saved.StopEvent != "work.stop" || saved.Command.ReplaceLineEndings() != Demo.ReplaceLineEndings())
            throw new Exception("Unexpected saved profile");
    }

    private async Task CloseActive(int remaining)
    {
        await Click("#tabs .active button:last-child");
        await Click("#yes");
        await Wait($"{Count} === {remaining}", "Close terminal");
    }

    private async Task Visibility(bool visible)
    {
        var timer = Stopwatch.StartNew();
        while (host.Visible != visible)
        {
            if (timer.Elapsed > TimeSpan.FromSeconds(5))
                throw new TimeoutException("Change host visibility");
            await Task.Delay(50);
        }
    }

    private async Task Capture(string name)
    {
        if (screenshots == null)
            return;
        await Task.Delay(400);
        if (await Read<bool>($"document.body.innerText.includes({Json(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))})"))
            throw new Exception("Unexpected user directory in preview");
        Directory.CreateDirectory(screenshots);
        await using var file = File.Create(Path.Combine(screenshots, name + ".png"));
        await web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file);
    }

    private Task Input(string text) =>
        Script($"window.chrome.webview.postMessage({{type: 'input', id: {Active}, data: {Json(text)}}});");

    private Task Click(string selector) => Script($$"""
        const target = document.querySelector({{Json(selector)}});
        if (!target || target.disabled || !target.getClientRects().length) throw new Error({{Json("Unavailable: " + selector)}});
        target.click();
        """);

    private static string Json(string text) => JsonSerializer.Serialize(text);
    private Task Script(string body) => Read<bool>("(() => {" + body + "\nreturn true; })()");

    private async Task<T> Read<T>(string expression)
    {
        var script = "(() => { try { return {value:(" + expression +
            ")}; } catch (error) { return {error:String(error)}; } })()";
        var json = await web.ExecuteScriptAsync(script).WaitAsync(TimeSpan.FromSeconds(10));
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.TryGetProperty("error", out var error))
            throw new Exception(error.GetString());
        return document.RootElement.GetProperty("value").Deserialize<T>()!;
    }

    private async Task Wait(string expression, string description)
    {
        var timer = Stopwatch.StartNew();
        while (!await Read<bool>("Boolean(" + expression + ")"))
        {
            if (timer.Elapsed > TimeSpan.FromSeconds(15))
                throw new TimeoutException(description);
            await Task.Delay(80);
        }
    }
}
