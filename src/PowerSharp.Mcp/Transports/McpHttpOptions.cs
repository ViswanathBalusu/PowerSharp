// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Mcp.Transports;
using PowerSharp.Primitives;

namespace PowerSharp.Mcp;

/// <summary>The settings of the Streamable HTTP transport (FR-AIS-121 to FR-AIS-125).</summary>
public sealed record McpHttpOptions : OptionsBase
{
    /// <summary>Gets the default settings: loopback, without authorization.</summary>
    public static McpHttpOptions Default { get; } = new();

    /// <summary>
    /// Gets the address that <see cref="PowerSharpMcpHttp.StartHttpAsync"/> listens on, port 8931 of 127.0.0.1 by default; port 0 takes a free one. An
    /// address that other machines can reach needs <see cref="Authorization"/> and either <see cref="Certificate"/> or <see cref="TlsTerminatedByProxy"/>. An application that maps the endpoint itself listens where it wants, and the
    /// endpoint then refuses requests on other addresses than loopback without authorization or over plain HTTP.
    /// </summary>
    /// <remarks>
    /// Loopback protects only as long as nothing passes requests on to it. A proxy or a tunnel on this machine that sets the <c>Host</c> header to 127.0.0.1
    /// or localhost opens a server without <see cref="Authorization"/> to everybody who reaches the proxy. Set it whenever there is a proxy, and let the proxy
    /// keep the <c>Host</c> header.
    /// </remarks>
    public IPEndPoint Endpoint { get; init; } = new(IPAddress.Loopback, 8931);

    /// <summary>Gets the path of the endpoint.</summary>
    public string Path { get; init; } = "/mcp";

    /// <summary>
    /// Gets the names, without a port, that a request may have in its <c>Host</c> header, beside the loopback names and the host of the protected resource.
    /// The check keeps web pages out that make their own name lead to this machine. Other names need <see cref="Authorization"/>.
    /// </summary>
    public IReadOnlyList<string> AllowedHosts { get; init; } = [];

    /// <summary>Gets the origins, such as <c>https://app.example.com</c>, whose web pages may call the server. Requests without an origin do not come from a page.</summary>
    public IReadOnlyList<string> AllowedOrigins { get; init; } = [];

    /// <summary>Gets the settings of the authorization, or <see langword="null"/>, the default, for none. Without it every program on this machine can use the server.</summary>
    public McpAuthorizationOptions? Authorization { get; init; }

    /// <summary>
    /// Gets how the endpoint learns who asks in an application that authenticates its requests itself, or <see langword="null"/>, the default. It cannot be set together with
    /// <see cref="Authorization"/>, and only <see cref="PowerSharpMcpHttp.MapPowerSharpMcp"/> can use it: a server on a port of its own has no such application.
    /// </summary>
    public McpHostAuthentication? HostAuthentication { get; init; }

    /// <summary>Gets whether every request has a principal.</summary>
    internal bool HasAuthentication => Authorization is not null || HostAuthentication is not null;

    /// <summary>Gets the certificate, with its private key, for HTTPS, or <see langword="null"/> for plain HTTP. The caller disposes it after the host.</summary>
    public X509Certificate2? Certificate { get; init; }

    /// <summary>
    /// Gets whether a proxy in front of the server takes TLS off, so that plain HTTP arrives on an address other than loopback. Set it only when nobody but the
    /// proxy can reach the address: the server cannot check that, and tokens are readable between the two.
    /// </summary>
    public bool TlsTerminatedByProxy { get; init; }

    /// <summary>Gets the most connections that <see cref="PowerSharpMcpHttp.StartHttpAsync"/> keeps open at a time, 1000 by default. Further ones are closed.</summary>
    public int MaxConnections { get; init; } = 1000;

    /// <summary>Gets the most requests of one principal that run at a time, 16 by default. Further ones are answered with 429. Without authorization all clients are one principal.</summary>
    public int MaxConcurrentCalls { get; init; } = 16;

    /// <summary>Gets the most subscriptions that one principal has open, 16 by default. Further ones are answered with 429.</summary>
    public int MaxSubscriptions { get; init; } = 16;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(Endpoint, nameof(Endpoint));
        RequireNotNull(AllowedHosts, nameof(AllowedHosts));
        RequireNotNull(AllowedOrigins, nameof(AllowedOrigins));
        Authorization?.Validate();
        HostAuthentication?.Validate();
        if (Authorization is not null && HostAuthentication is not null)
        {
            ThrowInvalid(nameof(HostAuthentication), "Either the endpoint checks the tokens or the application does: set Authorization or HostAuthentication, not both.");
        }

        RequireAtLeast(MaxConnections, 1, nameof(MaxConnections));
        RequireAtLeast(MaxConcurrentCalls, 1, nameof(MaxConcurrentCalls));
        RequireAtLeast(MaxSubscriptions, 1, nameof(MaxSubscriptions));
        if (Certificate is { HasPrivateKey: false })
        {
            ThrowInvalid(nameof(Certificate), "The certificate needs its private key.");
        }

        if (!BindingPolicy.Allows(Endpoint.Address, HasAuthentication, Certificate is not null || TlsTerminatedByProxy))
        {
            ThrowInvalid(nameof(Endpoint), !HasAuthentication ? BindingPolicy.Refusal : BindingPolicy.PlainRefusal);
        }

        if (AllowedHosts.Count > 0 && !HasAuthentication)
        {
            ThrowInvalid(nameof(AllowedHosts), "Other host names than those of loopback mean that other machines can reach the server, which needs Authorization.");
        }

        if (string.IsNullOrEmpty(Path) || Path[0] != '/' || Path.AsSpan().ContainsAny("{}*?#"))
        {
            ThrowInvalid(nameof(Path), "Path must begin with a slash and is no pattern.");
        }

        foreach (string origin in AllowedOrigins)
        {
            if (!Uri.TryCreate(origin, UriKind.Absolute, out Uri? uri) || uri.GetLeftPart(UriPartial.Authority) != origin)
            {
                ThrowInvalid(nameof(AllowedOrigins), "An origin is a scheme, a host and a port, without a path; a wildcard is not possible.");
            }
        }
    }
}
