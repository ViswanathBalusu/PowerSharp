// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>Keeps the uploads and the artifacts of the workspaces. The rules of <see cref="IWorkspaceStore"/> hold for it as well.</summary>
public interface IArtifactStore
{
    /// <summary>Lists the files of a workspace.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="kind">Which files.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The files, in any order; none when the principal has no such workspace.</returns>
    ValueTask<IReadOnlyList<StoredFile>> ListAsync(Principal principal, string workspaceId, StoredFileKind kind, CancellationToken cancellationToken);

    /// <summary>Reads what is known about a file.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="fileId">The ID of the file.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The file, or <see langword="null"/> when the workspace of the principal has no such file.</returns>
    ValueTask<StoredFile?> GetAsync(Principal principal, string workspaceId, string fileId, CancellationToken cancellationToken);

    /// <summary>Opens the content of a file.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="fileId">The ID of the file.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The content, which the caller disposes, or <see langword="null"/> when the workspace of the principal has no such file.</returns>
    ValueTask<Stream?> OpenAsync(Principal principal, string workspaceId, string fileId, CancellationToken cancellationToken);

    /// <summary>Stores a new file.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="file">What is known about the file. The store fills in <see cref="StoredFile.Size"/> and <see cref="StoredFile.Sha256"/>.</param>
    /// <param name="write">Writes the content to a stream, which it does not close and which cannot seek.</param>
    /// <param name="cancellationToken">Cancels the call, after which there is no such file.</param>
    /// <returns>The file with its size and its hash.</returns>
    ValueTask<StoredFile> CreateAsync(
        Principal principal, string workspaceId, StoredFile file, Func<Stream, CancellationToken, ValueTask> write, CancellationToken cancellationToken);

    /// <summary>Deletes a file.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="fileId">The ID of the file.</param>
    /// <param name="cancellationToken">Cancels the call before anything is deleted.</param>
    /// <returns>Whether the workspace of the principal had such a file.</returns>
    ValueTask<bool> DeleteAsync(Principal principal, string workspaceId, string fileId, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the artifacts of every principal that were made before a time (FR-AGT-167). Uploads stay. A file that cannot be read or deleted is passed over: the host calls again.
    /// </summary>
    /// <param name="time">The time.</param>
    /// <param name="cancellationToken">Cancels the call between two files.</param>
    /// <returns>A task that ends when they are gone.</returns>
    ValueTask DeleteArtifactsBeforeAsync(DateTimeOffset time, CancellationToken cancellationToken);

    /// <summary>Deletes the files of a workspace that was deleted, if there are any left.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the files are gone.</returns>
    ValueTask DeleteWorkspaceAsync(Principal principal, string workspaceId, CancellationToken cancellationToken);
}
