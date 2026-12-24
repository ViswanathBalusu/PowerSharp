// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Agents.A2A;

/// <summary>How a client signs in, as the Agent Card tells it (A2A 1.0 section 4.5). It only describes: the application itself authenticates.</summary>
public sealed record A2ASecurityScheme
{
    private A2ASecurityScheme()
    {
    }

    /// <summary>Gets a sentence for the developer of a client, or <see langword="null"/>.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the scopes that a client needs. Only OpenID Connect has them.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public IReadOnlyList<string> Scopes
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = Array.AsReadOnly<string>([.. value]);
        }
    } = [];

    internal string? HttpScheme { get; private init; }

    internal string? BearerFormat { get; private init; }

    internal string? ApiKeyLocation { get; private init; }

    internal string? ApiKeyName { get; private init; }

    internal Uri? DiscoveryUrl { get; private init; }

    internal bool IsMutualTls { get; private init; }

    /// <summary>A bearer token in the header <c>Authorization</c>.</summary>
    /// <param name="format">What the token is, for example <c>JWT</c>, or <see langword="null"/>.</param>
    /// <returns>The scheme.</returns>
    public static A2ASecurityScheme Bearer(string? format = null)
    {
        return new A2ASecurityScheme { HttpScheme = "Bearer", BearerFormat = format };
    }

    /// <summary>Another scheme of HTTP authentication.</summary>
    /// <param name="scheme">The name of the scheme, for example <c>Basic</c>.</param>
    /// <returns>The scheme.</returns>
    /// <exception cref="ArgumentException"><paramref name="scheme"/> is empty.</exception>
    public static A2ASecurityScheme Http(string scheme)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scheme);
        return new A2ASecurityScheme { HttpScheme = scheme };
    }

    /// <summary>A key in a header.</summary>
    /// <param name="header">The name of the header.</param>
    /// <returns>The scheme.</returns>
    /// <exception cref="ArgumentException"><paramref name="header"/> is empty.</exception>
    public static A2ASecurityScheme KeyInHeader(string header)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(header);
        return new A2ASecurityScheme { ApiKeyLocation = "header", ApiKeyName = header };
    }

    /// <summary>OpenID Connect.</summary>
    /// <param name="discoveryUrl">The URL of the discovery document.</param>
    /// <returns>The scheme.</returns>
    /// <exception cref="ArgumentException"><paramref name="discoveryUrl"/> is not absolute.</exception>
    public static A2ASecurityScheme OpenIdConnect(Uri discoveryUrl)
    {
        ArgumentNullException.ThrowIfNull(discoveryUrl);
        return discoveryUrl.IsAbsoluteUri
            ? new A2ASecurityScheme { DiscoveryUrl = discoveryUrl }
            : throw new ArgumentException("The URL is absolute.", nameof(discoveryUrl));
    }

    /// <summary>A certificate of the client.</summary>
    /// <returns>The scheme.</returns>
    public static A2ASecurityScheme MutualTls()
    {
        return new A2ASecurityScheme { IsMutualTls = true };
    }
}
