// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.OpenPgp;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>
/// One <c>manifest:encrypted-key</c> of the manifest: the session key of the package, encrypted to the OpenPGP key of one recipient (OASIS ODF 1.4 Part 2, sections 4.8
/// to 4.15; FR-ODP-349).
/// </summary>
/// <remarks>
/// The standard says that <c>manifest:CipherValue</c> holds "raw encrypted data" and names the derivation of such an entry <c>PGP</c>, but not what the data is or how the key of
/// the entry comes from it. Both were measured with LibreOffice 26.8, which opens a package only in this form: the value is an OpenPGP message whose
/// literal data is the session key of 32 octets, and that key is the key of every entry as it is, without a hash or a derivation.
/// </remarks>
/// <param name="KeyId">The decoded <c>manifest:PGPKeyID</c>. It is not used for reading, because the message names its recipient itself.</param>
/// <param name="CipherValue">The decoded <c>manifest:CipherValue</c>; empty when it is missing or damaged.</param>
internal sealed record OdfPgpKeyInfo(ImmutableArray<byte> KeyId, ImmutableArray<byte> CipherValue)
{
    /// <summary>The <c>manifest:key-derivation-name</c> of an entry that is encrypted with the session key.</summary>
    internal const string DerivationName = "PGP";

    /// <summary>The size of the session key: that of an AES-256 key.</summary>
    internal const int SessionKeyBytes = OdfEncryptionData.Aes256KeyLength;

    /// <summary>The largest number of recipients that is read.</summary>
    internal const int MaxKeys = 1024;

    // An RSA key of 16,384 bits gives a message of about 2,200 octets, so this has room.
    private const int MaxValueChars = 16 * 1024;

    /// <summary>Encrypts a session key to recipients.</summary>
    /// <param name="sessionKey">The session key.</param>
    /// <param name="recipients">The recipients.</param>
    /// <param name="now">The time of the save.</param>
    /// <returns>One element for each recipient.</returns>
    /// <exception cref="ArgumentException">The key of a recipient has expired.</exception>
    internal static ImmutableArray<OdfPgpKeyInfo> Create(ReadOnlySpan<byte> sessionKey, IReadOnlyList<OpenPgpRecipient> recipients, DateTimeOffset now)
    {
        ImmutableArray<OdfPgpKeyInfo>.Builder keys = ImmutableArray.CreateBuilder<OdfPgpKeyInfo>(recipients.Count);
        foreach (OpenPgpRecipient recipient in recipients)
        {
            if (recipient.ExpiresAt is { } expiry && expiry <= now)
            {
                throw new ArgumentException("The OpenPGP key " + recipient.KeyId + " of a recipient has expired.", nameof(recipients));
            }

            keys.Add(new OdfPgpKeyInfo([.. recipient.Key.KeyId], [.. OpenPgpSessionKey.Encrypt(sessionKey, recipient.Key)]));
        }

        return keys.MoveToImmutable();
    }

    /// <summary>Opens the session key of a package with the keys of the caller.</summary>
    /// <param name="encryptedKeys">The elements of the manifest.</param>
    /// <param name="keys">The keys of the caller.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The session key, which the caller clears.</returns>
    /// <exception cref="EncryptedDocumentException">The caller gave no key, or none of the keys is a recipient.</exception>
    /// <exception cref="UnsupportedFormatException">The session key is encrypted in a way that is not implemented (PS2336).</exception>
    /// <exception cref="CorruptDocumentException">The session key cannot be opened with the key that it is meant for (PS3208).</exception>
    internal static byte[] Open(ImmutableArray<OdfPgpKeyInfo> encryptedKeys, IReadOnlyList<OpenPgpPrivateKey> keys, OperationScope scope)
    {
        if (keys.Count == 0)
        {
            ThrowLocked("The document is encrypted to OpenPGP keys and no private key was given.", scope);
        }

        OpenPgpStatus worst = OpenPgpStatus.NoKey;
        foreach (OdfPgpKeyInfo info in encryptedKeys)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            OpenPgpStatus status = OpenPgpSessionKey.TryDecrypt(info.CipherValue.AsSpan(), keys, out byte[] secret);
            if (status == OpenPgpStatus.Opened)
            {
                if (secret.Length == SessionKeyBytes)
                {
                    return secret;
                }

                CryptographicOperations.ZeroMemory(secret);
                status = OpenPgpStatus.Damaged;
            }

            // What stands in the way of one recipient does not matter when another element opens; a message for someone else says nothing.
            worst = status > worst ? status : worst;
        }

