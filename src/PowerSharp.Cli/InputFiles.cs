// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PowerSharp.Cli;

/// <summary>One input of a command.</summary>
/// <param name="Path">The path to read it.</param>
/// <param name="Folder">Its folder below the folder that the user named, with <c>/</c> between the parts; empty for a file that the user named.</param>
internal sealed record InputFile(string Path, string Folder);

/// <summary>Finds and reads the inputs of the commands.</summary>
internal static class InputFiles
{
    // Extensions of files that have presentations and nothing else.
    private static readonly HashSet<string> s_extensions = new(
        [".pptx", ".pptm", ".ppsx", ".ppsm", ".potx", ".potm", ".ppt", ".pps", ".pot", ".odp", ".otp", ".fodp"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Finds the files of the arguments: files as they are, and of folders the presentations in the order of their names.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="recursive">Whether the folders in the folders count too.</param>
    /// <param name="skipped">Receives the links that are not followed.</param>
    /// <exception cref="InputException">A path does not exist or cannot be read.</exception>
    public static IReadOnlyList<InputFile> Expand(IReadOnlyList<string> arguments, bool recursive, Action<string> skipped)
    {
        var files = new List<InputFile>();
        foreach (string argument in arguments)
        {
            if (File.Exists(argument))
            {
                files.Add(new InputFile(argument, string.Empty));
            }
            else if (Directory.Exists(argument))
            {
                Read(() => AddFolder(files, argument, recursive, skipped));
            }
            else
            {
                throw new CliException(ExitCodes.Input, "The input does not exist: " + argument);
            }
        }

        return files;
    }

    /// <summary>Gets one file, not a folder.</summary>
    public static string Single(string argument)
    {
        return File.Exists(argument)
            ? argument
            : throw new CliException(ExitCodes.Input, (Directory.Exists(argument) ? "The input is a folder: " : "The input does not exist: ") + argument);
    }

    /// <summary>Runs code that reads an input, so that its errors are about the input.</summary>
    /// <exception cref="InputException">The code failed.</exception>
    public static T Read<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception exception) when (exception is not (CliException or OperationCanceledException or InputException))
        {
            throw new InputException(exception);
        }
    }

    /// <summary>Reads a small file.</summary>
    public static byte[] ReadAll(string path, long maxBytes, string tooGreat)
    {
        return Read(() =>
        {
            using FileStream stream = File.OpenRead(path);
            return ReadAll(stream, maxBytes, tooGreat);
        });
    }

    /// <summary>Reads a stream to its end.</summary>
    public static byte[] ReadAll(Stream stream, long maxBytes, string tooGreat)
    {
        using var bytes = new MemoryStream();
        byte[] buffer = new byte[16_384];
        for (int read = stream.Read(buffer); read > 0; read = stream.Read(buffer))
        {
            if (bytes.Length + read > maxBytes)
            {
                throw new CliException(ExitCodes.Limit, tooGreat);
            }

            bytes.Write(buffer, 0, read);
        }

        return bytes.ToArray();
    }

    private static bool AddFolder(List<InputFile> files, string root, bool recursive, Action<string> skipped)
    {
        string real = RealPath(new DirectoryInfo(Path.GetFullPath(root)));
        Visit(new DirectoryInfo(root), string.Empty);
        return true;

        void Visit(DirectoryInfo folder, string relative)
        {
            FileSystemInfo[] entries = folder.GetFileSystemInfos();
            Array.Sort(entries, static (left, right) => string.CompareOrdinal(left.Name, right.Name));
            foreach (FileSystemInfo entry in entries)
            {
                bool isFolder = entry is DirectoryInfo;

                // Office keeps its locks in files with these names.
                if (isFolder ? !recursive : !s_extensions.Contains(entry.Extension) || entry.Name.StartsWith("~$", StringComparison.Ordinal))
                {
                    continue;
                }

                // A link out of the folder would read files that the user did not name, and a folder below it is read anyway, without a link that could make a circle
                // (spec 34 section 13, question 6).
                string name = relative.Length == 0 ? entry.Name : relative + "/" + entry.Name;
                if (entry.LinkTarget is not null && (isFolder || !IsBelow(RealPath(entry), real)))
                {
                    skipped((isFolder ? "A link to a folder is not followed: " : "A link that leads out of the folder is not followed: ") + name);
                }
                else if (entry is DirectoryInfo below)
                {
                    Visit(below, name);
                }
                else
                {
                    files.Add(new InputFile(Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar)), relative));
                }
            }
        }
    }

    private static string RealPath(FileSystemInfo entry)
    {
        return entry.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? entry.FullName;
    }

    private static bool IsBelow(string path, string root)
    {
        return path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /// <summary>Shows a path with the same separators on every system (FR-LOW-155): below the current folder when the user gave a relative one, else as it is.</summary>
    public static string Display(string path, string like)
    {
        string shown = Path.IsPathRooted(like) ? path : Path.GetRelativePath(Environment.CurrentDirectory, path);
        return Path.DirectorySeparatorChar == '/' ? shown : shown.Replace(Path.DirectorySeparatorChar, '/');
    }

    /// <summary>Tells whether any argument is a folder.</summary>
    public static bool AnyFolder(IEnumerable<string> arguments)
    {
        return arguments.Any(Directory.Exists);
    }
}
