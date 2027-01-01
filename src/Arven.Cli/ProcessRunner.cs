using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Arven.Cli;

internal sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError, bool TimedOut, bool Cancelled, bool OutputLimitExceeded);

internal static class ProcessRunner
{
    private const int OutputLimit = 1_048_576;

    public static async Task<ProcessResult> RunAsync(string executable, IEnumerable<string> arguments, string directory, CancellationToken cancellation, int timeoutSeconds = 60)
    {
        var start = new ProcessStartInfo(executable) {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["BLOOD_NO_VERDICT_CACHE"] = "1";
        using var descendants = OperatingSystem.IsWindows() ? WindowsJob.Create() : null;
        using var child = Process.Start(start) ?? throw new IOException("Cannot start backend process.");
        try { descendants?.Attach(child); }
        catch {
            try { if (!child.HasExited) child.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            throw;
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellation);
        var exceeded = 0;
        void Stop()
        {
            descendants?.Terminate();
            try { if (!child.HasExited) child.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { } // The process can exit between the check and kill.
        }
        async Task<string> DrainAsync(StreamReader reader)
        {
            var text = new StringBuilder();
            var buffer = new char[4096];
            int count;
            try {
                while ((count = await reader.ReadAsync(buffer.AsMemory(), linked.Token)) != 0) {
                    var room = OutputLimit - text.Length;
                    text.Append(buffer, 0, Math.Min(count, room));
                    if (count > room) { Interlocked.Exchange(ref exceeded, 1); Stop(); }
                }
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
            return text.ToString();
        }
        using var cancellationRegistration = linked.Token.Register(Stop);
        var stdout = DrainAsync(child.StandardOutput);
        var stderr = DrainAsync(child.StandardError);
        var stopped = false;
        try {
            await child.WaitForExitAsync(linked.Token);
            await Task.WhenAll(stdout, stderr).WaitAsync(linked.Token);
        }
        catch (OperationCanceledException) { stopped = true; Stop(); await child.WaitForExitAsync(); }
        stopped |= linked.IsCancellationRequested;
        var streams = await Task.WhenAll(stdout, stderr);
        if (descendants is not null) {
            descendants.Terminate();
            await descendants.WaitForExitAsync();
        }
        return new(child.ExitCode, streams[0], streams[1], stopped && timeout.IsCancellationRequested && !cancellation.IsCancellationRequested,
            stopped && cancellation.IsCancellationRequested, exceeded != 0);
    }

    private sealed class WindowsJob(SafeFileHandle handle) : IDisposable
    {
        private const uint KillOnClose = 0x00002000;

        public static WindowsJob Create()
        {
            var handle = CreateJobObjectW(IntPtr.Zero, null);
            if (handle.IsInvalid) { var error = Marshal.GetLastPInvokeError(); handle.Dispose(); throw new Win32Exception(error, "Cannot create the backend process group."); }
            var limits = new ExtendedLimits(KillOnClose);
            if (!SetInformationJobObject(handle, 9, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>())) {
                var error = Marshal.GetLastPInvokeError(); handle.Dispose(); throw new Win32Exception(error, "Cannot configure the backend process group.");
            }
            return new(handle);
        }

        public void Attach(Process process)
        {
            if (AssignProcessToJobObject(handle, process.SafeHandle)) return;
            var error = Marshal.GetLastPInvokeError();
            if (!process.HasExited) throw new Win32Exception(error, "Cannot track the backend process group.");
        }

        public void Terminate() => _ = TerminateJobObject(handle, 1);
        public void Dispose() => handle.Dispose();

        public async Task WaitForExitAsync()
        {
            var elapsed = Stopwatch.StartNew();
            while (true) {
                if (!QueryInformationJobObject(handle, 1, out var accounting, (uint)Marshal.SizeOf<BasicAccounting>(), out _))
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "Cannot inspect backend process cleanup.");
                if (accounting.ActiveProcesses == 0) return;
                if (elapsed.Elapsed > TimeSpan.FromSeconds(2)) throw new IOException("The backend process group did not terminate within two seconds.");
                await Task.Delay(10);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BasicLimits
        {
            public long ProcessUserTime, JobUserTime;
            public uint Flags;
            public UIntPtr MinimumWorkingSet, MaximumWorkingSet;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass, SchedulingClass;
            public BasicLimits(uint flags) { this = default; Flags = flags; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoCounters
        {
            public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ExtendedLimits
        {
            public BasicLimits Basic;
            public IoCounters Io;
            public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
            public ExtendedLimits(uint flags) { this = default; Basic = new(flags); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BasicAccounting
        {
            public long UserTime, KernelTime, PeriodUserTime, PeriodKernelTime;
            public uint PageFaults, TotalProcesses, ActiveProcesses, TerminatedProcesses;
            public BasicAccounting() { this = default; }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, string? name);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetInformationJobObject(SafeFileHandle job, int informationClass, ref ExtendedLimits information, uint length);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryInformationJobObject(SafeFileHandle job, int informationClass, out BasicAccounting information, uint length, out uint returnedLength);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);
    }
}
