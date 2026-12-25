// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Mcp;

/// <summary>A <see cref="PowerSharpMcpServer"/> with its transports, which <see cref="McpServerBuilder"/> makes. Disposing it closes the port and the open decks.</summary>
public sealed class McpServerHost : IAsyncDisposable
{
    private readonly McpHttpOptions? _options;
    private McpHttpHost? _http;

    internal McpServerHost(PowerSharpMcpServer server, McpHttpOptions? options, bool isStdio)
    {
        Server = server;
        _options = options;
        IsStdio = isStdio;
    }

    /// <summary>Gets the server, for example to serve a further client over other streams. The host disposes it.</summary>
    public PowerSharpMcpServer Server { get; }

    /// <summary>Gets a value indicating whether the server speaks over standard input and output.</summary>
    public bool IsStdio { get; }

    /// <summary>Gets the address of the endpoint, or <see langword="null"/> before <see cref="StartAsync"/> and without HTTP.</summary>
    public Uri? Address => _http?.Address;

    /// <summary>Opens the port when the server speaks HTTP. A second call does nothing.</summary>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>A task that ends when clients can connect.</returns>
    /// <exception cref="IOException">The port is in use.</exception>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_options is not null)
        {
            _http ??= await Server.StartHttpAsync(_options, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Starts the server when it is not started, and serves until it is stopped, or until standard input closes when the server speaks over it.</summary>
    /// <param name="cancellationToken">Stops the server.</param>
    /// <returns>A task that ends with the server. Being stopped is no failure.</returns>
    /// <exception cref="IOException">The port is in use.</exception>
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await StartAsync(cancellationToken).ConfigureAwait(false);
            await (IsStdio ? Server.RunStdioAsync(cancellationToken) : Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // It was asked to end.
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_http is not null)
        {
            await _http.DisposeAsync().ConfigureAwait(false);
        }

        Server.Dispose();
    }
}
