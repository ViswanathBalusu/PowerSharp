// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace PowerSharp.Fuzz.Workers;

/// <summary>
/// A Windows job object (created and used only on Windows: the declarations below name <c>kernel32.dll</c>, which no other platform has) that holds one worker process (FR-TST-501): the operating system enforces the limits, and closing the job, which
/// the operating system does when the fuzz tool itself is killed, kills the worker (<c>JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE</c>).
/// </summary>
/// <remarks>
/// <para>
/// The limits are a limit on the committed memory of the process (an allocation past it fails, which the runtime reports as an
/// <see cref="OutOfMemoryException"/> or ends the process with), a limit on the user-mode processor time of the process (past it the
/// operating system terminates the process; <see cref="TerminatedByLimit"/> says so) and one active process (the worker cannot start a
/// process of its own). The tool, unlike library code, may use the operating system directly (spec 36 section 4.10); the calls are
/// <c>DllImport</c> declarations with blittable signatures only, so they are safe for trimming and native AOT and need no unsafe code (the generated code of <c>LibraryImport</c> is unsafe, which only four assemblies may be).
/// </para>
/// </remarks>
internal sealed class WindowsJobObject : IDisposable
{
    private const int ExtendedLimitInformation = 9;
    private const int BasicAccountingInformation = 1;

    private const uint LimitProcessTime = 0x00000002;
    private const uint LimitActiveProcess = 0x00000008;
    private const uint LimitProcessMemory = 0x00000100;
    private const uint LimitKillOnJobClose = 0x00002000;

    private nint _handle;

    private WindowsJobObject(nint handle)
    {
        _handle = handle;
    }

    /// <summary>Creates a job with the limits and puts the process in it.</summary>
    /// <param name="process">The handle of the worker process, which has just been started and has started nothing.</param>
    /// <param name="memoryBytes">The most committed memory the process may hold.</param>
    /// <param name="cpuTime">The most user-mode processor time the process may use in its life; at least one tick.</param>
    /// <returns>The job.</returns>
    /// <exception cref="InvalidOperationException">The job could not be created, limited or joined.</exception>
    public static WindowsJobObject Create(nint process, long memoryBytes, TimeSpan cpuTime)
    {
        nint handle = CreateJobObjectW(0, 0);
        if (handle == 0)
        {
            throw Failure("create the job object");
        }

        var job = new WindowsJobObject(handle);
        try
        {
            var information = new ExtendedLimits
            {
                Basic = new BasicLimits
                {
                    PerProcessUserTimeLimit = Math.Max(1L, cpuTime.Ticks),
                    LimitFlags = LimitProcessTime | LimitActiveProcess | LimitProcessMemory | LimitKillOnJobClose,
                    ActiveProcessLimit = 1,
                },
                ProcessMemoryLimit = checked((nuint)memoryBytes),
            };
            if (SetInformationJobObject(handle, ExtendedLimitInformation, ref information, (uint)Unsafe.SizeOf<ExtendedLimits>()) == 0)
            {
                throw Failure("set the limits of the job object");
            }

            if (AssignProcessToJobObject(handle, process) == 0)
            {
                throw Failure("put the worker in the job object");
            }

            return job;
        }
        catch
        {
            job.Dispose();
            throw;
        }
    }

    /// <summary>Gets a value indicating whether the operating system terminated a process of the job for exceeding a limit.</summary>
    public bool TerminatedByLimit
    {
        get
        {
            var accounting = default(Accounting);
            return _handle != 0
                && QueryInformationJobObject(_handle, BasicAccountingInformation, ref accounting, (uint)Unsafe.SizeOf<Accounting>(), 0) != 0
                && accounting.TotalTerminatedProcesses > 0;
        }
    }

    /// <summary>Closes the job, which kills the worker if it still runs.</summary>
    public void Dispose()
    {
        nint handle = Interlocked.Exchange(ref _handle, 0);
        if (handle != 0)
        {
            _ = CloseHandle(handle);
        }
    }

    private static InvalidOperationException Failure(string what)
    {
        var inner = new Win32Exception(Marshal.GetLastPInvokeError());
        return new InvalidOperationException($"The operating system could not {what}: {inner.Message}", inner);
    }

    // DllImport with blittable parameters and results only (nint, uint, int, ref to a blittable struct): the runtime needs no marshalling
    // code for them, so the declarations are safe for trimming and native AOT. LibraryImport is not used because its generated code is
    // unsafe, and unsafe code is allowed in four assemblies only (spec 02 section 5, FR-PLT-026).
    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern nint CreateJobObjectW(nint attributes, nint name);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern int SetInformationJobObject(nint job, int informationClass, ref ExtendedLimits information, uint length);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern int QueryInformationJobObject(nint job, int informationClass, ref Accounting information, uint length, nint returnLength);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern int AssignProcessToJobObject(nint job, nint process);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern int CloseHandle(nint handle);

    // JOBOBJECT_BASIC_LIMIT_INFORMATION.
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION, with IO_COUNTERS written out.
    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }

    // JOBOBJECT_BASIC_ACCOUNTING_INFORMATION.
    [StructLayout(LayoutKind.Sequential)]
    private struct Accounting
    {
        public long TotalUserTime;
        public long TotalKernelTime;
        public long ThisPeriodTotalUserTime;
        public long ThisPeriodTotalKernelTime;
        public uint TotalPageFaultCount;
        public uint TotalProcesses;
        public uint ActiveProcesses;
        public uint TotalTerminatedProcesses;
    }
}
