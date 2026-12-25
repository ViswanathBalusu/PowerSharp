// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Ai;

namespace PowerSharp.Mcp;

/// <summary>
/// Puts a server together for a program that hosts it (FR-AIS-093): the transports, the directories it may use, the limits, the approvals, the model and the sessions. The
/// command line tool <c>powersharp-mcp</c> is built with it too.
/// </summary>
/// <remarks>
/// Without any setting the server speaks over standard input and output and has no file access. A setting that is made twice has its last value; directories and transports add up.
/// </remarks>
/// <example>
/// <code>
/// await using McpServerHost host = new McpServerBuilder()
///     .AllowDirectories(Path.GetFullPath("decks"))
///     .UseLimits(new McpServerLimits { MaxOpenDecks = 4 })
///     .UseHttp()
///     .Build();
/// await host.RunAsync(stop);
/// </code>
/// </example>
public sealed class McpServerBuilder
{
    private PowerSharpMcpServerOptions _options;
    private McpHttpOptions? _http;
    private bool _isStdio;

    /// <summary>Initializes a builder.</summary>
    /// <param name="options">The settings to begin with, or <see langword="null"/> for the default ones.</param>
    public McpServerBuilder(PowerSharpMcpServerOptions? options = null)
    {
        _options = options ?? PowerSharpMcpServerOptions.Default;
    }

    /// <summary>Serves the client that started the process, over standard input and output. This is what happens without a transport too.</summary>
    /// <returns>This builder.</returns>
    public McpServerBuilder UseStdio()
    {
        _isStdio = true;
        return this;
    }

    /// <summary>Serves clients over HTTP.</summary>
    /// <param name="options">The settings, or <see langword="null"/> for the default ones, which listen on loopback.</param>
    /// <returns>This builder.</returns>
    public McpServerBuilder UseHttp(McpHttpOptions? options = null)
    {
        _http = options ?? McpHttpOptions.Default;
        return this;
    }

    /// <summary>Adds directories in which decks can be opened and saved (<see cref="PowerSharpMcpServerOptions.AllowedRoots"/>).</summary>
    /// <param name="directories">The directories, as absolute paths.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directories"/> is <see langword="null"/>.</exception>
    public McpServerBuilder AllowDirectories(params IReadOnlyList<string> directories)
    {
        ArgumentNullException.ThrowIfNull(directories);
        _options = _options with { AllowedRoots = [.. _options.AllowedRoots, .. directories] };
        return this;
    }

    /// <summary>Gives each principal directories of its own (<see cref="PowerSharpMcpServerOptions.RootsOfPrincipal"/>), which take the place of those of <see cref="AllowDirectories"/>.</summary>
    /// <param name="directoriesOf">Gives the absolute paths for the ID of a principal.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directoriesOf"/> is <see langword="null"/>.</exception>
    public McpServerBuilder AllowDirectoriesOf(Func<string, IReadOnlyList<string>> directoriesOf)
    {
        ArgumentNullException.ThrowIfNull(directoriesOf);
        _options = _options with { RootsOfPrincipal = directoriesOf };
        return this;
    }

    /// <summary>Sets the limits.</summary>
    /// <param name="limits">The limits.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A limit is invalid.</exception>
    public McpServerBuilder UseLimits(McpServerLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        limits.Validate();
        _options = limits.ApplyTo(_options);
        return this;
    }

    /// <summary>Sets who decides about destructive calls of clients that cannot ask a person (<see cref="ToolsetOptions.Approval"/>).</summary>
    /// <param name="approval">The approver.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="approval"/> is <see langword="null"/>.</exception>
    public McpServerBuilder UseApproval(IApprovalHandler approval)
    {
        ArgumentNullException.ThrowIfNull(approval);
        _options = _options with { Tools = _options.Tools with { Approval = approval } };
        return this;
    }

    /// <summary>Sets the model for tools that need one.</summary>
    /// <param name="model">The model.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> is <see langword="null"/>.</exception>
    public McpServerBuilder UseModel(McpModelOptions model)
    {
        ArgumentNullException.ThrowIfNull(model);
        _options = _options with { Model = model };
        return this;
    }

    /// <summary>Takes the sessions from the host, so that decks which are open elsewhere in the program are served too (FR-AIS-108).</summary>
    /// <param name="sessions">The provider, which the host disposes after the server.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sessions"/> is <see langword="null"/>.</exception>
    public McpServerBuilder UseSessions(IPresentationSessionProvider sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        _options = _options with { Sessions = sessions };
        return this;
    }

    /// <summary>Changes any other setting.</summary>
    /// <param name="change">Makes the new settings from the present ones.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="change"/> is <see langword="null"/>.</exception>
    public McpServerBuilder Configure(Func<PowerSharpMcpServerOptions, PowerSharpMcpServerOptions> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        _options = change(_options);
        return this;
    }

    /// <summary>Checks the settings and makes the server. Nothing is served and no port is open before <see cref="McpServerHost.StartAsync"/>.</summary>
    /// <returns>The server with its transports.</returns>
    /// <exception cref="ArgumentException">A setting is invalid, for example an address that other machines can reach without authorization.</exception>
    /// <exception cref="IOException">The audit log cannot be opened.</exception>
    public McpServerHost Build()
    {
        if (_http is { } http)
        {
            http.Validate();
            PowerSharpMcpHttp.RequirePort(http);
        }

        return new McpServerHost(new PowerSharpMcpServer(_options), _http, _isStdio || _http is null);
    }
}
