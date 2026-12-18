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
    private readonly RegistryKey _user = user ?? Registry.CurrentUser;

    public Profile[] Profiles { get; private set; } = [];

    public void Load()
    {
        Directory.CreateDirectory(directory);
        if (!File.Exists(_file)) return;
        Profiles = Profile.Normalize(JsonSerializer.Deserialize<Profile[]>(File.ReadAllText(_file), Json)
            ?? throw new JsonException("프로필 목록을 읽을 수 없습니다."));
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
            if (LoginCommand.Length > 260) throw new InvalidOperationException("자동 시작에 등록할 실행 파일 경로가 너무 깁니다.");
            run.SetValue(ValueName, LoginCommand);
        }
        else if (LoginEnabled) run.DeleteValue(ValueName, false);
    }
}
