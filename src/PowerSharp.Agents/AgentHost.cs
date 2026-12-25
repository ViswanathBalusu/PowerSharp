// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// Lets people and agents work on decks together (spec 41): it keeps the workspaces and the threads of each principal, and tells what happens in a workspace. The
/// doors, such as AG-UI, A2A and REST, are made on top of it.
/// </summary>
/// <remarks>
/// <para>
/// The host trusts the <see cref="Principal"/> of a call: the application makes it from the authenticated request, never from what the client sent. Nothing of one
/// principal is visible to another.
/// </para>
/// <para>All members may be called concurrently. The host opens no connection and starts no process.</para>
/// </remarks>
/// <example>
/// <code>
/// await using var host = new AgentHost(new AgentHostOptions { ChatClientFactory = run => chatClient });
/// WorkspaceInfo workspace = await host.Workspaces.CreateAsync(new Principal(subject), "Plan");
/// </code>
/// </example>
public sealed partial class AgentHost : IAsyncDisposable
{
    private readonly WorkspaceCatalog _workspaces;

    /// <summary>Creates a host.</summary>
    /// <param name="options">The settings.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    public AgentHost(AgentHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        Options = options;
        _workspaces = new WorkspaceCatalog(options);
        var threads = new ThreadCatalog(options, _workspaces);
        Threads = threads;
        Canvas = new CanvasService(_workspaces, new SlideRenderer(options.Limits, CanvasCacheBinding.Of(options)));
        var exports = new ExportService(options, _workspaces);
        Artifacts = new ArtifactCatalog(options, _workspaces, new UploadService(options, _workspaces), exports);
        Runs = new RunRegistry(options, _workspaces, threads, exports);
    }

    /// <summary>Gets the settings.</summary>
    public AgentHostOptions Options { get; }

    /// <summary>Gets the workspaces.</summary>
    public IWorkspaceCatalog Workspaces => _workspaces;

    /// <summary>Gets the threads of the workspaces.</summary>
    public IThreadCatalog Threads { get; }

    /// <summary>Gets what shows the slides of the workspaces: images, hit maps, thumbnails and the pictures of a change that waits for an approval.</summary>
    public ICanvasService Canvas { get; }

    /// <summary>Gets the files of the workspaces: what people upload to work with, and what is exported from the decks.</summary>
    public IArtifactCatalog Artifacts { get; }

    /// <summary>
    /// Cancels every run, waits for the calls that use a workspace, saves every workspace that has unsaved changes and closes the decks. The stores stay open. Later calls fail with
    /// <see cref="ObjectDisposedException"/>.
    /// </summary>
    /// <returns>A task that ends when everything is saved.</returns>
    /// <exception cref="AgentHostException">A workspace could not be saved (<c>PSA4114</c>). All others were, and the host is disposed.</exception>
    public async ValueTask DisposeAsync()
    {
        await Runs.CloseAsync().ConfigureAwait(false);
        await _workspaces.DisposeAsync().ConfigureAwait(false);
    }
}
