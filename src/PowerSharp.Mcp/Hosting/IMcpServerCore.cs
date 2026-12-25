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
/// <param name="Method">The method that the transport found in the body and checked.</param>
/// <param name="Tool">The tool that a call names, or <see langword="null"/>.</param>
/// <param name="Body">The JSON-RPC message.</param>
/// <param name="ProtocolVersion">The revision, or <see langword="null"/> for the handshake of an old client.</param>
/// <param name="IsLegacy">Whether the client speaks a revision before 2026-07-28.</param>
internal sealed record McpHttpRequest(string Principal, string Method, string? Tool, ReadOnlyMemory<byte> Body, string? ProtocolVersion, bool IsLegacy)
{
    /// <summary>Gets whether other machines can reach the endpoint.</summary>
    internal bool IsRemote { get; init; }
}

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

    /// <summary>Gives a task of the caller.</summary>
    /// <exception cref="McpFailureException">The caller has no such task.</exception>
    McpTask GetTask(McpCaller caller, string id);

    /// <summary>Asks a task to stop. It says so itself when it has.</summary>
    /// <exception cref="McpFailureException">The caller has no such task.</exception>
    void CancelTask(McpCaller caller, string id);

    ValueTask<McpPage<McpPrompt>> ListPromptsAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken);

    ValueTask<string> GetPromptAsync(McpCaller caller, string name, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken);

    ValueTask<McpPage<McpResource>> ListResourcesAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken);

    ValueTask<McpPage<McpResource>> ListResourceTemplatesAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken);

    ValueTask<McpResourceContent> ReadResourceAsync(McpCaller caller, string uri, CancellationToken cancellationToken);

    /// <summary>Subscribes to what the caller may hear about. <paramref name="notify"/> must return at once.</summary>
    ValueTask<McpSubscription> SubscribeAsync(McpCaller caller, McpSubscriptionFilter filter, Action<McpChange> notify, CancellationToken cancellationToken);
}

/// <summary>The identity and the settings of the server.</summary>
internal sealed record McpServerInfo(string Name, string Title, string Version, string? Description, string Instructions, bool AcceptLegacyClients);

/// <summary>Who asks, and with which revision of the protocol.</summary>
/// <param name="Principal">The owner of the decks.</param>
/// <param name="ProtocolVersion">The revision, or <see langword="null"/> when it is not known.</param>
internal sealed record McpCaller(string Principal, string? ProtocolVersion)
{
    /// <summary>Gets whether the request declares that the client can show a form to a person.</summary>
    internal bool CanElicit { get; init; }

    /// <summary>Gets whether the request declares the Tasks extension.</summary>
    internal bool CanRunTasks { get; init; }

    /// <summary>Gets whether the request came through an endpoint that other machines can reach. Such a caller needs an approval that exists (D-140).</summary>
    internal bool IsRemote { get; init; }

    /// <summary>Gets the state that the server gave the client with a question, or <see langword="null"/>. It comes from the client, so it proves nothing by itself.</summary>
    internal string? RequestState { get; init; }

    /// <summary>Gets the answers to the questions.</summary>
    internal IReadOnlyDictionary<string, McpAnswer> Answers { get; init; } = new Dictionary<string, McpAnswer>();

    /// <summary>Gets what reports progress to the client, or <see langword="null"/> when it did not ask for it. It returns at once.</summary>
    internal Action<McpProgress>? Progress { get; init; }

    // Resource links in tool results came with revision 2025-06-18. The names are dates, so their order is that of the revisions.
    internal bool KnowsResourceLinks => ProtocolVersion is not null && string.CompareOrdinal(ProtocolVersion, "2025-06-18") >= 0;
}

/// <summary>A question to the person behind the client, as a form.</summary>
/// <param name="Message">What it is about.</param>
/// <param name="Schema">The flat JSON Schema of the form.</param>
internal sealed record McpQuestion(string Message, JsonElement Schema);

/// <summary>The answer to a question.</summary>
/// <param name="Action"><c>accept</c>, <c>decline</c> or <c>cancel</c>.</param>
/// <param name="Content">The fields of the form.</param>
internal sealed record McpAnswer(string Action, IReadOnlyDictionary<string, JsonElement> Content)
{
    internal bool IsAccepted => Action == "accept";
}

/// <summary>How far a call is.</summary>
/// <param name="Fraction">The share that is done, from 0 to 1.</param>
/// <param name="Message">What is being done, without text of a deck.</param>
internal readonly record struct McpProgress(double Fraction, string? Message);

internal enum McpTaskStatus
{
    Working,
    Completed,
    Failed,
    Cancelled,
}

/// <summary>The state of a task (FR-AIS-117).</summary>
internal sealed record McpTask(string Id, McpTaskStatus Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, TimeSpan TimeToLive, TimeSpan PollInterval)
{
    /// <summary>Gets the result of a completed task.</summary>
    internal McpToolResult? Result { get; init; }

    /// <summary>Gets the failure of the protocol that ended a failed task, or <see langword="null"/> for a defect.</summary>
    internal McpFailureException? Failure { get; init; }
}

/// <summary>How long and by whom a result may be kept (FR-AIS-220).</summary>
internal readonly record struct McpCache(TimeSpan TimeToLive, bool IsPublic);

internal sealed record McpPage<T>(IReadOnlyList<T> Items, string? NextCursor, McpCache Cache);

internal sealed record McpTool(string Name, string Title, string Description, JsonElement InputSchema, JsonElement? OutputSchema, Ai.ToolAnnotations? Annotations, string? Icon)
{
    /// <summary>Gets the document that shows the result in a host with MCP Apps, or <see langword="null"/>.</summary>
    internal string? View { get; init; }
}

internal sealed record McpPrompt(string Name, string Title, string Description, IReadOnlyList<McpPromptArgument> Arguments, string? Icon);

internal sealed record McpPromptArgument(string Name, string Description, bool IsRequired);

/// <summary>A resource, or a template of resources when <paramref name="Uri"/> has variables.</summary>
internal sealed record McpResource(string Uri, string Name, string Title, string Description, string MediaType, string? Icon)
{
    /// <summary>Gets whether this is a document of MCP Apps. Such a document needs no other domain and no permission, and says so.</summary>
    internal bool IsApp { get; init; }
}

/// <summary>What a resource holds: text or bytes.</summary>
internal sealed record McpResourceContent(string Uri, string MediaType, string? Text, ReadOnlyMemory<byte> Bytes, McpCache Cache)
{
    /// <summary>Gets whether this is a document of MCP Apps.</summary>
    internal bool IsApp { get; init; }
}

internal sealed record McpImage(ReadOnlyMemory<byte> Data, string MediaType);

/// <summary>The result of a tool.</summary>
/// <param name="Text">The text form, which every client understands.</param>
internal sealed record McpToolResult(string Text)
{
    internal JsonElement? Structured { get; init; }

    internal IReadOnlyList<McpImage> Images { get; init; } = [];

    internal IReadOnlyList<McpResource> Links { get; init; } = [];

    internal bool IsError { get; init; }

    /// <summary>Gets the task that makes the result, or <see langword="null"/> when this is the result.</summary>
    internal McpTask? Task { get; init; }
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
