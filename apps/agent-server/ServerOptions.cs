// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;

namespace PowerSharp.AgentServer;

/// <summary>How a request proves who sends it (FR-AGT-353).</summary>
internal enum AuthenticationMode
{
    /// <summary>One person on this machine: a random token that is printed at the start.</summary>
    Loopback = 0,

    /// <summary>Bearer tokens of an issuer.</summary>
    Bearer = 1,
}

/// <summary>An address that the server listens on.</summary>
/// <param name="Address">The address, or <see langword="null"/> for all of them.</param>
/// <param name="IsLocalhost">Whether it is <c>localhost</c>, which is both loopback addresses.</param>
/// <param name="Port">The port; 0 takes a free one.</param>
/// <param name="IsHttps">Whether the server itself speaks TLS there.</param>
internal sealed record ListenAddress(IPAddress? Address, bool IsLocalhost, int Port, bool IsHttps)
{
    /// <summary>Gets a value indicating whether only this machine reaches the address.</summary>
    internal bool IsLoopback => IsLocalhost || (Address is not null && IPAddress.IsLoopback(Address));
}

/// <summary>Where bearer tokens come from and what they allow.</summary>
internal sealed record BearerOptions
{
    /// <summary>Gets the <c>iss</c> claim that a token must have.</summary>
    public required string Issuer { get; init; }

    /// <summary>Gets the <c>aud</c> claim that a token must have.</summary>
    public required string Audience { get; init; }

    /// <summary>Gets where the keys of the issuer (a JSON Web Key Set) are.</summary>
    public required Uri KeysAddress { get; init; }

    /// <summary>Gets the claim that names the person.</summary>
    public string PrincipalClaim { get; init; } = "sub";

    /// <summary>Gets the OpenID Connect authority where the web app signs people in.</summary>
    public required Uri Authority { get; init; }

    /// <summary>Gets the client ID of the web app at the authority. It is no secret.</summary>
    public string? ClientId { get; init; }

    /// <summary>Gets the scope for reading, or <see langword="null"/> when none is needed.</summary>
    public string? ReadScope { get; init; }

    /// <summary>Gets the scope for changing decks and running the agent, or <see langword="null"/> when none is needed.</summary>
    public string? WriteScope { get; init; }

    /// <summary>Gets the scope for exporting and downloading, or <see langword="null"/> when none is needed.</summary>
    public string? ExportScope { get; init; }
}

/// <summary>The model that the agent uses, behind the OpenAI-compatible chat-completions format (FR-AGT-359).</summary>
/// <param name="Address">The base address. There is no default one.</param>
/// <param name="Name">The name of the model.</param>
/// <param name="Key">The key.</param>
/// <param name="DisplayName">What people see, or <see langword="null"/> for the name.</param>
internal sealed record ModelOptions(Uri Address, string Name, ServerSecret Key, string? DisplayName);

/// <summary>What the server allows (FR-AGT-358). The host has further limits of its own.</summary>
internal sealed record ServerLimits
{
    /// <summary>Gets the most runs of one principal at a time.</summary>
    public int RunsPerPrincipal { get; init; } = 2;

    /// <summary>Gets the most runs at a time.</summary>
    public int Runs { get; init; } = 50;

    /// <summary>Gets the most open event streams of one principal.</summary>
    public int StreamsPerPrincipal { get; init; } = 8;

    /// <summary>Gets the most requests of one principal in a minute.</summary>
    public int RequestsPerMinute { get; init; } = 600;

    /// <summary>Gets the most workspaces of one principal.</summary>
    public int WorkspacesPerPrincipal { get; init; } = 50;

    /// <summary>Gets the most connections at a time, of people who have signed in or not.</summary>
    public int Connections { get; init; } = 1000;
}

/// <summary>The checked settings of the server. <see cref="ServerOptionsReader"/> makes them from the configuration.</summary>
internal sealed record ServerOptions
{
    /// <summary>Gets the addresses that the server listens on.</summary>
    public IReadOnlyList<ListenAddress> Addresses { get; init; } = [];

    /// <summary>Gets the origin under which browsers reach the server, or <see langword="null"/> in the loopback mode.</summary>
    public Uri? PublicAddress { get; init; }

    /// <summary>Gets the directory of the stores.</summary>
    public required string DataRoot { get; init; }

    /// <summary>Gets the directory of the built web app. It need not exist.</summary>
    public required string WebRoot { get; init; }

    /// <summary>Gets the directory of the templates, or <see langword="null"/> for none.</summary>
    public string? Templates { get; init; }

    /// <summary>Gets how requests are authenticated.</summary>
    public AuthenticationMode Mode => Bearer is null ? AuthenticationMode.Loopback : AuthenticationMode.Bearer;

    /// <summary>Gets the settings of the bearer mode, or <see langword="null"/> in the loopback mode.</summary>
    public BearerOptions? Bearer { get; init; }

    /// <summary>Gets the origins of other addresses whose pages may call the server.</summary>
    public IReadOnlyList<string> AllowedOrigins { get; init; } = [];

    /// <summary>Gets the names that a request may give as its host, without the port.</summary>
    public IReadOnlyList<string> AllowedHosts { get; init; } = [];

    /// <summary>Gets the file with the certificate and its key (PKCS #12), or <see langword="null"/>.</summary>
    public string? CertificateFile { get; init; }

    /// <summary>Gets the password of the certificate file, or <see langword="null"/>.</summary>
    public ServerSecret? CertificatePassword { get; init; }

    /// <summary>Gets a value indicating whether a proxy in front of the server speaks TLS with the clients.</summary>
    public bool TlsTerminatedByProxy { get; init; }

    /// <summary>Gets the model, or <see langword="null"/> when none is configured.</summary>
    public ModelOptions? Model { get; init; }

    /// <summary>Gets what the server allows.</summary>
    public ServerLimits Limits { get; init; } = new();

    /// <summary>Gets the limits of the host.</summary>
    public PowerSharp.Agents.AgentHostLimits HostLimits { get; init; } = PowerSharp.Agents.AgentHostLimits.Default;

    /// <summary>Gets a value indicating whether logs and traces may have what people and models wrote.</summary>
    public bool LogContent { get; init; }

    /// <summary>Gets a value indicating whether other agents can give work to this one over A2A.</summary>
    public bool HasA2A { get; init; }

    /// <summary>Gets a value indicating whether MCP clients can work on the decks.</summary>
    public bool HasMcp { get; init; }

    /// <summary>Gets how long runs may go on when the server stops.</summary>
    public TimeSpan ShutdownTimeout { get; init; } = TimeSpan.FromSeconds(20);
}

/// <summary>A setting is wrong. The message names the setting and never its value, which may be a secret.</summary>
internal sealed class ServerConfigurationException(string message) : Exception(message);
