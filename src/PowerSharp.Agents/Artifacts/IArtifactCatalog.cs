// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// The files of the workspaces of an <see cref="AgentHost"/>: what people upload to work with (FR-AGT-164). A file belongs to one workspace, only its owner can read it, and it
/// goes with the workspace (FR-AGT-167).
/// </summary>
/// <remarks>
/// What <see cref="IWorkspaceCatalog"/> says about principals and errors holds here too: a workspace or a file that the principal does not have is <c>PSA4101</c>, whether or not
/// somebody else has it.
/// </remarks>
public interface IArtifactCatalog
{
    /// <summary>
    /// Takes a file into a workspace. What it is, is read from its content: a deck that PowerSharp can open, a picture that it can decode, or plain text, Markdown or CSV in
    /// UTF-8. Nothing that the client says about it counts for that.
    /// </summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="content">The file. It is read to its end, or until it is larger than allowed. The caller disposes it.</param>
    /// <param name="fileName">The name that the client gave, or <see langword="null"/>. It is only shown to people, and never a path.</param>
    /// <param name="cancellationToken">Cancels the upload.</param>
    /// <returns>The file as it is stored, under an ID of the host.</returns>
    /// <exception cref="AgentHostException">
    /// The file is too large or none of the types, or the workspace has as many files as it may (<c>PSA4112</c>); the principal uploads too many files at the same time
    /// (<c>PSA4110</c>); or the principal has no such workspace (<c>PSA4101</c>).
    /// </exception>
    ValueTask<UploadRecord> UploadAsync(
        Principal principal, string workspaceId, Stream content, string? fileName = null, CancellationToken cancellationToken = default);

    /// <summary>Lists the uploaded files of a workspace.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The files, the oldest first.</returns>
    ValueTask<IReadOnlyList<UploadRecord>> ListUploadsAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default);

    /// <summary>Opens an uploaded file.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="uploadId">The ID of the file.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The content, which the caller disposes.</returns>
    ValueTask<Stream> OpenUploadAsync(Principal principal, string workspaceId, string uploadId, CancellationToken cancellationToken = default);

    /// <summary>Deletes an uploaded file. Messages that it was sent with keep its ID.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="uploadId">The ID of the file.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the file is gone.</returns>
    ValueTask DeleteUploadAsync(Principal principal, string workspaceId, string uploadId, CancellationToken cancellationToken = default);
}
