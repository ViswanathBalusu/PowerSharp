// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Provenance.Signing;

/// <summary>
/// The signature algorithms of C2PA (C2PA technical specification, "Digital Signatures"), with their COSE algorithm
/// identifiers (RFC 9053).
/// </summary>
public enum ProvenanceSigningAlgorithm
{
    /// <summary>ECDSA with P-256 and SHA-256 (COSE <c>ES256</c>, -7).</summary>
    ES256 = 0,

    /// <summary>ECDSA with P-384 and SHA-384 (COSE <c>ES384</c>, -35).</summary>
    ES384 = 1,

    /// <summary>ECDSA with P-521 and SHA-512 (COSE <c>ES512</c>, -36).</summary>
    ES512 = 2,

    /// <summary>RSASSA-PSS with SHA-256, MGF1 with SHA-256 and a 32-byte salt (COSE <c>PS256</c>, -37).</summary>
    PS256 = 3,

    /// <summary>RSASSA-PSS with SHA-384, MGF1 with SHA-384 and a 48-byte salt (COSE <c>PS384</c>, -38).</summary>
    PS384 = 4,

    /// <summary>RSASSA-PSS with SHA-512, MGF1 with SHA-512 and a 64-byte salt (COSE <c>PS512</c>, -39).</summary>
    PS512 = 5,
}

/// <summary>
/// Supplies the certificate chain and the private key operation for signing a C2PA claim (FR-ENH-166). The library never
/// sees the private key: an implementation can wrap an <see cref="System.Security.Cryptography.X509Certificates.X509Certificate2"/>
/// (see <see cref="X509ProvenanceSigner"/>), a hardware module or a key vault, and nothing in the API takes raw key bytes
/// (FR-ENH-403).
/// </summary>
/// <remarks>
/// An implementation must be safe to call from several threads when the same instance is shared. <see cref="Algorithm"/>
/// and <see cref="CertificateChain"/> must not change during the lifetime of the instance.
/// </remarks>
public interface IProvenanceSigner
{
    /// <summary>Gets the signature algorithm; it must match the type and size of the signing certificate's key.</summary>
    ProvenanceSigningAlgorithm Algorithm { get; }

    /// <summary>
    /// Gets the DER-encoded X.509 certificates for the <c>x5chain</c> header: the signing (end-entity) certificate first,
    /// then the intermediate certificates that lead to the trust anchor. The trust anchor itself is normally left out.
    /// </summary>
    IReadOnlyList<ReadOnlyMemory<byte>> CertificateChain { get; }

    /// <summary>
    /// Signs data: hashes it with the hash function of <see cref="Algorithm"/> and signs the digest with the private key.
    /// </summary>
    /// <param name="data">The data to sign (for COSE, the <c>Sig_structure</c>).</param>
    /// <returns>
    /// The signature as COSE expects it: for ES256, ES384 and ES512 the fixed-length concatenation <c>r || s</c> of
    /// IEEE P1363 (64, 96 and 132 bytes), not an ASN.1 DER sequence; for the PS algorithms the RSASSA-PSS signature with a
    /// salt as long as the hash.
    /// </returns>
    byte[] Sign(ReadOnlySpan<byte> data);
}
