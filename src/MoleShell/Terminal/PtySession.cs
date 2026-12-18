using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MoleShell.Terminal;

/// <summary>
/// A live terminal independent of its view. Both callbacks run on background
/// threads. The final output is delivered before the exit notification.
/// </summary>
public sealed class PtySession : IDisposable
{
    private const int MaxQueuedBytes = 1024 * 1024;
    private readonly AnonymousPipeServerStream _input = new(PipeDirection.Out);
    private readonly AnonymousPipeServerStream _output = new(PipeDirection.In);
    private readonly ConPty.ConsoleHandle _console;
    private readonly SafeFileHandle _job;
    private readonly SafeProcessHandle _process;
    private readonly Queue<byte[]> _pending = new();
    private int _queuedBytes;
    private ConPty.Coord? _resize;
    private bool _stopping;

    public int ProcessId { get; }

    public static PtySession Start(string executable, string arguments, string workingDirectory,
        int cols, int rows, Action<string> output, Action<int> exited)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
            throw new PlatformNotSupportedException("ConPTY는 Windows 10 버전 1809 이상에서 지원됩니다.");
        return new PtySession(executable, arguments, workingDirectory, cols, rows, output, exited);
    }

    private PtySession(string executable, string arguments, string workingDirectory,
        int cols, int rows, Action<string> output, Action<int> exited)
    {
        try
        {
            _job = ConPty.CreateJob();
            // Release the local copies of ConPTY's pipe ends immediately after
            // CreateProcessW so EOF is observable when the console shuts down.
            using (var read = _input.ClientSafePipeHandle)
            using (var write = _output.ClientSafePipeHandle)
            {
                _console = ConPty.Create(new(cols, rows), read, write);
                (_process, ProcessId) = ConPty.Launch(_console, _job, executable, arguments, workingDirectory);
            }

            var reader = Run("output", () => ReadOutput(output));
            Run("input", WriteInput);
            Run("exit", () =>
            {
                int code = ConPty.WaitForExit(_process);
                Dispose();
                _process.Dispose();
                // Before Windows 11 24H2 ClosePseudoConsole can block while it
                // flushes. Keep draining output on a different thread until EOF.
                _console.Dispose();
                reader.Join();
                try { exited(code); }
                catch (Exception ex) { Trace.TraceError("Terminal exit callback failed: {0}", ex); }
            });
        }
        catch
        {
            Dispose();
            _process?.Dispose();
            _input.Dispose();
            _output.Dispose();
            _console?.Dispose();
            throw;
        }
    }

    private Thread Run(string operation, ThreadStart work)
    {
        var thread = new Thread(work) { IsBackground = true, Name = $"ConPTY {ProcessId} {operation}" };
        thread.Start();
        return thread;
    }

    /// <summary>Queue a whole input event or reject it without writing a partial command.</summary>
    public void Write(string data)
    {
        if (data.Length == 0)
            return;
        lock (_pending)
        {
            if (_stopping)
                return;
            if (_pending.Count >= 4096 || Encoding.UTF8.GetByteCount(data) > MaxQueuedBytes - _queuedBytes)
                throw new InvalidOperationException("터미널 입력이 너무 많습니다. 잠시 후 더 작은 단위로 입력해 주세요.");
            byte[] bytes = Encoding.UTF8.GetBytes(data);
            _pending.Enqueue(bytes);
            _queuedBytes += bytes.Length;
            Monitor.Pulse(_pending);
        }
    }

    /// <summary>Coalesce pending resizes during a window drag.</summary>
    public void Resize(int cols, int rows)
    {
        lock (_pending)
        {
            if (_stopping)
                return;
            _resize = new(cols, rows);
            Monitor.Pulse(_pending);
        }
    }

    private void WriteInput()
    {
        try
        {
            while (true)
            {
                byte[]? data;
                ConPty.Coord? resize;
                lock (_pending)
                {
                    while (!_stopping && _pending.Count == 0 && _resize is null)
                        Monitor.Wait(_pending);
                    if (_stopping)
                        return;
                    resize = _resize;
                    _resize = null;
                    if (_pending.TryDequeue(out data))
                        _queuedBytes -= data.Length;
                }

                if (resize is { } size)
                    ConPty.ResizePseudoConsole(_console, size);
                if (data != null)
                    _input.Write(data, 0, data.Length);
            }
        }
        catch (IOException) { /* Broken pipe during shutdown. */ }
        catch (ObjectDisposedException) { /* The shell exited during resize. */ }
        finally
        {
            _input.Dispose();
        }
    }

    private void ReadOutput(Action<string> output)
    {
        try
        {
            // Decode across pipe reads, including a split multibyte character.
            var decoder = Encoding.UTF8.GetDecoder();
            var bytes = new byte[16384];
            var chars = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length)];
            int count;
            do
            {
                count = _output.Read(bytes, 0, bytes.Length);
                int length = decoder.GetChars(bytes, 0, count, chars, 0, flush: count == 0);
                if (length > 0)
                    output(new string(chars, 0, length));
            }
            while (count > 0);
        }
        catch (IOException) { /* Broken pipe during shutdown. */ }
        catch (Exception ex)
        {
            Trace.TraceError("Terminal output failed: {0}", ex);
            Dispose();
        }
        finally
        {
            _output.Dispose();
        }
    }

    /// <summary>Stop this process tree. Pipe draining and console teardown happen off the UI thread.</summary>
    public void Dispose()
    {
        lock (_pending)
        {
            if (_stopping)
                return;
            _stopping = true;
            _pending.Clear();
            Monitor.Pulse(_pending);
        }
        _job?.Dispose();
    }
}
