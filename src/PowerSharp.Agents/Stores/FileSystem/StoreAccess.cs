// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents.Stores.FileSystem;

/// <summary>What the three stores on one data root share: the layout, the files, and how JSON files are read and replaced.</summary>
internal sealed class StoreAccess(StoreLayout layout, IStoreFiles files)
{
    /// <summary>The version of the JSON files that this host writes, and the newest that it reads (SR-AGT-042).</summary>
    internal const int SchemaVersion = 1;

    private bool _closed;

    internal StoreLayout Layout { get; } = layout;

    internal IStoreFiles Files { get; } = files;

    /// <summary>Ends the use of the stores: without the lock of the data root nothing may be read or written.</summary>
    internal void Close()
    {
        Volatile.Write(ref _closed, true);
    }

    /// <summary>Runs one call of a store. Its failures become <c>PSA4114</c>, with the cause for the log of the operator only.</summary>
    internal async ValueTask<TResult> RunAsync<TResult>(Func<ValueTask<TResult>> call, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _closed), typeof(FileSystemStores));
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw HostErrors.Store(cause: exception);
        }
        catch (JsonException exception)
        {
            throw HostErrors.Store("A file of the store is damaged.", exception);
        }
    }

    /// <summary>Gets the directory of a workspace, or <see langword="null"/> when the principal has no such workspace.</summary>
    internal string? FindWorkspace(Principal principal, string workspaceId)
    {
        if (!EntityId.Is(workspaceId, EntityKind.Workspace))
        {
            return null;
        }

        string directory = Layout.Workspace(principal, workspaceId);
        return Files.DirectoryExists(directory) ? directory : null;
    }

    /// <summary>Reads a JSON file.</summary>
    /// <returns>The content, or <see langword="null"/> when there is no such file.</returns>
    /// <exception cref="PowerSharpException">The file was written by a newer version, or is damaged.</exception>
    internal async ValueTask<T?> ReadAsync<T>(string path, JsonTypeInfo<T> contract, CancellationToken cancellationToken)
        where T : class
    {
        if (!await CheckVersionAsync(path, cancellationToken).ConfigureAwait(false) || TryOpen(path) is not { } stream)
        {
            return null;
        }

        await using (stream.ConfigureAwait(false))
        {
            return await JsonSerializer.DeserializeAsync(stream, contract, cancellationToken).ConfigureAwait(false) ?? throw Damaged();
        }
    }

    /// <summary>Writes a JSON file in place of the present one, which stays when a newer version wrote it.</summary>
    internal async ValueTask ReplaceAsync<T>(string path, T content, JsonTypeInfo<T> contract, CancellationToken cancellationToken)
    {
        _ = await CheckVersionAsync(path, cancellationToken).ConfigureAwait(false);
        await AtomicFile.WriteAsync(Files, path, Writer(content, contract), cancellationToken).ConfigureAwait(false);
    }

    internal static Func<Stream, CancellationToken, ValueTask> Writer<T>(T content, JsonTypeInfo<T> contract)
    {
        return async (stream, token) => await JsonSerializer.SerializeAsync(stream, content, contract, token).ConfigureAwait(false);
    }

    /// <summary>Looks at the version of a JSON file before anything else of it is believed or replaced.</summary>
    /// <returns>Whether there is such a file.</returns>
    internal async ValueTask<bool> CheckVersionAsync(string path, CancellationToken cancellationToken)
    {
        if (TryOpen(path) is not { } stream)
        {
            return false;
        }

        await using (stream.ConfigureAwait(false))
        {
            StoreFileHeader header = await JsonSerializer.DeserializeAsync(stream, StoreJsonContext.Default.StoreFileHeader, cancellationToken).ConfigureAwait(false) ?? throw Damaged();
            return header.SchemaVersion switch
            {
                < 1 => throw Damaged(),
                > SchemaVersion => throw HostErrors.Store("A newer version of the host wrote a file of the store. It was left as it is."),
                _ => true,
            };
        }
    }

    /// <summary>Opens a file, or gives <see langword="null"/> when it does not exist.</summary>
    internal Stream? TryOpen(string path)
    {
        try
        {
            return Files.OpenRead(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    internal static AgentHostException Damaged()
    {
        return HostErrors.Store("A file of the store is damaged.");
    }
}
