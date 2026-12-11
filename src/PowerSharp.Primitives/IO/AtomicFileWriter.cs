// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Primitives.IO;

/// <summary>
/// Saves to a path so that the target is either replaced completely or left as it was (spec 05 section 6.8, FR-DIA-195): the output
/// goes to a temporary file in the directory of the target, is flushed to disk, and replaces the target with one
/// <see cref="File.Move(string, string, bool)"/>.
/// </summary>
/// <remarks>
/// <para>
/// The steps are those of spec 05 section 6.8:
/// </para>
/// <list type="number">
/// <item><description>
/// A temporary file is created in the target's directory with <see cref="FileMode.CreateNew"/>. Its name is derived from the target's
/// file name and a counter, never from a random value or the clock: <c>deck.pptx.000001.tmp</c> for the target <c>deck.pptx</c>
/// (<see cref="TemporaryFileRegistry.Create"/>). The directory must exist; it is not created.
/// </description></item>
/// <item><description>The caller's delegate writes the output to the stream and the writer flushes it to disk (<c>Flush(flushToDisk: true)</c>).</description></item>
/// <item><description>The cancellation is looked at once more, and then the temporary file replaces the target with <c>File.Move(temp, target, overwrite: true)</c>, which is atomic on one volume.</description></item>
/// <item><description>
/// On any failure or cancellation before the replacement completed, the stream is closed, the temporary file is deleted and the target
/// is untouched. The exception that ended the save is the one that reaches the caller; a temporary file that cannot be deleted does not
/// replace it (it stays registered, so the operation's cleanup tries again, spec 05 section 6.7).
/// </description></item>
/// </list>
/// <para>
/// A save that succeeded stays done: a cancellation that arrives after the replacement does not undo it. The attributes and the
/// permissions of a replaced target are not preserved; the new file has those of a new file in the directory (documented, spec 05
/// section 6.8). A target that is open in another process without <see cref="FileShare.Delete"/>, a read-only target or a directory
/// that does not allow files to be created report the file system's <see cref="IOException"/> or
/// <see cref="UnauthorizedAccessException"/>, with the target unchanged.
/// </para>
/// <para>
/// The delegate gets the open temporary file. It must neither close nor dispose it, and it need not flush it. A delegate that is
/// cancelled throws <see cref="OperationCanceledException"/>, usually from a <see cref="Progress.CancellationCheckpoint"/>; the writer
/// only adds its own looks at the token before the temporary file is created and before the replacement. The overloads that take an
/// <see cref="OperationScope"/> register the temporary file with the scope's <see cref="OperationScope.TemporaryFiles"/>, so that the
/// scope deletes it too if the process of saving is abandoned, and look at the scope's checkpoint, which reports a spent time budget
/// as a limit failure and an abort as an abort (spec 05 section 6.4). The overloads without a scope use a private registry and the
/// caller's token. The library neither starts a process nor uses the network.
/// </para>
/// </remarks>
public static class AtomicFileWriter
{
    /// <summary>
    /// Writes a file atomically: the delegate writes to a temporary file next to the target, and the temporary file replaces the
    /// target when the delegate and the flush succeeded.
    /// </summary>
    /// <param name="path">The path of the target file; relative paths are resolved against the current directory. Its directory must exist.</param>
    /// <param name="write">Writes the content to the stream it is given; it must not close the stream.</param>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty, white space, or names no file.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="write"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The delegate was cancelled; the target is unchanged.</exception>
    /// <exception cref="IOException">The directory does not exist, or a file operation failed; the target is unchanged.</exception>
    /// <exception cref="UnauthorizedAccessException">The directory or the target does not allow the write; the target is unchanged.</exception>
    /// <exception cref="Exception">Any exception of <paramref name="write"/>, after the temporary file was deleted; the target is unchanged.</exception>
    public static void Write(string path, Action<Stream> write)
    {
        Write(path, write, CancellationToken.None);
    }

    /// <summary>
    /// Writes a file atomically and looks at a cancellation token before the temporary file is created and before the target is
    /// replaced; see <see cref="Write(string, Action{Stream})"/>.
    /// </summary>
    /// <param name="path">The path of the target file; relative paths are resolved against the current directory. Its directory must exist.</param>
    /// <param name="write">Writes the content to the stream it is given; it must not close the stream.</param>
    /// <param name="cancellationToken">The token that is looked at before the temporary file is created and before the target is replaced.</param>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty, white space, or names no file.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="write"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token is cancelled, or the delegate was cancelled; the target is unchanged.</exception>
    /// <exception cref="IOException">The directory does not exist, or a file operation failed; the target is unchanged.</exception>
    /// <exception cref="UnauthorizedAccessException">The directory or the target does not allow the write; the target is unchanged.</exception>
    /// <exception cref="Exception">Any exception of <paramref name="write"/>, after the temporary file was deleted; the target is unchanged.</exception>
    public static void Write(string path, Action<Stream> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        WriteCore(path, write, files: null, () => cancellationToken.ThrowIfCancellationRequested());
    }

