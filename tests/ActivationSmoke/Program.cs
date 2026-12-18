using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using MoleShell.Activation;

if (args is ["--secondary", var scope, .. var invocation])
{
    using var instance = new SingleInstance(scope);
    if (instance.IsPrimary)
        return 2;
    Console.WriteLine("secondary");
    var request = LaunchRequest.Parse(invocation);
    if (request == null)
        return 3;
    return instance.Send(request) ? 0 : 4;
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new Exception(message);
}

static async Task Invoke(string id, string[] arguments, Action? ready = null, int expectedCode = 0)
{
    var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "ActivationSmoke.exe"))
    {
        UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
        ArgumentList = { "--secondary", id }
    };
    foreach (var arg in arguments)
        info.ArgumentList.Add(arg);
    using var process = Process.Start(info)!;
    try
    {
        var status = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(6));
        Check(status == "secondary", "Child must be a secondary");
        ready?.Invoke();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Check(process.ExitCode == expectedCode, $"Child returned {process.ExitCode} for {string.Join(' ', arguments)}");
    }
    finally { if (!process.HasExited) process.Kill(); }
}

static NamedPipeClientStream Client(string name) =>
    new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

static async Task RejectPacket(string pipeName, byte[] bytes)
{
    using var client = Client(pipeName);
    using var limit = new CancellationTokenSource(3000);
    await client.ConnectAsync(limit.Token);
    try
    {
        await client.WriteAsync(bytes, limit.Token);
        Check(await client.ReadAsync(new byte[1], limit.Token) == 0, "Malformed packet got an ACK");
    }
    catch (IOException) { /* Server disconnected */ }
}

Check(LaunchRequest.Parse([]) == new LaunchRequest(true, null), "Show");
Check(LaunchRequest.Parse(["--background"]) == new LaunchRequest(false, null), "Background");
Check(LaunchRequest.Parse(["--event", "a"]) == new LaunchRequest(false, "a"), "Named event");
Check(LaunchRequest.Parse(["moleshell://event/a"]) == new LaunchRequest(false, "a"), "URI");
string[][] invalid = [
    ["--background", "extra"], ["--event"], ["--event", "go", "extra"], ["--event", "a;b"],
    ["moleshell://event/test?run=foo"], ["moleshell://event/X", "--event", "Y"], ["cmd.exe"]
];
foreach (var argsToParse in invalid)
    Check(LaunchRequest.Parse(argsToParse) == null, "Malformed invocation accepted");
Console.WriteLine("PASS  CLI parsing and malformed activations");

var id = $"MoleShell.ActivationSmoke.{Guid.NewGuid():N}";
var messages = new ConcurrentQueue<LaunchRequest>();
using var primary = new SingleInstance(id);
using var secondary = new SingleInstance(id);
using var unrelated = new SingleInstance(id + ".independent");
Check(primary.IsPrimary && !secondary.IsPrimary && unrelated.IsPrimary, "App-scoped lifetime");
Check(!secondary.Send(new(true, "x")) && !secondary.Send(new(false, "a;b")), "Refuse invalid requests");

await Invoke(id, ["--event", "work.on"], () =>
{
    // The child is already waiting before the primary creates its first pipe.
    Thread.Sleep(250);
    primary.Listen(messages.Enqueue);
});
await Invoke(id, ["moleshell://event/work.off"]);
await Invoke(id, []);
await Invoke(id, ["--background"]);
await Invoke(id, ["--event", "x;cmd"], expectedCode: 3);
Check(messages.SequenceEqual([
    new LaunchRequest(false, "work.on"), new LaunchRequest(false, "work.off"),
    new LaunchRequest(true, null), new LaunchRequest(false, null)
]), "Secondary activation order and delivery");
Console.WriteLine("PASS  Separate child processes, delayed server startup and ACKs");

messages.Clear();
foreach (var text in new[] { "E", "Ewrong;cmd", "Sarg", "Barg", "X", "E" + new string('x', 65),
    "E" + new string('x', 64) + "#extra", "E" + new string('x', 1024), "Ename\0xxx", "E한글" })
    await RejectPacket(primary.PipeName, Encoding.UTF8.GetBytes(text));
Check(messages.IsEmpty, "Rejected messages must not invoke the handler");
using (var stalled = Client(primary.PipeName))
{
    await stalled.ConnectAsync(3000);
    var longest = new string('a', 64);
    Check(secondary.Send(new(false, longest)), "A silent client must not block other requests");
    Check(messages.TryDequeue(out var received) && received.Event == longest, "64-byte event");
    using var deadline = new CancellationTokenSource(3500);
    try { Check(await stalled.ReadAsync(new byte[1], deadline.Token) == 0, "Stalled peer should be disconnected"); }
    catch (IOException) { /* Disconnected */ }
}
Console.WriteLine("PASS  Invalid frames, overlong input and idle-client timeout");

var burst = Enumerable.Range(1, 12).Select(i => $"launch{i}").ToArray();
await Task.WhenAll(burst.Select(name => Invoke(id, ["--event", name])));
Check(messages.Count == burst.Length && messages.Select(x => x.Event).ToHashSet().SetEquals(burst), "Concurrent delivery");
Console.WriteLine("PASS  Concurrent activations arrive exactly once");
primary.Dispose();
primary.Dispose();
using var replacement = new SingleInstance(id);
Check(replacement.IsPrimary, "Mutex remains open after disposal");
messages.Clear();
replacement.Listen(messages.Enqueue);
await Invoke(id, ["--event", "again"]);
Check(messages.Single().Event == "again", "Restart activation");
Console.WriteLine("PASS  Cleanup and immediate primary restart");
return 0;
