using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MoleShell.Terminal;

/// <summary>Win32 bindings and the short-lived process creation state for a ConPTY.</summary>
internal static class ConPty
{
    private const int JobObjectExtendedLimitInformation = 9;
    private const uint KillOnJobClose = 0x2000;
    private const uint ExtendedStartupInfoPresent = 0x80000;
    private const uint UseStdHandles = 0x100;
    private const uint CreateSuspended = 0x4;
    private const nuint PseudoConsoleAttribute = 0x20016;

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct Coord(int cols, int rows)
    {
        public readonly short X = (short)Math.Clamp(cols, 1, 1000);
        public readonly short Y = (short)Math.Clamp(rows, 1, 1000);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public uint X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        public ushort ShowWindow, ReservedSize;
        public nint Reserved2, StdInput, StdOutput, StdError;
        public nint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public nint Process, Thread;
        public int ProcessId, ThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
        public ulong ReadOperations, WriteOperations, OtherOperations;
        public ulong ReadTransfers, WriteTransfers, OtherTransfers;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    internal sealed class ConsoleHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public ConsoleHandle() : base(true) { }

        protected override bool ReleaseHandle()
        {
            ClosePseudoConsole(handle);
            return true;
        }
    }

    internal static ConsoleHandle Create(Coord size, SafePipeHandle input, SafePipeHandle output)
    {
        Marshal.ThrowExceptionForHR(CreatePseudoConsole(size, input, output, 0, out var console));
        return console;
    }

    internal static SafeFileHandle CreateJob()
    {
        var job = CreateJobObjectW(0, null);
        var limits = new ExtendedLimits { LimitFlags = KillOnJobClose };
        if (job.IsInvalid || !SetInformationJobObject(job, JobObjectExtendedLimitInformation,
                ref limits, Marshal.SizeOf<ExtendedLimits>()))
        {
            var error = new Win32Exception();
            job.Dispose();
            throw error;
        }
        return job;
    }

    internal static (SafeProcessHandle Process, int Pid) Launch(ConsoleHandle console, SafeFileHandle job,
        string executable, string arguments, string directory)
    {
        nuint bytes = 0;
        InitializeProcThreadAttributeList(0, 1, 0, ref bytes);
        if (bytes == 0)
            throw new Win32Exception();

        var list = Marshal.AllocHGlobal(checked((int)bytes));
        bool initialized = false;
        try
        {
            initialized = InitializeProcThreadAttributeList(list, 1, 0, ref bytes);
            if (!initialized ||
                !UpdateProcThreadAttribute(list, 0, PseudoConsoleAttribute, console.DangerousGetHandle(),
                    (nuint)IntPtr.Size, 0, 0))
                throw new Win32Exception();

            // Explicitly null stdio so redirected handles from the parent process
            // cannot take precedence over the pseudoconsole (microsoft/terminal#11276).
            var info = new StartupInfoEx
            {
                Size = Marshal.SizeOf<StartupInfoEx>(),
                Attributes = list,
                Flags = UseStdHandles
            };
            var command = new StringBuilder($"\"{executable}\" {arguments}");
            // The Store build of pwsh shares a package job across all tabs. Using
            // PROC_THREAD_ATTRIBUTE_JOB_LIST would try to reparent that job and
            // fail on the second tab. Nest our private job underneath it instead.
            if (!CreateProcessW(executable, command, 0, 0, false, ExtendedStartupInfoPresent | CreateSuspended,
                    0, directory, ref info, out var child))
                throw new Win32Exception();

            using var thread = new SafeFileHandle(child.Thread, true);
            var process = new SafeProcessHandle(child.Process, true);
            if (!AssignProcessToJobObject(job, process) || ResumeThread(thread) == uint.MaxValue)
            {
                var error = new Win32Exception();
                TerminateProcess(process, 1);
                process.Dispose();
                throw error;
            }
            return (process, child.ProcessId);
        }
        finally
        {
            if (initialized)
                DeleteProcThreadAttributeList(list);
            Marshal.FreeHGlobal(list);
            GC.KeepAlive(console);
        }
    }

    internal static int WaitForExit(SafeProcessHandle process)
    {
        if (WaitForSingleObject(process, uint.MaxValue) == 0 && GetExitCodeProcess(process, out int code))
            return code;
        return -1;
    }

    [DllImport("kernel32.dll")]
    private static extern int CreatePseudoConsole(Coord size, SafePipeHandle input, SafePipeHandle output,
        uint flags, out ConsoleHandle console);

    [DllImport("kernel32.dll")]
    private static extern void ClosePseudoConsole(nint console);

    [DllImport("kernel32.dll")]
    internal static extern int ResizePseudoConsole(ConsoleHandle console, Coord size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateJobObjectW(nint attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass,
        ref ExtendedLimits info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(nint list, int count, uint flags, ref nuint bytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(nint list, uint flags, nuint attribute, nint value,
        nuint size, nint previous, nint result);

    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(nint list);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CreateProcessW(string executable, StringBuilder command, nint processAttributes,
        nint threadAttributes, bool inheritHandles, uint flags, nint environment, string directory,
        ref StartupInfoEx startup, out ProcessInformation child);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint ResumeThread(SafeFileHandle thread);

    [DllImport("kernel32.dll")]
    private static extern bool TerminateProcess(SafeProcessHandle process, uint code);

    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(SafeProcessHandle process, uint timeout);

    [DllImport("kernel32.dll")]
    private static extern bool GetExitCodeProcess(SafeProcessHandle process, out int code);
}
