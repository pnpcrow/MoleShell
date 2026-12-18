using System.Text.Json;
using Microsoft.Win32;
using MoleShell.Automation;

namespace MoleShell;

internal sealed class Preferences(string directory, RegistryKey? user = null)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "MoleShell";
    private static readonly string LoginCommand = $"\"{Application.ExecutablePath}\" --background";
    private readonly string _file = Path.Combine(directory, "profiles.json");
    private readonly string _languageFile = Path.Combine(directory, "language.txt");
    private readonly RegistryKey _user = user ?? Registry.CurrentUser;

    public Profile[] Profiles { get; private set; } = [];

    // Read independently so a missing or damaged language preference can
    // never prevent startup profiles from running (or vice versa).
    public string ReadLanguage()
    {
        try
        {
            if (File.Exists(_languageFile) && new FileInfo(_languageFile).Length <= 32)
            {
                var language = File.ReadAllText(_languageFile).Trim();
                if (UiText.Supports(language)) return language;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return "auto";
    }

    public void SaveLanguage(string language)
    {
        if (!UiText.Supports(language)) throw new ArgumentException(UiText.UnknownLanguage);
        var temp = _languageFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(temp, language);
            File.Move(temp, _languageFile, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException(UiText.LanguageSaveFailed, ex);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public void Load()
    {
        Directory.CreateDirectory(directory);
        if (!File.Exists(_file)) return;
        Profiles = Profile.Normalize(JsonSerializer.Deserialize<Profile[]>(File.ReadAllText(_file), Json)
            ?? throw new JsonException(UiText.InvalidProfileList));
    }

    public void Save(IEnumerable<Profile> profiles)
    {
        var next = Profile.Normalize(profiles);
        var temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(next, new JsonSerializerOptions(Json) { WriteIndented = true }));
            if (File.Exists(_file)) File.Replace(temp, _file, _file + ".bak");
            else File.Move(temp, _file);
            Profiles = next;
        }
        finally { File.Delete(temp); }
    }

    public bool LoginEnabled
    {
        get
        {
            using var run = _user.OpenSubKey(RunPath);
            return run?.GetValue(ValueName) is string command &&
                string.Equals(command, LoginCommand, StringComparison.OrdinalIgnoreCase);
        }
    }

    public void SetLogin(bool enabled)
    {
        using var run = _user.CreateSubKey(RunPath);
        if (enabled)
        {
            if (LoginCommand.Length > 260) throw new InvalidOperationException(UiText.LoginPathTooLong);
            run.SetValue(ValueName, LoginCommand);
        }
        else if (LoginEnabled) run.DeleteValue(ValueName, false);
    }
}
