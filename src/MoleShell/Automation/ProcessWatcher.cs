using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MoleShell.Automation;

public sealed record ProcessTrigger(Profile Profile, bool Start);

/// <summary>
/// Poll sequentially with the current normalized profiles. A trigger describes
/// a transition between zero and one or more instances in this Windows session.
/// </summary>
public sealed class ProcessWatcher
{
    private sealed record Active(string Target, HashSet<int> Pids);
    private readonly int _sessionId;
    private Dictionary<string, Active> _active = new();

    public ProcessWatcher()
    {
        using var current = Process.GetCurrentProcess();
        _sessionId = current.SessionId;
    }

    public ProcessTrigger[] Poll(IEnumerable<Profile> profiles)
    {
        var targets = profiles.Where(p => p.Enabled && p.Process.Length != 0)
            .ToLookup(p => Path.GetFileNameWithoutExtension(p.Process), StringComparer.OrdinalIgnoreCase);
        if (targets.Count == 0)
        {
            _active.Clear();
            return [];
        }

        var next = new Dictionary<string, Active>();
        try
        {
            // Single-app monitoring can filter before allocating Process objects.
            // For multiple app names, share one system snapshot per poll.
            var processes = targets.Count == 1
                ? Process.GetProcessesByName(targets.First().Key)
                : Process.GetProcesses();
            foreach (var process in processes)
            {
                using (process)
                {
                    var name = process.ProcessName;
                    if (!targets.Contains(name) || process.SessionId != _sessionId)
                        continue;

                    string? path = null;
                    foreach (var profile in targets[name])
                    {
                        var target = profile.Process;
                        if (Path.IsPathFullyQualified(target))
                        {
                            path ??= ImagePath(process.Id);
                            // A temporarily unreadable path can keep an already
                            // matched PID alive, but must never start a session.
                            if (path == "" ? Previous(profile)?.Pids.Contains(process.Id) != true
                                : !target.Equals(path, StringComparison.OrdinalIgnoreCase))
                                continue;
                        }
                        if (!next.TryGetValue(profile.Id, out var active))
                            next[profile.Id] = active = new Active(target, []);
                        active.Pids.Add(process.Id);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            // A failed snapshot is not an empty one. Retry with the old state.
            return [];
        }

        var triggers = new List<ProcessTrigger>();
        foreach (var profile in targets.SelectMany(group => group))
        {
            var running = next.ContainsKey(profile.Id);
            if (running != (Previous(profile) is not null) && (running || profile.StopOnExit))
                triggers.Add(new(profile, running));
        }
        _active = next;
        return triggers.ToArray();
    }

    private Active? Previous(Profile profile) =>
        _active.TryGetValue(profile.Id, out var previous) &&
        previous.Target.Equals(profile.Process, StringComparison.OrdinalIgnoreCase)
            ? previous : null;

    private static string ImagePath(int pid)
    {
        const int QueryLimitedInformation = 0x1000;
        using var process = OpenProcess(QueryLimitedInformation, false, pid);
        if (process.IsInvalid)
            return "";

        var length = 1025; // Profile limit plus the terminating NUL
        var buffer = new char[length];
        return QueryFullProcessImageNameW(process, 0, buffer, ref length) ? new string(buffer, 0, length) : "";
    }

    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(int access, bool inherit, int pid);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, int flags,
        [Out] char[] imageName, ref int length);
}
