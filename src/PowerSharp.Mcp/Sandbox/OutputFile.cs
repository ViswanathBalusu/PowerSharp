// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Mcp.Sandbox;

/// <summary>
/// A file that is written next to its target and then moved, so that a failure or a cancellation never leaves half a file. The move replaces a link instead of
/// following it, and it uses the real path of the directory: a link that takes the place of a directory in the meantime leads it nowhere else.
/// </summary>
internal sealed class OutputFile(FileStream stream, string temporary, string target, Func<CancellationToken, ValueTask> check) : IAsyncDisposable
{
    internal FileStream Stream { get; } = stream;

    /// <summary>Puts the file in its place.</summary>
    /// <param name="replace">Whether a file may be there.</param>
    /// <param name="cancellationToken">Cancels the check, not the move.</param>
    /// <exception cref="IOException">The file cannot be moved, or another one is there.</exception>
    internal async ValueTask CommitAsync(bool replace, CancellationToken cancellationToken)
    {
        await Stream.DisposeAsync().ConfigureAwait(false);
        await check(cancellationToken).ConfigureAwait(false);
        File.Move(temporary, target, replace);
    }

    public async ValueTask DisposeAsync()
    {
        await Stream.DisposeAsync().ConfigureAwait(false);
        Delete(temporary);
    }

    internal static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // What the call answers does not depend on a file that is left over.
        }
    }
}
