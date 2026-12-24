// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>Keeps uploads and artifacts in memory. It is the default of <see cref="AgentHostOptions.ArtifactStore"/>.</summary>
public sealed class InMemoryArtifactStore : IArtifactStore
{
    private readonly Lock _lock = new();
    private readonly Dictionary<(string Principal, string WorkspaceId, string Id), Entry> _files = [];

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<StoredFile>> ListAsync(Principal principal, string workspaceId, StoredFileKind kind, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        cancellationToken.ThrowIfCancellationRequested();
        var files = new List<StoredFile>();
        lock (_lock)
        {
            foreach (((string Principal, string WorkspaceId, string Id) key, Entry entry) in _files)
            {
                if (key.Principal == principal.Id && key.WorkspaceId == workspaceId && entry.File.Kind == kind)
                {
                    files.Add(entry.File);
                }
            }
        }

        return ValueTask.FromResult<IReadOnlyList<StoredFile>>(files);
    }

    /// <inheritdoc/>
    public ValueTask<StoredFile?> GetAsync(Principal principal, string workspaceId, string fileId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Find(principal, workspaceId, fileId)?.File);
    }

    /// <inheritdoc/>
    public ValueTask<Stream?> OpenAsync(Principal principal, string workspaceId, string fileId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Find(principal, workspaceId, fileId)?.Content.OpenRead());
    }

    /// <inheritdoc/>
    public async ValueTask<StoredFile> CreateAsync(
        Principal principal, string workspaceId, StoredFile file, Func<Stream, CancellationToken, ValueTask> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(write);
        StoredFile stored = file;
        ChunkedContent content = await ChunkedContent.CreateAsync(
            async (stream, token) =>
            {
                var hashing = new HashingStream(stream);
                await using (hashing.ConfigureAwait(false))
                {
                    await write(hashing, token).ConfigureAwait(false);
                    stored = hashing.Complete(file);
                }
            },
            cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            if (!_files.TryAdd((principal.Id, workspaceId, file.Id), new Entry(stored, content)))
            {
                throw HostErrors.Store("The new ID is in use.");
            }
        }

        return stored;
    }

    /// <inheritdoc/>
    public ValueTask<bool> DeleteAsync(Principal principal, string workspaceId, string fileId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(fileId);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            return ValueTask.FromResult(_files.Remove((principal.Id, workspaceId, fileId)));
        }
    }

    /// <inheritdoc/>
    public ValueTask DeleteArtifactsBeforeAsync(DateTimeOffset time, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            foreach (((string Principal, string WorkspaceId, string Id) key, Entry entry) in new List<KeyValuePair<(string Principal, string WorkspaceId, string Id), Entry>>(_files))
            {
                if (entry.File.Kind == StoredFileKind.Artifact && entry.File.CreatedAt < time)
                {
                    _ = _files.Remove(key);
                }
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask DeleteWorkspaceAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            foreach ((string Principal, string WorkspaceId, string Id) key in new List<(string Principal, string WorkspaceId, string Id)>(_files.Keys))
            {
                if (key.Principal == principal.Id && key.WorkspaceId == workspaceId)
                {
                    _ = _files.Remove(key);
                }
            }
        }

        return ValueTask.CompletedTask;
    }

    private Entry? Find(Principal principal, string workspaceId, string fileId)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(fileId);
        lock (_lock)
        {
            return _files.GetValueOrDefault((principal.Id, workspaceId, fileId));
        }
    }

    private sealed record Entry(StoredFile File, ChunkedContent Content);
}
