// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.Logging;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Logging;
using PowerSharp.AgentServer.Models;

namespace PowerSharp.AgentServer.Composition;

/// <summary>Builds the agent host on the stores of the data root (FR-AGT-005, FR-AGT-350) and ends both in the right order.</summary>
internal sealed class HostComposition : IAsyncDisposable
{
    private static readonly string[] s_templateExtensions = [".pptx", ".potx", ".ppsx", ".ppt", ".pot", ".odp", ".otp"];

    private readonly FileSystemStores _stores;
    private readonly Lazy<Task> _disposal;
    private IDisposable? _door;

    private HostComposition(FileSystemStores stores, AgentHost host, IServerChatClientFactory? models)
    {
        _stores = stores;
        Host = host;
        Models = models;
        _disposal = new Lazy<Task>(DisposeCoreAsync);
    }

    /// <summary>Gets the host.</summary>
    internal AgentHost Host { get; }

    /// <summary>Gets what makes the clients of the model, or <see langword="null"/> when no model is configured.</summary>
    internal IServerChatClientFactory? Models { get; }

    /// <summary>Opens the data root and makes the host.</summary>
    /// <exception cref="ServerConfigurationException">The data root is in use or cannot be written, or a template has a name that cannot be an ID.</exception>
    internal static HostComposition Create(ServerOptions options, IServerChatClientFactory? models, TimeProvider clock, ILogger logger)
    {
        // Asked first: a mistake there must not leave the data root locked.
        IReadOnlyList<WorkspaceTemplate> templates = ReadTemplates(options.Templates);
        FileSystemStores stores;
        try
        {
            stores = FileSystemStores.Open(options.DataRoot);
        }
        catch (AgentHostException)
        {
            throw new ServerConfigurationException("The directory of 'DataRoot' is used by another server, or this account cannot read and write it.");
        }

        try
        {
            var host = new AgentHost(new AgentHostOptions
            {
                ChatClientFactory = run => (models ?? throw new InvalidOperationException("No model is configured.")).CreateClient(run),
                WorkspaceStore = stores.Workspaces,
                ThreadStore = stores.Threads,
                ArtifactStore = stores.Artifacts,
                Templates = templates,

                // A run with a new thread makes a workspace, too, so the endpoint that makes them cannot be the only place with the bound.
                Limits = options.HostLimits with { MaxWorkspacesPerPrincipal = options.Limits.WorkspacesPerPrincipal },
                LogContent = options.LogContent,
                TimeProvider = clock,
                RunFailure = (run, exception) => ServerLog.RunFailed(logger, run.RunId, run.WorkspaceId, exception.GetType().Name, options.LogContent ? exception : null),
            });
            return new HostComposition(stores, host, models);
        }
        catch
        {
            stores.Dispose();
            throw;
        }
    }

    /// <summary>Has a door end before the host does. It is called while the server is put together.</summary>
    internal void EndWithHost(IDisposable door)
    {
        _door = door;
    }

    public ValueTask DisposeAsync()
    {
        return new ValueTask(_disposal.Value);
    }

    private async Task DisposeCoreAsync()
    {
        try
        {
            // Nobody may wait for a change that does not come any more.
            _door?.Dispose();

            // It saves the workspaces, so the stores must still be there.
            await Host.DisposeAsync();
        }
        finally
        {
            _stores.Dispose();
        }
    }

    // Read once at the start: a client names a template by its ID, and no ID becomes a path later.
    private static List<WorkspaceTemplate> ReadTemplates(string? directory)
    {
        if (directory is null)
        {
            return [];
        }

        if (!Directory.Exists(directory))
        {
            throw new ServerConfigurationException("The directory of 'Templates' does not exist.");
        }

        var templates = new List<WorkspaceTemplate>();
        foreach (string path in Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal))
        {
            // Office leaves such files next to a deck that is open.
            string name = Path.GetFileNameWithoutExtension(path);
            if (!s_templateExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) || name.StartsWith("~$", StringComparison.Ordinal) || name.StartsWith('.'))
            {
                continue;
            }

            if (name.Length > 128 || !name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
            {
                throw new ServerConfigurationException("The files in 'Templates' need names of letters, digits, '-', '_' and '.', because the name is the ID of the template.");
            }

            if (templates.Any(template => template.Id == name))
            {
                throw new ServerConfigurationException("Two files in 'Templates' have the same name with different extensions.");
            }

            templates.Add(new WorkspaceTemplate(
                name,
                name.Replace('-', ' ').Replace('_', ' '),
                _ => ValueTask.FromResult<Stream>(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan))));
        }

        return templates;
    }
}
