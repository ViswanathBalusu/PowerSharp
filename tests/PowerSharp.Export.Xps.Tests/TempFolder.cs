// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>A new directory of the test, deleted afterwards.</summary>
internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("powersharp-xps-").FullName;

    public void Dispose()
    {
        Directory.Delete(Path, recursive: true);
    }
}
