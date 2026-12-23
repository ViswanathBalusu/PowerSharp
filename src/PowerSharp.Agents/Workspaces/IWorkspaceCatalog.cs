// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>The workspaces of an <see cref="AgentHost"/> (spec 41 section 4.2). A workspace holds one deck and belongs to one principal.</summary>
/// <remarks>
/// A principal reaches its own workspaces only. The ID of another one's workspace, of one that does not exist and a text that is no ID at all fail with the same
/// <see cref="AgentHostException"/>, <c>PSA4101</c>. A failure of the store is <c>PSA4114</c>. All members may be called concurrently.
/// </remarks>
public interface IWorkspaceCatalog
{
    /// <summary>Creates a workspace with an empty deck.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="title">The title, or <see langword="null"/> for a default. It has up to <see cref="WorkspaceInfo.MaxTitleLength"/> characters and no control characters.</param>
    /// <param name="cancellationToken">Cancels the call, after which there is no such workspace.</param>
    /// <returns>The workspace.</returns>
    /// <exception cref="AgentHostException">The title is not valid (<c>PSA4110</c>).</exception>
    ValueTask<WorkspaceInfo> CreateAsync(Principal principal, string? title = null, CancellationToken cancellationToken = default);

    /// <summary>Creates a workspace from one of <see cref="AgentHostOptions.Templates"/>.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="templateId">The ID of the template.</param>
    /// <param name="title">The title, or <see langword="null"/> for the name of the template.</param>
    /// <param name="cancellationToken">Cancels the call, after which there is no such workspace.</param>
    /// <returns>The workspace.</returns>
    /// <exception cref="AgentHostException">There is no such template, or the title is not valid (<c>PSA4110</c>).</exception>
    ValueTask<WorkspaceInfo> CreateFromTemplateAsync(Principal principal, string templateId, string? title = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a workspace from a deck in any format that PowerSharp reads. The content decides the format. A deck that is no PPTX file is converted, and the
    /// original is kept as an upload of the workspace.
    /// </summary>
    /// <param name="principal">The owner.</param>
    /// <param name="deck">The deck. It is read to its end and stays open.</param>
    /// <param name="title">The title, or <see langword="null"/> for one that is made from the name of the file.</param>
    /// <param name="fileName">The name of the file for people, or <see langword="null"/>. It is never used as a path.</param>
    /// <param name="cancellationToken">Cancels the call, after which there is no such workspace.</param>
    /// <returns>The workspace.</returns>
    /// <exception cref="AgentHostException">The deck is too large or cannot be read (<c>PSA4112</c>), or the title is not valid (<c>PSA4110</c>).</exception>
    ValueTask<WorkspaceInfo> CreateFromStreamAsync(
        Principal principal, Stream deck, string? title = null, string? fileName = null, CancellationToken cancellationToken = default);

    /// <summary>Lists the workspaces of a principal.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The workspaces, the oldest first. One whose record cannot be read is in the list with an error code.</returns>
    ValueTask<IReadOnlyList<WorkspaceInfo>> ListAsync(Principal principal, CancellationToken cancellationToken = default);

    /// <summary>Tells about a workspace, without loading its deck.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The workspace.</returns>
    ValueTask<WorkspaceInfo> GetAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default);

    /// <summary>Gives a workspace another title.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="title">The title.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The workspace.</returns>
    ValueTask<WorkspaceInfo> RenameAsync(Principal principal, string workspaceId, string title, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a workspace with its deck, threads, uploads and artifacts. There is no way back: ask the person first (FR-AGT-029). When a store fails in the
    /// middle, the workspace is still listed and can be deleted again.
    /// </summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="cancellationToken">Cancels the call before anything is deleted.</param>
    /// <returns>A task that ends when everything is deleted.</returns>
    ValueTask DeleteAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default);

    /// <summary>Saves a workspace now, if it has changes that are not in the store. The host does so by itself some time after a change.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the deck is stored.</returns>
    /// <exception cref="AgentHostException">The deck could not be saved (<c>PSA4114</c>). It stays in memory, and the host tries again.</exception>
    ValueTask SaveAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives the deck as a PPTX file at its present version (FR-AGT-032). This works as well when the store cannot be written, and for a deck that cannot be
    /// loaded any more, which is given as it was stored.
    /// </summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The file, which the caller disposes. Changes that come later are not in it.</returns>
    ValueTask<Stream> DownloadAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default);
}
