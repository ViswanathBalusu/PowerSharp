// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Agents.Stores.FileSystem;

/// <summary>
/// The lock of a data root (FR-AGT-031): the file <c>lock</c>, which is open as long as the stores are used and which nobody else can open meanwhile. The system
/// closes it when the process ends, however it ends. The file stays, because deleting it would let two others lock two files of the same name.
/// </summary>
internal sealed class DataRootLock : IDisposable
{
    private readonly FileStream _file;

    private DataRootLock(FileStream file)
    {
        _file = file;
    }

    internal static DataRootLock Take(string path)
    {
        try
        {
            return new DataRootLock(new FileStream(path, StoreFiles.OwnerOnly(FileMode.OpenOrCreate, FileAccess.ReadWrite)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw HostErrors.Store("Another host uses the data root, or its lock file cannot be opened.", exception);
        }
    }

    public void Dispose()
    {
        _file.Dispose();
    }
}
