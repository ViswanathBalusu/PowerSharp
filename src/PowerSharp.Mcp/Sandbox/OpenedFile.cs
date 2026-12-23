// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PowerSharp.Mcp.Sandbox;

/// <summary>
/// What only the operating system knows about a file: its kind before it is opened, and its real path after that. .NET has no API for either. The
/// declarations take plain buffers and handles, so they need no unsafe code and no stubs at run time.
/// </summary>
internal static class OpenedFile
{
    private const int LongestPath = 32 * 1024;
    private const int KindMask = 0xF000;
    private const int RegularFile = 0x8000;

    /// <summary>
    /// Tells whether a path is an ordinary file. Opening a named pipe on Unix waits until somebody writes into it, and opening a device can do anything. On
    /// Windows pipes and devices are in no directory, and the check of the path refuses their names.
    /// </summary>
    internal static bool IsRegular(string path)
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            return true;
        }

        byte[] name = ToNative(path);
        byte[] status = new byte[1024];
        try
        {
            // The mode is a 16-bit number in both structures: at offset 28 of statx, which is the same for every processor, and at offset 4 of stat.
            (int result, int offset) = OperatingSystem.IsLinux() ? (LinuxStatus(-100, name, 0, 1, status), 28)
                : RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? (MacStatus(name, status), 4)
                : (MacStatus64(name, status), 4);
            return result == 0 && (BitConverter.ToUInt16(status, offset) & KindMask) == RegularFile;
        }
        catch (EntryPointNotFoundException)
        {
            // A C library from before 2018 (glibc) or 2024 (musl). What cannot be checked is not opened.
            return false;
        }
    }

    /// <summary>Gets the path of an open file without links, or <see langword="null"/> where the system does not tell (macOS).</summary>
    /// <exception cref="IOException">The system has no path for the file.</exception>
    internal static string? PathOf(SafeFileHandle file)
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsPathOf(file);
        }

        return OperatingSystem.IsLinux()
            ? new FileInfo("/proc/self/fd/" + file.DangerousGetHandle().ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture)).LinkTarget
                ?? throw new IOException("The path of the open file is not known.")
            : null;
    }

    /// <summary>Gets the path of a directory in the same form as <see cref="PathOf"/>, or <see langword="null"/> when there is none.</summary>
    internal static string? PathOfDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            // No access, shared with everybody, must exist, and the flag that opens a directory.
            using SafeFileHandle directory = CreateFile(@"\\?\" + path, 0, 7, 0, 3, 0x02000000, 0);
            return directory.IsInvalid ? null : WindowsPathOf(directory);
        }

        byte[] real = new byte[LongestPath];
        return RealPath(ToNative(path), real) == 0 ? null : Encoding.UTF8.GetString(real, 0, Array.IndexOf(real, (byte)0));
    }

    private static string WindowsPathOf(SafeFileHandle file)
    {
        char[] path = new char[LongestPath];
        uint length = GetFinalPathNameByHandle(file, path, (uint)path.Length, 0);
        return length > 0 && length < path.Length ? new string(path, 0, (int)length) : throw new IOException("The path of the open file is not known.");
    }

    private static byte[] ToNative(string path)
    {
        return Encoding.UTF8.GetBytes(path + "\0");
    }

    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, uint length, uint flags);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("libc", EntryPoint = "statx", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int LinuxStatus(int directory, byte[] path, int flags, uint mask, [Out] byte[] status);

    [DllImport("libc", EntryPoint = "stat", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int MacStatus(byte[] path, [Out] byte[] status);

    [DllImport("libc", EntryPoint = "stat$INODE64", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int MacStatus64(byte[] path, [Out] byte[] status);

    [DllImport("libc", EntryPoint = "realpath", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint RealPath(byte[] path, [Out] byte[] real);
}
