// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Encryption;

namespace PowerSharp.Security;

/// <summary>
/// Checks one password against the verifier of an encrypted container and nothing else (spec 32 section 4.1, FR-SEC-004, FR-SEC-006): the
/// salt and the encrypted verifier of the container are decrypted with a key derived from the password, and no byte of the encrypted package is read.
/// </summary>
/// <remarks>
/// The decryptors of the stories S32.01 (OOXML), S32.02 (PPT) and S23 (ODF) implement this interface. A loader passes
/// <see cref="Verify"/> to <see cref="PasswordResolution.Unlock"/>; <see cref="SecurityInspector.CheckPassword(Stream, OperationScope, string?, SecretValue, IEncryptionServices?)"/>
/// calls it once. An instance reads the descriptor of the container when it is opened and may hold what it read, so it is disposed after use.
/// </remarks>
internal interface IPasswordVerifier : IDisposable
{
    /// <summary>Checks a password against the verifier of the container.</summary>
    /// <param name="password">The password, used as UTF-16 code units without normalization (FR-SEC-005). It is not kept.</param>
    /// <returns><see langword="true"/> when the verifier accepts the password.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The descriptor of the container is damaged (PS3208).</exception>
    /// <exception cref="ObjectDisposedException">The verifier or <paramref name="password"/> is disposed.</exception>
    bool Verify(SecretValue password);
}

/// <summary>
/// What the decryptors contribute to the inspection of an encrypted container: the full description of the scheme and the verifier of its password
/// (spec 32 section 4.1, FR-SEC-006). It is the narrow seam between <see cref="SecurityInspector"/> and the decryptors of the stories S32.01, S32.02
/// and S23, which implement it when they land; <see cref="EncryptionServices.BuiltIn"/> lists them.
/// </summary>
/// <remarks>
/// Both methods answer <see langword="null"/> for a scheme the implementation does not handle, so that the next one can answer. They are called with a
/// container that <see cref="EncryptedContainerDetector"/> accepted. The source is readable and seekable; an implementation restores its position and
/// does not dispose it.
/// </remarks>
internal interface IEncryptionServices
{
    /// <summary>
    /// Describes the encryption of a container from its descriptor, without a password: the values that a decryptor reads with the full parser of its
    /// scheme. <see cref="SecurityInspector"/> describes the OOXML and ODF schemes itself, from the few values it needs, when no implementation answers.
    /// </summary>
    /// <param name="container">What the detector found.</param>
    /// <param name="source">The document.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The description, or <see langword="null"/> when this implementation does not handle the scheme.</returns>
    EncryptionDescription? Describe(EncryptedContainerInfo container, Stream source, OperationScope scope);

    /// <summary>Opens the verifier of the password of a container.</summary>
    /// <param name="container">What the detector found.</param>
    /// <param name="source">The document.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The verifier, which the caller disposes, or <see langword="null"/> when this implementation does not handle the scheme.</returns>
    IPasswordVerifier? OpenVerifier(EncryptedContainerInfo container, Stream source, OperationScope scope);
}

/// <summary>
/// The decryptors that <see cref="SecurityInspector"/> asks when it describes an encrypted container and checks a password.
/// </summary>
/// <remarks>
/// <see cref="BuiltIn"/> is the one place that lists them: the stories S32.01 (OOXML agile and standard), S32.02 (PPT RC4 CryptoAPI) and S23 (ODF) each
/// add their implementation of <see cref="IEncryptionServices"/> to it when they land. <see cref="OoxmlEncryptionServices"/> (agile and standard encryption
/// of OOXML packages, T32.01.02 and T32.01.03) is the first, <see cref="Rc4.Rc4EncryptionServices"/> (RC4 CryptoAPI PPT, T32.02.03) the second; a password check of a scheme without an entry reports that no verifier exists for it.
/// </remarks>
internal sealed class EncryptionServices : IEncryptionServices
{
    // The implementations of the decryptor stories, in the order they are asked. Add them here.
    private static readonly IEncryptionServices[] s_builtInParts = [new OoxmlEncryptionServices(), new Rc4.Rc4EncryptionServices()];

    private readonly IEncryptionServices[] _parts;

    /// <summary>Initializes a composite that asks <paramref name="parts"/> in order.</summary>
    /// <param name="parts">The implementations; none is <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/> or one of its elements is <see langword="null"/>.</exception>
    internal EncryptionServices(params IEncryptionServices[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        foreach (IEncryptionServices part in parts)
        {
            ArgumentNullException.ThrowIfNull(part, nameof(parts));
        }

        _parts = [.. parts];
    }

    /// <summary>Gets the decryptors of the library.</summary>
    internal static EncryptionServices BuiltIn { get; } = new(s_builtInParts);

    /// <inheritdoc/>
    public EncryptionDescription? Describe(EncryptedContainerInfo container, Stream source, OperationScope scope)
    {
        foreach (IEncryptionServices part in _parts)
        {
            if (part.Describe(container, source, scope) is { } description)
            {
                return description;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public IPasswordVerifier? OpenVerifier(EncryptedContainerInfo container, Stream source, OperationScope scope)
    {
        foreach (IEncryptionServices part in _parts)
        {
            if (part.OpenVerifier(container, source, scope) is { } verifier)
            {
                return verifier;
            }
        }

        return null;
    }
}
