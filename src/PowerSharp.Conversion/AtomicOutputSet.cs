// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Conversion.Export;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Conversion;

/// <summary>
/// The files of a conversion in a folder: they are written under temporary names next to their places, and <see cref="Commit"/> moves all of them (spec 34 section 6.2,
/// FR-LOW-025, FR-LOW-033). Without it, <see cref="Dispose"/> deletes them, and the folder is as it was.
/// </summary>
internal sealed class AtomicOutputSet : IExportOutput, IDisposable
{
    private const int MaxTemporaries = 1_000_000;

    // How often the system may refuse a name before the conversion gives up.
    private const int MaxRefusals = 64;

    private readonly string _root;
    private readonly bool _overwrite;
    private readonly List<(string Temporary, string Target)> _files = [];
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _createdFolders = [];
    private readonly List<Stream> _streams = [];

    // How many files are in their places. Their temporary names are free again, and another conversion may have them.
    private int _moved;

    public AtomicOutputSet(string root, bool overwrite)
    {
        _root = Path.GetFullPath(root);
        _overwrite = overwrite;
    }

    /// <summary>Gets the places of the files in the order in which they were made.</summary>
    public IReadOnlyList<string> Targets => _files.ConvertAll(static file => file.Target);

    /// <summary>Gets the size of all files, before <see cref="Commit"/>.</summary>
    public long Length => _streams.Sum(static stream => stream.Length);

    public Stream CreateFile(string relativePath, string contentType)
    {
        string target = TargetOf(relativePath);
        if (!_names.Add(relativePath))
        {
            throw new IOException("Two outputs of the conversion have the same name.");
        }

        ThrowIfTaken(target);
        string folder = Path.GetDirectoryName(target)!;
        CreateFolder(folder);
        FileStream stream = CreateTemporary(folder);
        _files.Add((stream.Name, target));
        _streams.Add(stream);

        // An exporter that names a document after its file must not see the temporary name.
        return new LimitedStream(stream);
    }

    public bool Exists(string relativePath)
    {
        return Path.Exists(TargetOf(relativePath));
    }

    /// <summary>Ends with an exception when a file that will be made exists and must not be replaced.</summary>
    /// <exception cref="IOException">The file exists.</exception>
    public void ThrowIfTaken(string relativePathOrTarget)
    {
        string target = Path.Combine(_root, relativePathOrTarget);
        if (Directory.Exists(target))
        {
            throw new IOException("A folder has the name of an output of the conversion.");
        }

        if (!_overwrite && File.Exists(target))
        {
            throw new IOException("A file with the name of an output of the conversion exists: '" + target + "'. Set Overwrite to replace it.");
        }
    }

    /// <summary>Moves the files to their places: all of them, or none when one cannot be moved.</summary>
    public void Commit()
    {
        CloseStreams();
        var done = new List<(string Target, string? Backup)>(_files.Count);
        try
        {
            foreach ((string temporary, string target) in _files)
            {
                string? backup = null;
                if (_overwrite && File.Exists(target))
                {
                    backup = MoveAway(target);
                }

                done.Add((target, backup));
                File.Move(temporary, target);
                _moved++;
            }
        }
        catch
        {
            for (int i = done.Count - 1; i >= 0; i--)
            {
                (string target, string? backup) = done[i];

                // When the last one was not moved, what has its name is not ours.
                if (i < _moved)
                {
                    TryDelete(target);
                }

                if (backup is not null && !File.Exists(target))
                {
                    File.Move(backup, target);
                }
            }

            throw;
        }

        foreach ((_, string? backup) in done)
        {
            if (backup is not null)
            {
                TryDelete(backup);
            }
        }

        _createdFolders.Clear();
    }

    public void Dispose()
    {
        CloseStreams();
        foreach ((string temporary, _) in _files.Skip(_moved))
        {
            TryDelete(temporary);
        }

        for (int i = _createdFolders.Count - 1; i >= 0; i--)
        {
            try
            {
                Directory.Delete(_createdFolders[i]);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Something else is in it now, so it stays.
            }
        }
    }

    // Gives a file that is replaced a name that no other conversion takes.
    private static string MoveAway(string target)
    {
        string backup;
        using (FileStream reserved = CreateTemporary(Path.GetDirectoryName(target)!))
        {
            backup = reserved.Name;
        }

        try
        {
            File.Move(target, backup, overwrite: true);
            return backup;
        }
        catch
        {
            TryDelete(backup);
            throw;
        }
    }

    // The first name that nothing has; CreateNew decides it, so conversions into one folder at the same time do not meet.
    private static FileStream CreateTemporary(string folder)
    {
        int refusals = 0;
        for (int number = 1; ; number++)
        {
            string path = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $".powersharp-{number}.tmp"));
            try
            {
                return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException exception) when (number < MaxTemporaries && IsTaken(exception, path))
            {
                // Taken: the next number.
            }
            catch (UnauthorizedAccessException) when (++refusals < MaxRefusals)
            {
                // Windows refuses the name of a file that is being deleted until the last handle is closed: the next number too. In a folder that nobody may write into, all are refused.
            }
        }
    }

    // The code of the error says that the name was taken (ERROR_FILE_EXISTS and ERROR_ALREADY_EXISTS of Windows, EEXIST of Unix): to look for the file is not enough, because the conversion that
    // had it can have moved it to its place since.
    private static bool IsTaken(IOException exception, string path)
    {
        return exception.HResult is unchecked((int)0x80070050) or unchecked((int)0x800700B7) or 17 || Path.Exists(path);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Another program holds the file; the result of the conversion does not depend on it.
        }
    }

    private string TargetOf(string relativePath)
    {
        ExportPathValidator.Validate(relativePath);
        return Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
    }

    private void CreateFolder(string folder)
    {
        var missing = new Stack<string>();
        for (string? at = folder; at is not null && !Directory.Exists(at); at = Path.GetDirectoryName(at))
        {
            missing.Push(at);
        }

        while (missing.TryPop(out string? path))
        {
            _ = Directory.CreateDirectory(path);
            _createdFolders.Add(path);
        }
    }

    private void CloseStreams()
    {
        foreach (Stream stream in _streams)
        {
            stream.Dispose();
        }

        _streams.Clear();
    }
}
