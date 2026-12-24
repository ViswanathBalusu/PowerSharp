// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Security;

namespace PowerSharp.Ai.Export;

/// <summary>Finds the secret that a request names (spec 27 section 12.7, FR-PDF-483). A request has the reference, never the secret.</summary>
public interface IExportSecretResolver
{
    /// <summary>Finds a secret.</summary>
    /// <param name="reference">The reference of the request, such as <c>vault:deck-password</c>. It comes from a model, so it is only a name to look up.</param>
    /// <returns>A new value, which the exporter disposes; or <see langword="null"/> when the host has no such secret or does not give it (<c>PSA2705</c>).</returns>
    SecretValue? Resolve(string reference);
}

/// <summary>Ready-made secret resolvers.</summary>
public static class ExportSecretResolvers
{
    /// <summary>Gets the resolver that has no secret.</summary>
    public static IExportSecretResolver None { get; } = new NoSecrets();

    private sealed class NoSecrets : IExportSecretResolver
    {
        public SecretValue? Resolve(string reference)
        {
            return null;
        }
    }
}
