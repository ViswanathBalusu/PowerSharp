// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Protocol;

/// <summary>
/// Whether the client of a connection made the <c>initialize</c> handshake of revision 2025-11-25 and earlier (FR-AIS-126), and what such a client is
/// subscribed to: those revisions subscribe with <c>resources/subscribe</c> and hear of changed lists without asking.
/// </summary>
internal sealed class LegacyHandshake(bool isAccepted) : IDisposable
{
    private const int MaxSubscriptions = 1000;

    private readonly Lock _lock = new();
    private readonly Dictionary<string, McpSubscription> _subscriptions = new(StringComparer.Ordinal);
    private volatile bool _isDone;
    private bool _disposed;

    /// <summary>Checks a request before the SDK sees it.</summary>
    /// <exception cref="McpException">The request needs metadata, or the handshake is not accepted; the SDK turns it into the JSON-RPC error.</exception>
    internal void Check(JsonRpcRequest request)
    {
        if (request.Method == RequestMethods.Initialize)
        {
            if (!isAccepted)
            {
                string asked = request.Params is JsonObject parameters && parameters["protocolVersion"] is JsonValue version && version.GetValueKind() == JsonValueKind.String
                    ? version.GetValue<string>()
                    : string.Empty;
                throw new UnsupportedProtocolVersionException(
                    Server.ErrorMapping.Shown(asked), [Discovery.CurrentVersion], "This server implements revision " + Discovery.CurrentVersion + " and does not accept the initialize handshake.");
            }

            _isDone = true;
        }
        else if (!_isDone)
        {
            RequestMetadata.Require(request);
        }
    }

    /// <summary>Starts the notifications that a legacy client gets without asking.</summary>
    internal Task StartAsync(Func<McpSubscriptionFilter, Task<McpSubscription>> subscribe)
    {
        return _isDone ? AddAsync(string.Empty, () => subscribe(new McpSubscriptionFilter(true, true, true, []))) : Task.CompletedTask;
    }

    internal async Task AddAsync(string uri, Func<Task<McpSubscription>> subscribe)
    {
        lock (_lock)
        {
            if (_subscriptions.ContainsKey(uri))
            {
                return;
            }

            if (_subscriptions.Count > MaxSubscriptions)
            {
                throw new McpFailureException(McpFailureKind.InvalidParameters, "A client can subscribe to at most 1000 resources.");
            }
        }

        McpSubscription subscription = await subscribe().ConfigureAwait(false);
        lock (_lock)
        {
            if (!_disposed && _subscriptions.TryAdd(uri, subscription))
            {
                return;
            }
        }

        subscription.Dispose();
    }

    internal void Remove(string uri)
    {
        McpSubscription? subscription;
        lock (_lock)
        {
            _ = _subscriptions.Remove(uri, out subscription);
        }

        subscription?.Dispose();
    }

    public void Dispose()
    {
        McpSubscription[] subscriptions;
        lock (_lock)
        {
            _disposed = true;
            subscriptions = [.. _subscriptions.Values];
            _subscriptions.Clear();
        }

        foreach (McpSubscription subscription in subscriptions)
        {
            subscription.Dispose();
        }
    }
}
