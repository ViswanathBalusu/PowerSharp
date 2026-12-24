// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Rc4;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Encrypts the streams of a presentation that has a password (T22.20.06, FR-PPT-340), with the RC4 CryptoAPI encryptor of chapter 32.
/// </summary>
/// <remarks>
/// <para>
/// The encryption session is the last persist object. The other objects are encrypted in place when the persist directory is written, and the pictures in a copy, so nothing leaves
/// <see cref="PptPresentationWriter"/> in plaintext but what the format demands: the session, the directory, the user edit and the current user, which holds the name of the last author.
/// </para>
/// <para>
/// The salt and the verifier are new for each save, so two encrypted files of one presentation differ. That is the only place where a .ppt file is not deterministic.
/// </para>
/// </remarks>
internal sealed class PptEncryptionStage : IRc4BlockKeys, IDisposable
{
    private readonly PptPersistEncryptor _encryptor;
    private readonly bool _encryptProperties;
    private readonly OperationScope _scope;
    private uint _sessionId;

    private PptEncryptionStage(PptPersistEncryptor encryptor, bool encryptProperties, OperationScope scope)
    {
        _encryptor = encryptor;
        _encryptProperties = encryptProperties;
        _scope = scope;
    }

    /// <inheritdoc />
    public int KeyBits => _encryptor.KeyBits;

    /// <summary>Starts the encryption of a save, which reports PS3201.</summary>
    /// <param name="security">The security settings of the presentation, or <see langword="null"/>.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="random">Gives the salt and the verifier, or <see langword="null"/> for the random numbers of the system.</param>
    /// <returns>The stage; <see langword="null"/> when the presentation has no password.</returns>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stage owns the encryptor.")]
    internal static PptEncryptionStage? Create(SecuritySettings? security, OperationScope scope, IRandomSource? random = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (security?.Password is not { } password)
        {
            return null;
        }

        bool encryptProperties = security.EncryptDocumentProperties;
        var encryptor = PptPersistEncryptor.Create(
            password, security.CurrentSettings ?? new EncryptionSettings(), random ?? RandomSource.System, scope, encryptDocumentProperties: encryptProperties);
        return new PptEncryptionStage(encryptor, encryptProperties, scope);
    }

    /// <summary>Allocates the persist object of the session, after all others.</summary>
    /// <param name="persist">Allocates the identifiers.</param>
    internal void Allocate(PersistWriter persist)
    {
        ArgumentNullException.ThrowIfNull(persist);
        _sessionId = persist.Allocate(PersistObjectKind.EncryptionSession);
    }

    /// <summary>Writes the session, behind all other persist objects.</summary>
    /// <param name="persist">Registers the object.</param>
    /// <param name="writer">The writer of the stream.</param>
    internal void WriteSession(PersistWriter persist, RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(persist);
        _ = persist.BeginObject(_sessionId);
        _encryptor.WriteSession(writer);
    }

    /// <summary>Encrypts the persist objects in place.</summary>
    /// <param name="document">The finished <c>PowerPoint Document</c> stream.</param>
    /// <param name="written">What <see cref="PersistWriter.Complete"/> returned.</param>
    internal void EncryptDocument(Stream document, PersistWriteResult written)
    {
        _encryptor.EncryptPersistObjects(document, written);
    }

    /// <summary>Encrypts the <c>Pictures</c> stream.</summary>
    /// <param name="pictures">The stream, or <see langword="null"/>.</param>
    /// <returns>The encrypted stream; <see langword="null"/> when there is none.</returns>
    internal byte[]? EncryptPictures(IBlobSource? pictures)
    {
        if (pictures is null)
        {
            return null;
        }

        using var copy = new MemoryStream();
        using (Stream source = pictures.OpenRead())
        {
            source.CopyTo(copy);
        }

        _encryptor.EncryptPicturesStream(copy);
        return copy.ToArray();
    }

    /// <summary>Gives the streams of the document properties, encrypted or not as the presentation asks for (FR-SEC-078).</summary>
    /// <param name="properties">The property sets.</param>
    /// <returns>The streams.</returns>
    internal PptSummaryOutput PrepareProperties(PropertySetStreams properties)
    {
        return EncryptedSummaryStream.Prepare(properties, _encryptProperties, this, _scope.Diagnostics);
    }

    /// <inheritdoc />
    public void DeriveKey(uint block, Span<byte> destination)
    {
        _encryptor.DeriveBlockKey(block, destination);
    }

    /// <summary>Clears the keys.</summary>
    public void Dispose()
    {
        _encryptor.Dispose();
    }
}