        var location = new DiagnosticLocation(PartName: OdfFormatDetection.ManifestEntryName);
        if (worst == OpenPgpStatus.Unsupported)
        {
            var exception = new UnsupportedFormatException(
                DiagnosticDescriptors.UnsupportedEncryptionAlgorithm.Code,
                "The session key of the document is encrypted with an OpenPGP packet version or algorithm that is not supported.",
                location);
            scope.Diagnostics.ReportAndThrow(DiagnosticDescriptors.UnsupportedEncryptionAlgorithm, exception, location);
        }

        if (worst == OpenPgpStatus.Damaged)
        {
            var exception = new CorruptDocumentException(
                DiagnosticDescriptors.InvalidEncryptionParametersOrStructure.Code,
                "The session key of the document cannot be decrypted with the given OpenPGP key.",
                location,
                null);
            scope.Diagnostics.ReportAndThrow(DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, exception, location);
        }

        ThrowLocked("The document is encrypted to OpenPGP keys and none of the given private keys is one of them.", scope);
        return [];
    }

    /// <summary>Reads one <c>manifest:encrypted-key</c> and leaves the reader after its end.</summary>
    /// <param name="reader">The reader, on the start of the element.</param>
    /// <returns>What it says.</returns>
    internal static OdfPgpKeyInfo Read(XmlReader reader)
    {
        ImmutableArray<byte> keyId = [];
        ImmutableArray<byte> cipherValue = [];
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return new OdfPgpKeyInfo(keyId, cipherValue);
        }

        int depth = reader.Depth;
        reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != OdfFormatDetection.ManifestNamespace || reader.IsEmptyElement)
            {
                reader.Skip();
                continue;
            }

            switch (reader.LocalName)
            {
                // The wrappers are entered; the key packet of the recipient is not needed and is passed over.
                case "keyinfo" or "PGPData" or "CipherData":
                    reader.Read();
                    break;
                case "PGPKeyID":
                    keyId = ReadBase64(reader);
                    break;
                case "CipherValue":
                    cipherValue = ReadBase64(reader);
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        reader.Read();
        return new OdfPgpKeyInfo(keyId, cipherValue);
    }

    /// <summary>Writes the element.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="prefix">The prefix of the manifest namespace.</param>
    internal void Write(XmlWriter writer, string prefix)
    {
        writer.WriteStartElement(prefix, "encrypted-key", OdfNamespaces.ManifestUri);
        writer.WriteStartElement(prefix, "keyinfo", OdfNamespaces.ManifestUri);
        writer.WriteStartElement(prefix, "PGPData", OdfNamespaces.ManifestUri);
        writer.WriteElementString(prefix, "PGPKeyID", OdfNamespaces.ManifestUri, Convert.ToBase64String(KeyId.AsSpan()));
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteStartElement(prefix, "CipherData", OdfNamespaces.ManifestUri);
        writer.WriteElementString(prefix, "CipherValue", OdfNamespaces.ManifestUri, Convert.ToBase64String(CipherValue.AsSpan()));
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    // Reads the text of an element up to the limit and leaves the reader after the element.
    private static ImmutableArray<byte> ReadBase64(XmlReader reader)
    {
        var text = new StringBuilder();
        int depth = reader.Depth;
        reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && text.Length <= MaxValueChars)
            {
                text.Append(reader.Value);
            }

            reader.Skip();
        }

        reader.Read();
        byte[] buffer = new byte[MaxValueChars];
        return text.Length <= MaxValueChars && Convert.TryFromBase64String(text.ToString(), buffer, out int written) ? ImmutableArray.Create(buffer, 0, written) : [];
    }

    [DoesNotReturn]
    private static void ThrowLocked(string message, OperationScope scope)
    {
        var location = new DiagnosticLocation();
        scope.Diagnostics.ReportAndThrow(
            new Diagnostic
            {
                Code = PasswordResolution.FailureCode,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.Security,
                Message = message,
                Location = location,
            },
            new EncryptedDocumentException(PasswordResolution.FailureCode, message, location));
    }
}
