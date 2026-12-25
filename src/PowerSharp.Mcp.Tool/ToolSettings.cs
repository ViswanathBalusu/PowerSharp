// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Mcp.Tool;

/// <summary>How clients reach the server.</summary>
internal enum TransportKind
{
    Stdio,
    Http,
}

/// <summary>What happens to destructive calls when the client cannot ask a person.</summary>
internal enum ApprovalMode
{
    /// <summary>They go on for a client on this machine and are refused for others.</summary>
    Ask,

    /// <summary>They go on.</summary>
    Allow,

    /// <summary>They are refused.</summary>
    Deny,
}

/// <summary>The limits for the content of files.</summary>
internal enum LimitsPreset
{
    Untrusted,
    Server,
    TrustedDesktop,
}

/// <summary>The settings of the program: the defaults, then the configuration file, then the command line. All paths are absolute.</summary>
internal sealed record ToolSettings
{
    internal TransportKind Transport { get; init; }

    /// <summary>Gets the directories, or <see langword="null"/> when nobody named any, which an empty list is not.</summary>
    internal IReadOnlyList<string>? AllowedRoots { get; init; }

    internal ApprovalMode Approval { get; init; }

    internal bool AllowOverwrite { get; init; }

    internal bool AcceptLegacyClients { get; init; } = true;

    internal string? AuditLog { get; init; }

    internal LimitsPreset Preset { get; init; }

    /// <summary>Gets the limits without those of the preset.</summary>
    internal McpServerLimits Limits { get; init; } = McpServerLimits.Default;

    internal HttpSettings Http { get; init; } = new();
}

/// <summary>The settings of the transport over HTTP.</summary>
internal sealed record HttpSettings
{
    internal string Bind { get; init; } = "127.0.0.1";

    internal int Port { get; init; } = McpHttpOptions.Default.Endpoint.Port;

    internal string Path { get; init; } = McpHttpOptions.Default.Path;

    internal IReadOnlyList<string> AllowedHosts { get; init; } = [];

    internal IReadOnlyList<string> AllowedOrigins { get; init; } = [];

    internal int Connections { get; init; } = McpHttpOptions.Default.MaxConnections;

    internal int ConcurrentCalls { get; init; } = McpHttpOptions.Default.MaxConcurrentCalls;

    internal int Subscriptions { get; init; } = McpHttpOptions.Default.MaxSubscriptions;

    internal string? Certificate { get; init; }

    internal string? CertificatePasswordFile { get; init; }

    internal bool TlsTerminatedByProxy { get; init; }

    internal AuthorizationSettings? Authorization { get; init; }
}

/// <summary>Which access tokens the server takes.</summary>
internal sealed record AuthorizationSettings(string Resource, string Issuer, string KeysFile)
{
    internal string SubjectClaim { get; init; } = "sub";

    internal string ReadScope { get; init; } = "slides:read";

    internal string WriteScope { get; init; } = "slides:write";

    internal string ExportScope { get; init; } = "slides:export";
}
