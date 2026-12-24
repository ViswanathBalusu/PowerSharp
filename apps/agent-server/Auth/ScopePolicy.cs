// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Auth;

/// <summary>Which scopes a token needs, and what the server answers when it has none (FR-AGT-354, RFC 6750 section 3).</summary>
internal sealed class ScopePolicy(ServerOptions options)
{
    internal const string Scheme = "Bearer";

    /// <summary>Gets the scopes that a group of endpoints needs and the token does not have.</summary>
    internal string[] Missing(ServerIdentity identity, AccessGroups access)
    {
        return [.. ScopesOf(access).Where(scope => !identity.Scopes.Contains(scope, StringComparer.Ordinal))];
    }

    /// <summary>Gets the scopes that a group of endpoints needs.</summary>
    internal IEnumerable<string> ScopesOf(AccessGroups access)
    {
        if (options.Bearer is not { } bearer)
        {
            return [];
        }

        return new[]
        {
            access.HasFlag(AccessGroups.Read) ? bearer.ReadScope : null,
            access.HasFlag(AccessGroups.Write) ? bearer.WriteScope : null,
            access.HasFlag(AccessGroups.Export) ? bearer.ExportScope : null,
        }.OfType<string>().Distinct(StringComparer.Ordinal);
    }

    /// <summary>Gets the value of <c>WWW-Authenticate</c>.</summary>
    /// <param name="error">The error code, or <see langword="null"/> when there was no token.</param>
    /// <param name="access">What the endpoint needs.</param>
    internal string Challenge(string? error, AccessGroups access)
    {
        string scope = string.Join(' ', ScopesOf(access));
        string[] parts =
        [
            .. error is null ? Array.Empty<string>() : ["error=\"" + error + "\""],
            .. scope.Length == 0 || error == "invalid_token" ? Array.Empty<string>() : ["scope=\"" + scope + "\""],
            .. options.Mode == AuthenticationMode.Loopback ? Array.Empty<string>() : ["resource_metadata=\"" + ProtectedResourceMetadata.AddressOf(options) + "\""],
        ];
        return parts.Length == 0 ? Scheme : Scheme + " " + string.Join(", ", parts);
    }
}
