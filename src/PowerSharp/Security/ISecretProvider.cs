// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Security;

/// <summary>
/// Resolves the name of a secret to its value (spec 32 section 3.3 and section 12, FR-SEC-302). The host implements it, and the
/// library never reads secrets from the environment, from files or from the network on its own.
/// </summary>
/// <remarks>
/// <para>
/// Operations carry a secret only as a reference name (the <c>secretRef</c> of an operation), never as a value, so that the secret does not
/// appear in an operation log, a diagnostic or the context of an agent. The host decides where the value lives: a key vault, an operating
/// system store, a prompt to the user.
/// </para>
/// <para>
/// Every call returns a new <see cref="SecretValue"/> that the caller owns and disposes after use. A provider must therefore not hand
/// out the same instance twice, and must not keep a plain-text copy longer than it has to. A provider must not put the secret, or the
/// reference of a secret that is not found, in an exception message that it throws.
/// </para>
/// </remarks>
public interface ISecretProvider
{
    /// <summary>Resolves a reference name to a secret.</summary>
    /// <param name="reference">The reference name chosen by the host, for example the <c>secretRef</c> of an operation.</param>
    /// <returns>A new secret that the caller disposes, or <see langword="null"/> when the host has no secret of that name.</returns>
    SecretValue? GetSecret(string reference);
}
