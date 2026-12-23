// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace PowerSharp.Primitives.IO;

/// <summary>
/// The operating-system-dependent defaults for temporary files, and for the files and directories that only their owner may read: the single place, with the font-discovery
/// defaults and the parallelism policy, where library code may branch on the operating system (FR-PLT-013).
/// </summary>
internal static class TemporaryDirectoryDefaults
{
    /// <summary>
    /// Gets how temporary-file paths are compared: case-insensitively on Windows and macOS, whose default file
    /// systems ignore case, and ordinally elsewhere.
    /// </summary>
    internal static StringComparison PathComparison { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>
    /// Makes a file created with <paramref name="options"/> readable and writable by its owner only. On Windows
    /// the new file inherits the access rules of the temporary directory, because
    /// <see cref="FileStreamOptions.UnixCreateMode"/> is not supported there.
    /// </summary>
    /// <param name="options">The options of the file stream that creates the file.</param>
    internal static void RestrictToOwner(FileStreamOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }
    }

    /// <summary>
    /// Creates a directory, and the missing ones above it, that only its owner can list, enter and change. A directory that exists stays as it is. On Windows the new
    /// directory inherits the access rules of the one above it.
    /// </summary>
    /// <param name="path">The path of the directory.</param>
    internal static void CreateOwnerDirectory(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        _ = OperatingSystem.IsWindows()
            ? Directory.CreateDirectory(path)
            : Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>
    /// Makes sure that an open file is readable and writable by its owner only. On Unix the mode of the file is read, and set to 0600
    /// when any other permission bit is present (a file system that ignores the creation mode, or a file that was not created with
    /// it). On Windows the access rules of the file are replaced by one rule that allows the current user full control, and the file
    /// stops inheriting the rules of its directory, which for a shared directory such as <c>C:\Temp</c> would let other users read it.
    /// </summary>
    /// <param name="file">The open file, which this process has just created.</param>
    /// <exception cref="IOException">The mode or the access rules could not be read or set.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not change the permissions of the file.</exception>
    internal static void EnsureOwnerOnly(FileStream file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (OperatingSystem.IsWindows())
        {
            RestrictToCurrentUser(file.Name);
        }
        else
        {
            const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            if (File.GetUnixFileMode(file.SafeFileHandle) != OwnerOnly)
            {
                File.SetUnixFileMode(file.SafeFileHandle, OwnerOnly);
            }
        }
    }

    [SupportedOSPlatform("windows")]
    private static void RestrictToCurrentUser(string path)
    {
        // The file is opened by path with only the right to change its rules, which does not conflict with the sharing mode of the open stream.
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User
            ?? throw new IOException("The identity of the current user is not known.");
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow));
        new FileInfo(path).SetAccessControl(security);
    }
}
