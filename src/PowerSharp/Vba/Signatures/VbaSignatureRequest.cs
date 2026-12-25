// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PowerSharp.Vba;

/// <summary>
/// The signature that a save makes for the VBA project (FR-VBA-126), set with <see cref="VbaWriteOptions.Signature"/>. It is written in the agile and the V3 scheme over the project as
/// it is written.
/// </summary>
/// <remarks>
/// The first scheme (<see cref="VbaSignatureScheme.Legacy"/>) is never written: it allows only an MD5 hash of the project. The signature has no time-stamp, so it holds as long as the
/// certificate does.
/// </remarks>
/// <param name="Certificate">
/// The certificate that signs. It needs an accessible RSA or ECDSA private key when the presentation is saved, and may sign code. It stays the caller's to dispose.
/// </param>
public sealed record VbaSignatureRequest(X509Certificate2 Certificate)
{
    private readonly HashAlgorithmName _hash = HashAlgorithmName.SHA256;

    /// <summary>Gets the certificate that signs.</summary>
    public X509Certificate2 Certificate { get; init; } = Certificate ?? throw new ArgumentNullException(nameof(Certificate));

    /// <summary>Gets the hash of the project and of the signature: SHA-256, SHA-384 or SHA-512.</summary>
    /// <exception cref="ArgumentException">The hash is another one.</exception>
    public HashAlgorithmName Hash
    {
        get => _hash;
        init => _hash = value == HashAlgorithmName.SHA256 || value == HashAlgorithmName.SHA384 || value == HashAlgorithmName.SHA512
            ? value
            : throw new ArgumentException("A new signature uses SHA-256, SHA-384 or SHA-512.", nameof(value));
    }
}
