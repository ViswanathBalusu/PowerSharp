// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Security;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>What the host gives the operations on protection and signatures (spec 32 section 12, FR-SEC-302): an operation has the name of a secret or a certificate, never the thing itself.</summary>
/// <param name="Secrets">Finds passwords, or <see langword="null"/> when the host has none.</param>
/// <param name="Certificates">Finds certificates, or <see langword="null"/> when the host has none.</param>
/// <param name="Timestamps">Gets the time stamps of a signature, or <see langword="null"/> when the host has no such service.</param>
internal sealed record HostSecurityServices(ISecretProvider? Secrets, ICertificateProvider? Certificates, ITimestampClient? Timestamps)
{
    /// <summary>Gets the services of a host that gives nothing.</summary>
    internal static HostSecurityServices None { get; } = new(null, null, null);

    /// <summary>Gets the resolver of the references.</summary>
    internal SecretReferenceResolver References => new(Secrets, Certificates);
}
