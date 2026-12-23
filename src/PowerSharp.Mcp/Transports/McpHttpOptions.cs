// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Net;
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
    /// address that other machines can reach needs <see cref="Authorization"/>. An application that maps the endpoint itself listens where it wants, and the
    /// endpoint then refuses requests on other addresses than loopback without authorization.
    /// </summary>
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

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(Endpoint, nameof(Endpoint));
        RequireNotNull(AllowedHosts, nameof(AllowedHosts));
        RequireNotNull(AllowedOrigins, nameof(AllowedOrigins));
        Authorization?.Validate();
        if (!BindingPolicy.Allows(Endpoint.Address, Authorization is not null))
        {
            ThrowInvalid(nameof(Endpoint), BindingPolicy.Refusal);
        }

        if (AllowedHosts.Count > 0 && Authorization is null)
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
