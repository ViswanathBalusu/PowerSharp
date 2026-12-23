// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Mcp.Hosting;

/// <summary>
/// Speaks the protocol: JSON-RPC, versions, metadata and subscriptions on a pair of streams. Decision D-012, the official SDK or an implementation of our
/// own, is behind this interface: only <see cref="SdkServerCore"/> knows types of the SDK (docs/mcp/sdk-evaluation.md).
/// </summary>
internal interface IMcpServerCore
{
    /// <summary>Serves one client until its input ends or the server is stopped.</summary>
    Task RunAsync(IMcpApplication application, string principal, Stream input, Stream output, CancellationToken cancellationToken);

    /// <summary>Answers one request of a client that has no connection. Nothing is kept for the next one.</summary>
    /// <exception cref="OperationCanceledException">The client is gone or the time of its token is over.</exception>
    Task RunAsync(IMcpApplication application, McpHttpRequest request, IMcpHttpReply reply, CancellationToken cancellationToken);
}

/// <summary>A request that came over HTTP and passed the checks of the transport.</summary>
/// <param name="Principal">The owner of the decks.</param>
/// <param name="Body">The JSON-RPC message.</param>
/// <param name="ProtocolVersion">The revision, or <see langword="null"/> for the handshake of an old client.</param>
/// <param name="IsLegacy">Whether the client speaks a revision before 2026-07-28.</param>
internal sealed record McpHttpRequest(string Principal, ReadOnlyMemory<byte> Body, string? ProtocolVersion, bool IsLegacy);

/// <summary>Takes the messages of the server for one HTTP request: either one single message, or events.</summary>
internal interface IMcpHttpReply
{
    /// <summary>Answers with one message.</summary>
    /// <param name="message">The message in UTF-8.</param>
    /// <param name="errorCode">The JSON-RPC error code, or <see langword="null"/> for a result.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    Task WriteSingleAsync(ReadOnlyMemory<byte> message, int? errorCode, CancellationToken cancellationToken);

    Task WriteEventAsync(ReadOnlyMemory<byte> message, CancellationToken cancellationToken);
}

/// <summary>What the server offers, in terms that no protocol library owns.</summary>
internal interface IMcpApplication
{
    McpServerInfo Info { get; }

    ValueTask<McpPage<McpTool>> ListToolsAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken);

    ValueTask<McpToolResult> CallToolAsync(McpCaller caller, string name, IEnumerable<KeyValuePair<string, JsonElement>> arguments, CancellationToken cancellationToken);

    ValueTask<McpPage<McpPrompt>> ListPromptsAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken);

    ValueTask<string> GetPromptAsync(McpCaller caller, string name, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken);

    ValueTask<McpPage<McpResource>> ListResourcesAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken);

    ValueTask<McpPage<McpResource>> ListResourceTemplatesAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken);

    ValueTask<McpResourceContent> ReadResourceAsync(McpCaller caller, string uri, CancellationToken cancellationToken);

    /// <summary>Subscribes to what the caller may hear about. <paramref name="notify"/> must return at once.</summary>
    ValueTask<McpSubscription> SubscribeAsync(McpCaller caller, McpSubscriptionFilter filter, Action<McpChange> notify, CancellationToken cancellationToken);
}

/// <summary>The identity and the settings of the server.</summary>
internal sealed record McpServerInfo(string Name, string Title, string Version, string Instructions, bool AcceptLegacyClients);

/// <summary>Who asks, and with which revision of the protocol.</summary>
/// <param name="Principal">The owner of the decks.</param>
/// <param name="ProtocolVersion">The revision, or <see langword="null"/> when it is not known.</param>
internal sealed record McpCaller(string Principal, string? ProtocolVersion)
{
    // Resource links in tool results came with revision 2025-06-18. The names are dates, so their order is that of the revisions.
    internal bool KnowsResourceLinks => ProtocolVersion is not null && string.CompareOrdinal(ProtocolVersion, "2025-06-18") >= 0;
}

/// <summary>How long and by whom a result may be kept (FR-AIS-220).</summary>
internal readonly record struct McpCache(TimeSpan TimeToLive, bool IsPublic);

internal sealed record McpPage<T>(IReadOnlyList<T> Items, string? NextCursor, McpCache Cache);

internal sealed record McpTool(string Name, string Title, string Description, JsonElement InputSchema, JsonElement? OutputSchema, Ai.ToolAnnotations? Annotations, string? Icon);

internal sealed record McpPrompt(string Name, string Title, string Description, IReadOnlyList<McpPromptArgument> Arguments, string? Icon);

internal sealed record McpPromptArgument(string Name, string Description, bool IsRequired);

/// <summary>A resource, or a template of resources when <paramref name="Uri"/> has variables.</summary>
internal sealed record McpResource(string Uri, string Name, string Title, string Description, string MediaType, string? Icon);

/// <summary>What a resource holds: text or bytes.</summary>
internal sealed record McpResourceContent(string Uri, string MediaType, string? Text, ReadOnlyMemory<byte> Bytes, McpCache Cache);

internal sealed record McpImage(ReadOnlyMemory<byte> Data, string MediaType);

/// <summary>The result of a tool.</summary>
/// <param name="Text">The text form, which every client understands.</param>
internal sealed record McpToolResult(string Text)
{
    internal JsonElement? Structured { get; init; }

    internal IReadOnlyList<McpImage> Images { get; init; } = [];

    internal IReadOnlyList<McpResource> Links { get; init; } = [];

    internal bool IsError { get; init; }
}

internal sealed record McpSubscriptionFilter(bool Tools, bool Prompts, bool Resources, IReadOnlyList<string> Uris);

/// <summary>A subscription: the part of the filter that the server honours, until it is disposed.</summary>
internal sealed class McpSubscription(McpSubscriptionFilter accepted, IReadOnlyList<IDisposable> parts) : IDisposable
{
    internal McpSubscriptionFilter Accepted { get; } = accepted;

    public void Dispose()
    {
        foreach (IDisposable part in parts)
        {
            part.Dispose();
        }
    }
}

internal enum McpChangeKind
{
    Tools,
    Prompts,
    Resources,
    ResourceUpdated,
}

/// <summary>Something changed.</summary>
/// <param name="Kind">What changed.</param>
/// <param name="Uri">The resource, for <see cref="McpChangeKind.ResourceUpdated"/>.</param>
internal readonly record struct McpChange(McpChangeKind Kind, string? Uri = null);

internal enum McpFailureKind
{
    /// <summary>The parameters of the request are wrong.</summary>
    InvalidParameters,

    /// <summary>There is no such resource. Revisions before 2026-07-28 have a code of their own for this.</summary>
    ResourceNotFound,

    /// <summary>The client did not declare a capability that the request needs; <see cref="McpFailureException.Subject"/> names it.</summary>
    MissingClientCapability,
}

/// <summary>A failure of the protocol, which becomes a JSON-RPC error. Failures of tools are results (FR-AIS-118).</summary>
internal sealed class McpFailureException(McpFailureKind kind, string message, string? subject = null) : Exception(message)
{
    internal McpFailureKind Kind { get; } = kind;

    /// <summary>Gets the URI or the capability that the failure is about.</summary>
    internal string? Subject { get; } = subject;
}
