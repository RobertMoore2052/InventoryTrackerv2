using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace InventoryTracker.Launcher;

internal sealed class WindowsProcessJob : IDisposable
{
    private const uint KillOnJobClose = 0x00002000;
    private const int ExtendedLimitInformation = 9;

    private const uint ExtendedStartupInfoPresent = 0x00080000;
    private const int JobListAttribute = 0x0002000D;

    private readonly SafeFileHandle _handle;

    public WindowsProcessJob()
    {
        _handle = CreateJobObjectW(IntPtr.Zero, null);

        if (_handle.IsInvalid)
        {
            var error = new Win32Exception(
                Marshal.GetLastWin32Error());

            _handle.Dispose();
            throw error;
        }

        var information = new JobExtendedLimitInformation();

        information.BasicLimitInformation.LimitFlags =
            KillOnJobClose;

        if (!SetInformationJobObject(
            _handle,
            ExtendedLimitInformation,
            ref information,
            (uint)Marshal.SizeOf<JobExtendedLimitInformation>()))
        {
            var error = new Win32Exception(
                Marshal.GetLastWin32Error());

            _handle.Dispose();
            throw error;
        }
    }

    public Process StartApplication(string executablePath)
    {
        nuint attributeSize = 0;

        InitializeProcThreadAttributeList(
            IntPtr.Zero, 1, 0, ref attributeSize);

        if (attributeSize == 0)
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error());
        }

        IntPtr attributes = IntPtr.Zero;
        IntPtr jobList = IntPtr.Zero;

        bool initialized = false;

        try
        {
            attributes = Marshal.AllocHGlobal(
                checked((int)attributeSize));

            jobList = Marshal.AllocHGlobal(IntPtr.Size);

            if (!InitializeProcThreadAttributeList(
                attributes, 1, 0, ref attributeSize))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error());
            }

            initialized = true;

            Marshal.WriteIntPtr(
                jobList,
                _handle.DangerousGetHandle());

            if (!UpdateProcThreadAttribute(
                attributes,
                0,
                (nuint)JobListAttribute,
                jobList,
                (nuint)IntPtr.Size,
                IntPtr.Zero,
                IntPtr.Zero))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error());
            }

            var startup = new StartupInfoEx
            {
                StartupInfo = new StartupInfo
                {
                    Size = (uint)Marshal.SizeOf<StartupInfoEx>()
                },
                AttributeList = attributes
            };

            var arguments = new StringBuilder(
                $"\"{executablePath}\" --environment Standalone");

            if (!CreateProcessW(
                executablePath,
                arguments,
                IntPtr.Zero,
                IntPtr.Zero,
                false,
                ExtendedStartupInfoPresent,
                IntPtr.Zero,
                Path.GetDirectoryName(executablePath)!,
                ref startup,
                out var processInfo))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error());
            }

            try
            {
                return Process.GetProcessById(
                    (int)processInfo.ProcessId);
            }
            finally
            {
                CloseHandle(processInfo.ThreadHandle);
                CloseHandle(processInfo.ProcessHandle);
            }
        }
        finally
        {
            if (initialized)
            {
                DeleteProcThreadAttributeList(attributes);
            }

            if (jobList != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(jobList);
            }

            if (attributes != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(attributes);
            }
        }
    }

    public void Dispose()
    {
        _handle.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobBasicLimitInformation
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

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobExtendedLimitInformation
    {
        public JobBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public uint Size;
        public IntPtr Reserved;
        public IntPtr Desktop;
        public IntPtr Title;
        public uint X;
        public uint Y;
        public uint XSize;
        public uint YSize;
        public uint XCountChars;
        public uint YCountChars;
        public uint FillAttribute;
        public uint Flags;
        public ushort ShowWindow;
        public ushort ReservedSize;
        public IntPtr ReservedPointer;
        public IntPtr StandardInput;
        public IntPtr StandardOutput;
        public IntPtr StandardError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public StartupInfo StartupInfo;
        public IntPtr AttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr ProcessHandle;
        public IntPtr ThreadHandle;
        public uint ProcessId;
        public uint ThreadId;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode,
        SetLastError = true, ExactSpelling = true)]
    private static extern SafeFileHandle CreateJobObjectW(
        IntPtr attributes,
        string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(
        SafeFileHandle job,
        int informationClass,
        ref JobExtendedLimitInformation information,
        uint informationLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool InitializeProcThreadAttributeList(
        IntPtr attributeList,
        int attributeCount,
        uint flags,
        ref nuint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateProcThreadAttribute(
        IntPtr attributeList,
        uint flags,
        nuint attribute,
        IntPtr value,
        nuint size,
        IntPtr previousValue,
        IntPtr returnSize);

    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(
        IntPtr attributeList);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode,
        SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcessW(
        string applicationName,
        StringBuilder commandLine,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint creationFlags,
        IntPtr environment,
        string currentDirectory,
        ref StartupInfoEx startupInfo,
        out ProcessInformation processInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
