// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Testing;

/// <summary>
/// A fresh, empty directory under the system temporary folder that is deleted with everything in it when the
/// object is disposed (FR-TST-005, FR-TST-020). Tests use it instead of the user profile or the working
/// directory. On Unix files that are still open do not stop the deletion. On Windows an open file keeps its
/// directory alive, so <see cref="Dispose"/> retries briefly and then reports the leak with an
/// <see cref="IOException"/> rather than leaving garbage behind silently.
/// </summary>
public sealed class TestTempDirectory : IDisposable
{
    private const int DeleteAttempts = 6;

    private bool _disposed;

    /// <summary>Initializes a new instance and creates the directory.</summary>
    public TestTempDirectory()
    {
        string name = "powersharp-test-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), name);
        Directory.CreateDirectory(Path);
    }

    /// <summary>Gets the absolute path of the directory.</summary>
    public string Path { get; }

    /// <summary>Combines <see cref="Path"/> with relative path segments.</summary>
    /// <param name="segments">The path segments below the directory.</param>
    /// <returns>The absolute path; the parent folder is not created.</returns>
    public string GetPath(params string[] segments)
    {
        string[] all = new string[segments.Length + 1];
        all[0] = Path;
        segments.CopyTo(all, 1);
        return System.IO.Path.Combine(all);
    }

    /// <summary>Writes a file below the directory and creates the folders on its path.</summary>
    /// <param name="relativePath">The path of the file relative to the directory.</param>
    /// <param name="content">The bytes to write.</param>
    /// <returns>The absolute path of the file.</returns>
    public string WriteAllBytes(string relativePath, byte[] content)
    {
        string path = GetPath(relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    /// <summary>Writes a UTF-8 text file (no byte order mark) below the directory.</summary>
    /// <param name="relativePath">The path of the file relative to the directory.</param>
    /// <param name="content">The text to write.</param>
    /// <returns>The absolute path of the file.</returns>
    public string WriteAllText(string relativePath, string content)
    {
        return WriteAllBytes(relativePath, new System.Text.UTF8Encoding(false).GetBytes(content));
    }

    /// <summary>Deletes the directory and its contents.</summary>
    /// <exception cref="IOException">The directory could not be deleted, for example because a file is open on Windows.</exception>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, recursive: true);
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == DeleteAttempts)
                {
                    throw new IOException($"The test directory '{Path}' could not be deleted; a file in it is probably still open.", ex);
                }

                Thread.Sleep(25 * attempt);
            }
        }
    }
}
