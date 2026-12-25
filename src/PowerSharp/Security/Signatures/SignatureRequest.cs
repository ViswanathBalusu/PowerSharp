// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PowerSharp.Security;

/// <summary>Which signature algorithm a new signature uses (FR-SEC-141).</summary>
public enum SignatureAlgorithmChoice
{
    /// <summary>
    /// Chosen by the key of the certificate: RSA with PKCS #1 v1.5 padding, or ECDSA. RSA-PSS is never chosen; a certificate whose key is restricted to
    /// it is refused unless <see cref="RsaPss"/> is asked for.
    /// </summary>
    Auto,

    /// <summary>RSA with PKCS #1 v1.5 padding.</summary>
    RsaPkcs1,

    /// <summary>
    /// RSA-PSS. PowerPoint does not accept such a signature: it shows an unknown signer and reports the presentation as modified (measured with
    /// PowerPoint 2019, 16.0 build 20625). PowerSharp verifies it. Use <see cref="Auto"/> for a presentation that PowerPoint users open.
    /// </summary>
    RsaPss,

    /// <summary>ECDSA.</summary>
    Ecdsa,
}

/// <summary>A signature that the next save of the presentation computes over the final bytes of the package (FR-SEC-140).</summary>
/// <param name="Certificate">The certificate that signs; it needs an accessible private key when the presentation is saved. It stays the caller's to dispose.</param>
public sealed record SignatureRequest(X509Certificate2 Certificate)
{
    private readonly HashAlgorithmName _hash = HashAlgorithmName.SHA256;

    /// <summary>Gets the certificate that signs.</summary>
    public X509Certificate2 Certificate { get; init; } = Certificate ?? throw new ArgumentNullException(nameof(Certificate));

    /// <summary>Gets the comment of the signer (<c>SignatureComments</c>).</summary>
    public string? Comments { get; init; }

    /// <summary>Gets the signature algorithm.</summary>
    public SignatureAlgorithmChoice Algorithm { get; init; } = SignatureAlgorithmChoice.Auto;

    /// <summary>Gets the hash: SHA-256, SHA-384 or SHA-512.</summary>
    /// <exception cref="ArgumentException">The hash is another one.</exception>
    public HashAlgorithmName Hash
    {
        get => _hash;
        init => _hash = value == HashAlgorithmName.SHA256 || value == HashAlgorithmName.SHA384 || value == HashAlgorithmName.SHA512
            ? value
            : throw new ArgumentException("A new signature uses SHA-256, SHA-384 or SHA-512.", nameof(value));
    }

    /// <summary>Gets the XAdES baseline level.</summary>
    public XadesLevel Level { get; init; } = XadesLevel.BaselineB;

    /// <summary>Gets the client that obtains time-stamps; needed for <see cref="XadesLevel.BaselineT"/> and above.</summary>
    public ITimestampClient? TimestampClient { get; init; }

    /// <summary>
    /// Gets what obtains the certificates and the revocation status of the signer and of the time-stamping authority; needed for
    /// <see cref="XadesLevel.BaselineLT"/> and above. A save fails when the data does not show that the certificates are not revoked.
    /// </summary>
    public SignatureValidationDataCallback? ValidationData { get; init; }

    /// <summary>Gets the role of the signer (XAdES).</summary>
    public string? SignerRole { get; init; }

    /// <summary>Gets the commitment type (XAdES).</summary>
    public string? CommitmentType { get; init; }
}
