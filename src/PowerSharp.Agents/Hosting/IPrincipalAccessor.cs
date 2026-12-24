// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Claims;

namespace PowerSharp.Agents;

/// <summary>
/// Makes the <see cref="Principal"/> of a request from the user that the application has authenticated (FR-AGT-003). Every door asks it, and answers a request without a
/// principal with 401. An application gives a door one of its own when <see cref="ClaimPrincipalAccessor"/> does not fit.
/// </summary>
/// <remarks>It is called for several requests at the same time. It must take nothing from the request itself, which a client can write what it likes into.</remarks>
public interface IPrincipalAccessor
{
    /// <summary>Gets who a request acts for.</summary>
    /// <param name="user">The user of the request, as the authentication of the application left it. It has no authenticated identity when nobody has signed in.</param>
    /// <returns>The principal, or <see langword="null"/> when nobody has signed in or the user has no usable ID.</returns>
    Principal? GetPrincipal(ClaimsPrincipal user);
}

/// <summary>Takes the ID of the principal from one claim of the authenticated user.</summary>
public sealed class ClaimPrincipalAccessor : IPrincipalAccessor
{
    /// <summary>Creates an accessor.</summary>
    /// <param name="claimType">The type of the claim: <see cref="ClaimTypes.NameIdentifier"/>, or for example <c>sub</c> when the claims of a token keep their names.</param>
    /// <exception cref="ArgumentException"><paramref name="claimType"/> is empty.</exception>
    public ClaimPrincipalAccessor(string claimType = ClaimTypes.NameIdentifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(claimType);
        ClaimType = claimType;
    }

    /// <summary>Gets the accessor for <see cref="ClaimTypes.NameIdentifier"/>.</summary>
    public static ClaimPrincipalAccessor Default { get; } = new();

    /// <summary>Gets the type of the claim.</summary>
    public string ClaimType { get; }

    /// <inheritdoc/>
    /// <remarks>
    /// Only authenticated identities count. When they name two different IDs, nobody can say who the request is for, and there is no principal.
    /// </remarks>
    public Principal? GetPrincipal(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        string? id = null;
        string? name = null;
        foreach (ClaimsIdentity identity in user.Identities)
        {
            if (!identity.IsAuthenticated)
            {
                continue;
            }

            foreach (Claim claim in identity.FindAll(ClaimType))
            {
                if (id is not null && !string.Equals(id, claim.Value, StringComparison.Ordinal))
                {
                    return null;
                }

                id = claim.Value;
                name ??= identity.Name;
            }
        }

        if (string.IsNullOrWhiteSpace(id) || id.Length > Principal.MaxIdLength || !HostText.IsWellFormed(id))
        {
            return null;
        }

        return new Principal(id, name is { Length: <= Principal.MaxDisplayNameLength } && HostText.IsWellFormed(name) ? name : null);
    }
}
