// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;

namespace PowerSharp.Mcp.Transports;

/// <summary>Where the server may listen (FR-AIS-122): on loopback, and anywhere else only when it asks for authorization.</summary>
internal static class BindingPolicy
{
    internal const string Refusal = "The server listens on an address that other machines can reach only when Authorization is set.";

    /// <summary>Tells whether an address is allowed.</summary>
    /// <param name="address">The local address, or <see langword="null"/> for a connection without one, such as a pipe or a test server in memory.</param>
    /// <param name="hasAuthorization">Whether the server checks tokens.</param>
    internal static bool Allows(IPAddress? address, bool hasAuthorization)
    {
        return hasAuthorization || address is null || IPAddress.IsLoopback(address);
    }
}
