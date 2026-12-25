// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;
using PowerSharp.Mcp.Auth;
using PowerSharp.Mcp.Client;
using PowerSharp.Mcp.Sandbox;
using PowerSharp.Mcp.Server;

namespace PowerSharp.Mcp.Hosting;

/// <summary>The PowerSharp server behind the protocol: it finds the session of the caller and passes the request to its handler.</summary>
internal sealed class McpApplication : IMcpApplication, IDisposable
{
    private readonly SessionManager _sessions;
    private readonly AuditLog? _audit;
    private readonly TaskManager _tasks;
    private readonly SandboxProvider _sandboxes;
    private readonly ToolHandler _tools;
    private readonly SubscriptionHandler _subscriptions = new();
    private readonly Action<Exception, string>? _unexpected;

    internal McpApplication(PowerSharpMcpServerOptions options)
    {
        _unexpected = options.Tools.UnexpectedError;
        _audit = options.Audit is { } audit ? new AuditLog(audit, options.TimeProvider, options.Tools.UnexpectedError!) : null;
        var limits = new SessionLimits(options.CallTimeout, options.TimeProvider);
        _tasks = new TaskManager(options.TimeProvider, ReportUnexpected);
        _sandboxes = new SandboxProvider(options.AllowedRoots, options.RootsOfPrincipal, options.AllowOverwriteWithoutApproval);
        _tools = new ToolHandler(options.Tools, _sandboxes, limits, _audit, new RequestStateProtector(options.TimeProvider), new ModelSource(options.Model, options.FeatureTools));
        _sessions = new SessionManager(options.Sessions, options.Session, options.DeckIdleTimeout, options.TimeProvider);

        // The limits of sessions that the host makes itself are not known here.
        string? description = options.Sessions is null ? McpLimitsOptions.Describe(options.Session.Limits) : null;
        Info = new McpServerInfo(Catalog.ServerName, Catalog.ServerTitle, VersionOf(typeof(McpApplication).Assembly), description, Catalog.Instructions, options.AcceptLegacyClients);
        Resources = new ResourceHandler(options.Tools, limits);
    }

    public McpServerInfo Info { get; }

    internal ResourceHandler Resources { get; }

    /// <summary>Closes the sessions that the server made itself, and the log.</summary>
    public void Dispose()
    {
        _tasks.Dispose();
        _sessions.Dispose();
        _audit?.Dispose();
    }

    public async ValueTask<McpPage<McpTool>> ListToolsAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken)
    {
        using SessionLease lease = await _sessions.AcquireAsync(caller.Principal, cancellationToken).ConfigureAwait(false);
        return _tools.List(lease.Session, cursor);
    }

    public async ValueTask<McpToolResult> CallToolAsync(
        McpCaller caller, string name, IEnumerable<KeyValuePair<string, JsonElement>> arguments, CancellationToken cancellationToken)
    {
        if (caller.CanRunTasks && _tools.RunsAsTask(name, caller, arguments.Any(static item => item.Key == "output" && Overwrites(item.Value))))
        {
            // The message that the arguments are part of is gone when the task reads them.
            KeyValuePair<string, JsonElement>[] kept = [.. arguments.Select(static item => KeyValuePair.Create(item.Key, item.Value.Clone()))];
            McpCaller later = caller with { CanRunTasks = false, Progress = null };
            if (_tasks.TryStart(caller.Principal, stop => CallToolAsync(later, name, kept, stop).AsTask(), GroupOf(name)) is { } task)
            {
                return new McpToolResult(string.Empty) { Task = task };
            }

            arguments = kept;
        }

        using SessionLease lease = await _sessions.AcquireAsync(caller.Principal, cancellationToken).ConfigureAwait(false);
        return await _tools.CallAsync(lease, caller, name, arguments, cancellationToken).ConfigureAwait(false);
    }

    private static bool Overwrites(JsonElement output)
    {
        return output.ValueKind == JsonValueKind.Object && output.TryGetProperty("overwrite", out JsonElement value) && value.ValueKind == JsonValueKind.True;
    }

    public McpTask GetTask(McpCaller caller, string id)
    {
        RequireTasks(caller);
        return _tasks.Get(caller.Principal, id);
    }

    public void CancelTask(McpCaller caller, string id)
    {
        RequireTasks(caller);
        _tasks.Cancel(caller.Principal, id);
    }

    private static void RequireTasks(McpCaller caller)
    {
        if (!caller.CanRunTasks)
        {
            throw new McpFailureException(McpFailureKind.MissingClientCapability, "The request must declare the Tasks extension.", Protocol.TaskMessages.Extension);
        }
    }

    public ValueTask<McpPage<McpPrompt>> ListPromptsAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(PromptHandler.List(cursor));
    }

    public ValueTask<string> GetPromptAsync(McpCaller caller, string name, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(PromptHandler.Get(name, arguments));
    }

    public async ValueTask<McpPage<McpResource>> ListResourcesAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken)
    {
        using SessionLease lease = await _sessions.AcquireAsync(caller.Principal, cancellationToken).ConfigureAwait(false);
        return ResourceHandler.List(lease.Session, cursor);
    }

    public ValueTask<McpPage<McpResource>> ListResourceTemplatesAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(ResourceHandler.ListTemplates(cursor));
    }

    public async ValueTask<McpResourceContent> ReadResourceAsync(McpCaller caller, string uri, CancellationToken cancellationToken)
    {
        using SessionLease lease = await _sessions.AcquireAsync(caller.Principal, cancellationToken).ConfigureAwait(false);
        if (uri.StartsWith(ExportLinks.Prefix, StringComparison.Ordinal))
        {
            return await ResourceHandler.ReadExportAsync(_sandboxes.For(caller.Principal), _tools.FindExport(lease.Session, uri), uri, cancellationToken).ConfigureAwait(false);
        }

        return await Resources.ReadAsync(lease.Session, uri, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<McpSubscription> SubscribeAsync(McpCaller caller, McpSubscriptionFilter filter, Action<McpChange> notify, CancellationToken cancellationToken)
    {
        // The subscription keeps the session, so that the principal finds the same one when it opens a deck later on.
        SessionLease lease = await _sessions.AcquireAsync(caller.Principal, cancellationToken).ConfigureAwait(false);
        try
        {
            McpSubscription subscription = _subscriptions.Subscribe(lease.Session, filter, notify);
            return new McpSubscription(subscription.Accepted, [subscription, lease]);
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    /// <summary>Gets what a tool does, for the scopes of a token.</summary>
    internal ToolGroup GroupOf(string tool)
    {
        return _tools.GroupOf(tool);
    }

    /// <summary>Gets what the tool of a task does, or <see langword="null"/> when the principal has no such task.</summary>
    internal ToolGroup? GroupOfTask(string principal, string id)
    {
        return _tasks.GroupOf(principal, id);
    }

    /// <summary>Tells the host about a failure that the client only sees as one.</summary>
    internal void ReportUnexpected(Exception exception)
    {
        _unexpected?.Invoke(exception, RandomNumberGenerator.GetHexString(32, lowercase: true));
    }

    /// <summary>Tells the subscribers that the tools or the prompts changed, which happens when the host configures features later on.</summary>
    internal void NotifyListChanged(McpChangeKind kind)
    {
        _subscriptions.NotifyListChanged(kind);
    }

    private static string VersionOf(Assembly assembly)
    {
        // Without the commit that the build may add after a plus sign.
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }
}
