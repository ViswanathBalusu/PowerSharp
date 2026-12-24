// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Enhancements;
using PowerSharp.Primitives;

namespace PowerSharp.Provenance.Verification;

/// <summary>The settings of <see cref="ProvenanceVerifier"/>.</summary>
public sealed record ProvenanceVerifierOptions : OptionsBase
{
    /// <summary>Gets the options with their default values.</summary>
    public static ProvenanceVerifierOptions Default { get; } = new();

    /// <summary>
    /// Gets the DER-encoded certificates that the caller trusts. Without them <see cref="VerificationResult.Trust"/> is <see cref="SignerTrust.NotChecked"/>; the certificates of the
    /// system are never used, and neither is the network, so revocation is not checked.
    /// </summary>
    public IReadOnlyList<ReadOnlyMemory<byte>> TrustAnchors { get; init; } = [];

    /// <summary>Gets the limits, of which <see cref="EnhancementLimits.MaxManifestBytes"/>, the nesting depth and the box count apply here.</summary>
    public EnhancementLimits Limits { get; init; } = new();

    /// <summary>Gets the clock that judges whether certificates are valid.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(TrustAnchors, nameof(TrustAnchors));
        RequireNotNull(Limits, nameof(Limits));
        RequireNotNull(TimeProvider, nameof(TimeProvider));
        foreach (ReadOnlyMemory<byte> anchor in TrustAnchors)
        {
            try
            {
                X509CertificateLoader.LoadCertificate(anchor.Span).Dispose();
            }
            catch (CryptographicException)
            {
                ThrowInvalid(nameof(TrustAnchors), "A trust anchor is not a DER-encoded X.509 certificate.");
            }
        }
    }
}
