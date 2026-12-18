using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;
using MoleShell.Automation;

namespace MoleShell.Activation;

public sealed class SingleInstance : IDisposable
{
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    private const int Listeners = 4;
    private const int SendTimeoutMs = 5000;
    private const int RequestTimeoutMs = 1000;
    private readonly int _sessionId;
    private readonly Mutex? _mutex;
    private readonly CancellationTokenSource _shutdown = new();
    private int _listening;
    private int _disposed;

    internal string PipeName { get; }
    public bool IsPrimary => _mutex != null;

    public SingleInstance(string appId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appId);
        using var identity = WindowsIdentity.GetCurrent();
        using var current = Process.GetCurrentProcess();
        _sessionId = current.SessionId;
        var sid = identity.User?.Value ?? throw new InvalidOperationException("Windows 사용자 ID를 찾을 수 없습니다.");
        var scope = Encoding.UTF8.GetBytes($"{appId}:{sid}:{_sessionId}");
        PipeName = "MoleShell." + Convert.ToHexString(SHA256.HashData(scope));

        // Keep only the primary's handle open. The kernel removes the mutex
        // on exit, including a crash. No ownership tied to the UI thread.
        var mutex = new Mutex(false, @"Local\" + PipeName, out var created);
        if (created)
            _mutex = mutex;
        else
            mutex.Dispose();
    }

    /// <summary>Callbacks run on pool threads. Marshal UI work to the window.</summary>
    public void Listen(Action<LaunchRequest> received)
    {
        ArgumentNullException.ThrowIfNull(received);
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (!IsPrimary || Interlocked.Exchange(ref _listening, 1) != 0)
            throw new InvalidOperationException("기본 인스턴스에서 한 번만 수신을 시작할 수 있습니다.");

        var stop = _shutdown.Token;
        for (var i = 0; i < Listeners; i++)
            _ = Task.Run(() => ListenAsync(received, stop));
    }

    private async Task ListenAsync(Action<LaunchRequest> received, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, Listeners,
                    PipeTransmissionMode.Message, Options);
                await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                if (!GetNamedPipeClientSessionId(pipe.SafePipeHandle, out var session) || session != _sessionId)
                    continue;

                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
                limit.CancelAfter(RequestTimeoutMs);
                // One message per connection. No unbounded read or shell arguments.
                var data = new byte[65];
                var count = await pipe.ReadAsync(data, limit.Token).ConfigureAwait(false);
                if (count == 0 || !pipe.IsMessageComplete)
                    continue;
                var request = Decode(data, count);
                if (request == null || limit.IsCancellationRequested)
                    continue;

                received(request);
                await pipe.WriteAsync(new byte[] { 1 }, limit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { /* Idle peer or application shutdown. */ }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // A broken client or a short overlap with a previous instance
                // must not kill the listener or cause a tight retry loop.
                await Task.Delay(50).ConfigureAwait(false);
            }
        }
    }

    public bool Send(LaunchRequest request)
    {
        if (IsPrimary || _disposed != 0 || request == null)
            return false;
        byte[] data;
        if (request.Event == null)
            data = [request.Show ? (byte)'S' : (byte)'B'];
        else if (!request.Show && NamedEvent.IsValid(request.Event))
            data = Encoding.ASCII.GetBytes("E" + request.Event);
        else
            return false;

        return SendAsync(data).GetAwaiter().GetResult();
    }

    private async Task<bool> SendAsync(byte[] data)
    {
        try
        {
            using var limit = new CancellationTokenSource(SendTimeoutMs);
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, Options,
                TokenImpersonationLevel.Identification);
            // A secondary can start while the primary is still initializing.
            await pipe.ConnectAsync(SendTimeoutMs, limit.Token).ConfigureAwait(false);
            if (!GetNamedPipeServerSessionId(pipe.SafePipeHandle, out var session) || session != _sessionId)
                return false;

            await pipe.WriteAsync(data, limit.Token).ConfigureAwait(false);
            var ack = new byte[1];
            return await pipe.ReadAsync(ack, limit.Token).ConfigureAwait(false) == 1 && ack[0] == 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or TimeoutException or OperationCanceledException or InvalidOperationException)
        {
            return false;
        }
    }

    private static LaunchRequest? Decode(byte[] data, int count)
    {
        if (count == 1 && data[0] is (byte)'S' or (byte)'B')
            return new(data[0] == 'S', null);
        if (data[0] != 'E')
            return null;
        var name = Encoding.ASCII.GetString(data, 1, count - 1);
        return NamedEvent.IsValid(name) ? new(false, name) : null;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        _shutdown.Cancel();
        _shutdown.Dispose();
        _mutex?.Dispose();
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeClientSessionId(SafePipeHandle pipe, out int session);

    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeServerSessionId(SafePipeHandle pipe, out int session);
}
