// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;

namespace PowerSharp.Mcp.Transports;

/// <summary>Where the server may listen (FR-AIS-122): on loopback, and anywhere else only when it asks for authorization and the tokens are encrypted on the way.</summary>
internal static class BindingPolicy
{
    internal const string Refusal = "The server listens on an address that other machines can reach only when Authorization is set.";
    internal const string PlainRefusal = "On an address that other machines can reach, tokens must be encrypted on the way: set Certificate, or TlsTerminatedByProxy when a proxy with TLS is in front.";

    /// <summary>Tells whether an address is allowed.</summary>
    /// <param name="address">The local address, or <see langword="null"/> for a connection without one, such as a pipe or a test server in memory.</param>
    /// <param name="hasAuthorization">Whether the server checks tokens.</param>
    /// <param name="isEncrypted">Whether the connection has TLS, here or at the proxy in front.</param>
    internal static bool Allows(IPAddress? address, bool hasAuthorization, bool isEncrypted)
    {
        return (hasAuthorization && isEncrypted) || address is null || IPAddress.IsLoopback(address);
    }
}
