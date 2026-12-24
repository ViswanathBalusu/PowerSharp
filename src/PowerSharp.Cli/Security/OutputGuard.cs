// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai.Export;
using PowerSharp.Conversion;

namespace PowerSharp.Cli.Security;

/// <summary>Opens the outputs of the commands: inside one folder, never over a file that exists without <c>--overwrite</c>, and complete or not at all (FR-LOW-154).</summary>
internal static class OutputGuard
{
    /// <summary>Checks an output file before the work for it starts.</summary>
    /// <param name="path">The file.</param>
    /// <param name="overwrite">Whether the user allows that it is replaced.</param>
    /// <exception cref="CliException">The path has no file name, is a folder or exists.</exception>
    public static void Check(string path, bool overwrite)
    {
        if (Path.GetFileName(path).Length == 0 || Directory.Exists(path))
        {
            throw new CliException(ExitCodes.Output, "The output is a folder, and the command writes one file: " + path);
        }

        CheckName(Path.GetFileName(path));
        if (!overwrite && File.Exists(path))
        {
            throw new CliException(ExitCodes.Output, "The output exists: " + path + ". Use --overwrite to replace it.");
        }
    }

    /// <summary>Checks the name of a file in a folder of outputs.</summary>
    /// <exception cref="CliException">The name leads out of the folder or cannot be used on every system.</exception>
    public static void CheckName(string name)
    {
        try
        {
            OutputNaming.Check(name);
        }
        catch (ArgumentException exception)
        {
            throw BadName(exception);
        }
    }

    /// <summary>Runs code that names outputs, so that a name that cannot be used is an error of the output (spec 34 section 8.3).</summary>
    public static T Named<T>(Func<T> write)
    {
        try
        {
            return write();
        }
        catch (ArgumentException exception)
        {
            throw BadName(exception);
        }
    }

    /// <summary>Makes a set of files in one folder. They get their names when <see cref="AtomicOutputSet.Commit"/> is called; before that nothing is there.</summary>
    public static AtomicOutputSet Open(string folder, bool overwrite)
    {
        return new AtomicOutputSet(folder, overwrite);
    }

    /// <summary>Makes the resolver of an export with one file, which gets its name when the export is complete.</summary>
    public static IExportOutputResolver For(string path)
    {
        return new OneFile(path);
    }

    private static CliException BadName(ArgumentException exception)
    {
        string message = exception.Message;
        int end = message.IndexOf(" (Parameter '", StringComparison.Ordinal);
        return new CliException(ExitCodes.Output, end < 0 ? message : message[..end], inner: exception);
    }

    // The target of the request is only for its result; the file is the one that the user named.
    private sealed class OneFile(string path) : IExportOutputResolver
    {
        public ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct)
        {
            string full = Path.GetFullPath(path);
            Check(full, overwrite);
            return ValueTask.FromResult<ExportOutputTarget?>(new Target(full, overwrite));
        }
    }

    private sealed class Target(string path, bool overwrite) : ExportOutputTarget
    {
        private readonly AtomicOutputSet _files = new(Path.GetDirectoryName(path)!, overwrite);

        public override bool Replaces => File.Exists(path);

        public override ValueTask<Stream> OpenAsync(string mediaType, CancellationToken ct)
        {
            return ValueTask.FromResult(_files.CreateFile(Path.GetFileName(path), mediaType));
        }

        public override ValueTask CommitAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            _files.Commit();
            return ValueTask.CompletedTask;
        }

        public override ValueTask DisposeAsync()
        {
            _files.Dispose();
            return base.DisposeAsync();
        }
    }
}
