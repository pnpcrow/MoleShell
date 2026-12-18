using System.Text;
using MoleShell.Automation;
using MoleShell.Terminal;

namespace MoleShell;

// One live process tree per tab. A hidden or slow renderer must not suspend a tunnel.
internal sealed class Session : IDisposable
{
    private const int PendingLimit = 512 * 1024;
    private const int Packet = 64 * 1024;
    private readonly Queue<string> _pending = new();
    private int _length;
    private bool _truncated;
    private int _inFlight;
    private readonly PtySession _pty;

    public string Id { get; } = Guid.NewGuid().ToString("N");
    public Profile Profile { get; }
    public string? ProfileId { get; }
    public string Shell { get; }
    public int? ExitCode { get; private set; }
    public bool Running => ExitCode == null;
    public int Pid => _pty.ProcessId;
    public string Name => ProfileId != null ? Profile.Name : Shell;
    // Re-evaluate labels on every state update, including for existing tabs.
    private readonly Func<string> _reason;
    public string Reason => _reason();

    public Session(Profile profile, bool saved, Func<string> reason, Action<Session, int> exited)
    {
        Profile = profile;
        ProfileId = saved ? profile.Id : null;
        _reason = reason;
        var launch = ShellLaunch.Resolve(profile);
        Shell = Path.GetFileNameWithoutExtension(launch.Executable).ToLowerInvariant() switch
        {
            "pwsh" => "PowerShell 7",
            "cmd" => "CMD",
            _ => "Windows PowerShell"
        };
        _pty = PtySession.Start(launch.Executable, launch.Arguments, launch.WorkingDirectory,
            120, 30, Append, code => exited(this, code));
    }

    public void Input(string data) => _pty.Write(data);
    public void Resize(int cols, int rows) => _pty.Resize(cols, rows);
    public void MarkExited(int code) => ExitCode = code;
    public void Acknowledge() => _inFlight = Math.Max(0, _inFlight - 1);
    public void ResetRenderer() => _inFlight = 0;

    private void Append(string data)
    {
        lock (_pending)
        {
            _pending.Enqueue(data);
            _length += data.Length;
            while (_length > PendingLimit)
            {
                _length -= _pending.Dequeue().Length;
                _truncated = true;
            }
        }
    }

    // Called only by the UI thread. At most four unacknowledged writes per tab.
    public string? Take()
    {
        if (_inFlight >= 4) return null;
        lock (_pending)
        {
            if (_length == 0) return null;
            var data = new StringBuilder(Math.Min(_length, Packet));
            if (_truncated)
            {
                data.Append("\x18\x1b[0m\r\n").Append(UiText.Truncated).Append("\r\n");
                _truncated = false;
            }
            while (data.Length < Packet && _pending.TryDequeue(out var part))
            {
                data.Append(part);
                _length -= part.Length;
            }
            _inFlight++;
            return data.ToString();
        }
    }

    public void Dispose() => _pty.Dispose();
}