    /// <summary>
    /// Writes a file atomically inside an operation: like <see cref="Write(string, Action{Stream})"/>, with the
    /// temporary file registered with the scope and the scope's checkpoint as the look at the cancellation.
    /// </summary>
    /// <param name="scope">The operation scope of the save.</param>
    /// <param name="path">The path of the target file; relative paths are resolved against the current directory. Its directory must exist.</param>
    /// <param name="write">Writes the content to the stream it is given; it must not close the stream.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> or <paramref name="write"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty, white space, or names no file.</exception>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled, or the delegate was cancelled; the target is unchanged.</exception>
    /// <exception cref="Exception">
    /// A limit or abort failure of the scope's checkpoint, an <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> of the
    /// file system, or any exception of <paramref name="write"/>, after the temporary file was deleted; the target is unchanged.
    /// </exception>
    public static void Write(OperationScope scope, string path, Action<Stream> write)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(write);
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);
        WriteCore(path, write, scope.TemporaryFiles, () => checkpoint.Check());
    }

    /// <summary>
    /// Writes a file atomically with an asynchronous delegate: like <see cref="Write(string, Action{Stream}, CancellationToken)"/>.
    /// </summary>
    /// <param name="path">The path of the target file; relative paths are resolved against the current directory. Its directory must exist.</param>
    /// <param name="write">Writes the content to the stream it is given, with the token; it must not close the stream.</param>
    /// <param name="cancellationToken">The token that is passed to the delegate and looked at before the temporary file is created and before the target is replaced.</param>
    /// <returns>A task that completes when the target was replaced.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty, white space, or names no file.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="write"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token is cancelled, or the delegate was cancelled; the target is unchanged.</exception>
    /// <exception cref="IOException">The directory does not exist, or a file operation failed; the target is unchanged.</exception>
    /// <exception cref="UnauthorizedAccessException">The directory or the target does not allow the write; the target is unchanged.</exception>
    public static Task WriteAsync(string path, Func<Stream, CancellationToken, ValueTask> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        (string target, string directory, string name) = SplitTarget(path);
        return WriteCoreAsync(target, directory, name, write, null, () => cancellationToken.ThrowIfCancellationRequested(), cancellationToken);
    }

    /// <summary>
    /// Writes a file atomically inside an operation with an asynchronous delegate: like
    /// <see cref="Write(OperationScope, string, Action{Stream})"/>. The operation's own cancellation is looked at as well as the
    /// token; the delegate gets the scope's token, or one that is cancelled by the scope or by <paramref name="cancellationToken"/>.
    /// </summary>
    /// <param name="scope">The operation scope of the save.</param>
    /// <param name="path">The path of the target file; relative paths are resolved against the current directory. Its directory must exist.</param>
    /// <param name="write">Writes the content to the stream it is given, with a token; it must not close the stream.</param>
    /// <param name="cancellationToken">An additional token of this call, or <see cref="CancellationToken.None"/> when the scope's cancellation is all there is.</param>
    /// <returns>A task that completes when the target was replaced.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> or <paramref name="write"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty, white space, or names no file.</exception>
    public static Task WriteAsync(
        OperationScope scope,
        string path,
        Func<Stream, CancellationToken, ValueTask> write,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(write);
        (string target, string directory, string name) = SplitTarget(path);
        return WriteScopedAsync(scope, target, directory, name, write, cancellationToken);
    }

    private static async Task WriteScopedAsync(
        OperationScope scope,
        string target,
        string directory,
        string name,
        Func<Stream, CancellationToken, ValueTask> write,
        CancellationToken cancellationToken)
    {
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);
        using CancellationTokenSource? linked = cancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(scope.Cancellation, cancellationToken)
            : null;
        await WriteCoreAsync(
                target,
                directory,
                name,
                write,
                scope.TemporaryFiles,
                () =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    checkpoint.Check();
                },
                linked?.Token ?? scope.Cancellation)
            .ConfigureAwait(false);
    }

    private static void WriteCore(string path, Action<Stream> write, TemporaryFileRegistry? files, Action checkpoint)
    {
        (string target, string directory, string name) = SplitTarget(path);
        checkpoint();
        files ??= new TemporaryFileRegistry(directory);
        FileStream stream = files.Create(name, directory);
        string temporary = stream.Name;
        bool replaced = false;
        try
        {
            using (stream)
            {
                write(stream);
                checkpoint();
                stream.Flush(flushToDisk: true);
            }

            checkpoint();
            File.Move(temporary, target, overwrite: true);
            replaced = true;
        }
        finally
        {
            Finish(files, temporary, replaced);
        }
    }

    private static async Task WriteCoreAsync(
        string target,
        string directory,
        string name,
        Func<Stream, CancellationToken, ValueTask> write,
        TemporaryFileRegistry? files,
        Action checkpoint,
        CancellationToken cancellationToken)
    {
        checkpoint();
        files ??= new TemporaryFileRegistry(directory);
        FileStream stream = files.Create(name, directory, FileOptions.Asynchronous);
        string temporary = stream.Name;
        bool replaced = false;
        try
        {
            await using (stream.ConfigureAwait(false))
            {
                await write(stream, cancellationToken).ConfigureAwait(false);
                checkpoint();
                stream.Flush(flushToDisk: true);
            }

            checkpoint();
            File.Move(temporary, target, overwrite: true);
            replaced = true;
        }
        finally
        {
            Finish(files, temporary, replaced);
        }
    }

    /// <summary>
    /// Ends the save: after the replacement the file is the target's, so the registry lets go of it; after a failure the temporary file
    /// is deleted, and a deletion that fails leaves the file registered for the operation's cleanup instead of replacing the exception
    /// that is in flight.
    /// </summary>
    private static void Finish(TemporaryFileRegistry files, string temporary, bool replaced)
    {
        if (replaced)
        {
            _ = files.Detach(temporary);
            return;
        }

        try
        {
            _ = files.Delete(temporary);
        }
        catch (IOException)
        {
            // Still registered: the scope's cleanup (or the private registry's end of life) deals with it; the save's own exception wins.
        }
        catch (UnauthorizedAccessException)
        {
            // As above.
        }
    }

    private static (string Target, string Directory, string Name) SplitTarget(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string target = Path.GetFullPath(path);
        string name = Path.GetFileName(target);
        string? directory = Path.GetDirectoryName(target);
        if (name.Length == 0 || directory is null)
        {
            throw new ArgumentException("The path must name a file.", nameof(path));
        }

        return (target, directory, name);
    }
}
