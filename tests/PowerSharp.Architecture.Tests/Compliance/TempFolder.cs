// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Architecture.Tests.Compliance;

/// <summary>A uniquely named folder below the system temporary folder that is deleted on disposal.</summary>
internal sealed class TempFolder : IDisposable
{
    /// <summary>Initializes a new instance of the <see cref="TempFolder"/> class and creates the folder.</summary>
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "powersharp-arch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    /// <summary>Gets the full path of the folder.</summary>
    public string Path { get; }

    /// <summary>Writes a text file below the folder, creating its folders.</summary>
    /// <param name="relativePath">The path below the folder, with forward slashes.</param>
    /// <param name="text">The content.</param>
    public void Write(string relativePath, string text)
    {
        string file = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Directory.Delete(Path, recursive: true);
    }
}
