// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp;

/// <summary>
/// An MCP server for presentations (spec 39 section 7): the tools of <see cref="PowerSharpTools"/>, tools that open and save files, resources with deck
/// views and slide images, and prompts. It implements revision 2026-07-28 of the protocol and serves clients of older revisions too.
/// </summary>
/// <remarks>The server starts no process, and it opens a port only when <see cref="PowerSharpMcpHttp.StartHttpAsync"/> is called.</remarks>
/// <example>
/// <code>
/// using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { AllowedRoots = [Environment.CurrentDirectory] });
/// await server.RunStdioAsync(stop);
/// </code>
/// </example>
public sealed class PowerSharpMcpServer : IDisposable
{
    /// <summary>The principal of the client on standard input and output: whoever started the process.</summary>
    public const string LocalPrincipal = "local";

    /// <summary>Initializes a server.</summary>
    /// <param name="options">The settings, or <see langword="null"/> for the default ones.</param>
    /// <exception cref="ArgumentException">The settings are invalid.</exception>
    /// <exception cref="IOException">The audit log cannot be opened.</exception>
    public PowerSharpMcpServer(PowerSharpMcpServerOptions? options = null)
        : this(options ?? PowerSharpMcpServerOptions.Default, new SdkServerCore())
    {
    }

    internal PowerSharpMcpServer(PowerSharpMcpServerOptions options, IMcpServerCore core)
    {
        options.Validate();
        Core = core;
        Options = options;
        Application = new McpApplication(options);
    }

    internal McpApplication Application { get; }

    internal IMcpServerCore Core { get; }

    internal PowerSharpMcpServerOptions Options { get; }

    /// <summary>Serves one client until its input ends or the server is stopped. Several clients can be served at the same time.</summary>
    /// <param name="input">The messages of the client, one JSON object on each line.</param>
    /// <param name="output">Receives the messages of the server.</param>
    /// <param name="principal">
    /// The owner of the decks that the client sees. The host must have authenticated it: clients with the same principal share their decks.
    /// </param>
    /// <param name="cancellationToken">Stops the server.</param>
    /// <returns>A task that ends with the client.</returns>
    /// <exception cref="ArgumentNullException">A stream is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="principal"/> is empty.</exception>
    public Task RunAsync(Stream input, Stream output, string principal = LocalPrincipal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentException.ThrowIfNullOrEmpty(principal);
        return Core.RunAsync(Application, principal, input, output, cancellationToken);
    }

    /// <summary>Serves the client that started this process, over standard input and output, until the input closes (FR-AIS-120).</summary>
    /// <param name="cancellationToken">Stops the server.</param>
    /// <returns>A task that ends with the client; the process should end then too.</returns>
    /// <remarks>Standard output belongs to the protocol. While the server runs, <see cref="Console.Out"/> writes to standard error.</remarks>
    public Task RunStdioAsync(CancellationToken cancellationToken = default)
    {
        return Transports.StdioTransport.RunAsync((input, output, stop) => RunAsync(input, output, LocalPrincipal, stop), cancellationToken);
    }

    /// <summary>Closes the decks of the sessions that the server made itself.</summary>
    public void Dispose()
    {
        Application.Dispose();
    }
}
