// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;

namespace PowerSharp.Mcp;

/// <summary>An open port that serves a <see cref="PowerSharpMcpServer"/>. Disposing it closes the port and cancels the running calls.</summary>
public sealed class McpHttpHost : IAsyncDisposable
{
    private readonly WebApplication _application;

    internal McpHttpHost(WebApplication application, Uri address)
    {
        _application = application;
        Address = address;
    }

    /// <summary>Gets the address of the endpoint, with the port that was taken.</summary>
    public Uri Address { get; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        // Subscriptions never end by themselves, so there is nothing to wait for.
        using var now = new CancellationTokenSource();
        await now.CancelAsync().ConfigureAwait(false);
        try
        {
            await _application.StopAsync(now.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The connections were cut, as asked.
        }

        await _application.DisposeAsync().ConfigureAwait(false);
    }
}
