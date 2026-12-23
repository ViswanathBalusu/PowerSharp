// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp.Import.Pdf.Security;

/// <summary>How an encrypted document was opened.</summary>
internal enum PdfAccess : byte
{
    /// <summary>With the user password, which may be empty: the permissions apply.</summary>
    User = 0,

    /// <summary>With the owner password: everything is permitted.</summary>
    Owner,
}

/// <summary>What the encryption dictionary of an opened document says.</summary>
/// <param name="Version">The <c>/V</c> entry.</param>
/// <param name="Revision">The <c>/R</c> entry.</param>
/// <param name="KeyBits">The length of the file key.</param>
/// <param name="Permissions">The <c>/P</c> entry, a set of bits (ISO 32000-2 table 22).</param>
/// <param name="Access">Which password opened the document.</param>
/// <param name="Method">The method of the streams.</param>
/// <remarks>It owns the decryptor of the object store: disposing it clears the file key, and the store cannot decrypt after that.</remarks>
internal sealed record PdfSecurity(int Version, int Revision, int KeyBits, int Permissions, PdfAccess Access, PdfCryptMethod Method) : IDisposable
{
    /// <summary>Gets the decryptor that the object store uses.</summary>
    public ObjectDecryptor? Decryptor { get; init; }

    /// <summary>Clears the file key.</summary>
    public void Dispose()
    {
        Decryptor?.Dispose();
    }
}

/// <summary>
/// Opens encrypted documents (ISO 32000-2 section 7.6.4, spec 31 FR-IMP-080, FR-IMP-081, FR-IMP-085, FR-IMP-086): reads the encryption dictionary,
/// authenticates the password and gives the object store the <see cref="ObjectDecryptor"/>.
/// </summary>
/// <remarks>
/// The empty user password is tried first, then the password of the caller as the user password and as the owner password. When the empty one opens the file,
/// the password of the caller is still tried as the owner password, because that lifts the permissions. No other password is tried. No message carries a
/// password or anything derived from one (FR-IMP-089).
/// </remarks>
internal static class SecurityHandlerFactory
{
    private const string Damaged = "The encryption dictionary is damaged.";
    private const int MinKeyLength = 5;
    private const int MaxKeyLength = 16;

    /// <summary>Opens the encryption of a document, if it has one, and gives the store its decryptor (<see cref="PdfObjectStore.SetDecryptor"/>).</summary>
    /// <param name="store">The objects of the document.</param>
    /// <param name="encrypt">The <c>/Encrypt</c> entry of the trailer.</param>
    /// <param name="id">The <c>/ID</c> entry of the trailer.</param>
    /// <param name="password">The password of the caller, or <see langword="null"/>.</param>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <returns>The encryption, which the caller disposes after the import, or <see langword="null"/> when the document has none.</returns>
    /// <exception cref="EncryptedDocumentException">The document needs a password and none was given.</exception>
    /// <exception cref="InvalidPasswordException">The password is neither the user nor the owner password.</exception>
    /// <exception cref="FeatureNotSupportedException">The security handler or its version is not supported, or its dictionary is damaged (PS3117).</exception>
    public static PdfSecurity? Open(PdfObjectStore store, PdfObject? encrypt, PdfArray? id, SecretValue? password, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(reporter);
        if (encrypt is null || encrypt.IsNull)
        {
            return null;
        }

        try
        {
            return OpenEncrypted(store, encrypt, id, password, reporter);
        }
        catch (Exception exception) when (exception is PlatformNotSupportedException or CryptographicException)
        {
            // Browsers have no AES, and a platform that is restricted to approved algorithms may have no MD5.
            Unsupported(reporter, "The platform does not have the cryptography that the document needs.");
            return null;
        }
    }

    private static PdfSecurity OpenEncrypted(PdfObjectStore store, PdfObject encrypt, PdfArray? id, SecretValue? password, DiagnosticsReporter reporter)
    {
        PdfObject resolved = store.Resolve(encrypt);
        if (resolved.AsDictionary() is not { } dictionary)
        {
            Unsupported(reporter, "The encryption dictionary is missing.");
            return null!;
        }

        PdfObject handler = store.Resolve(dictionary.Get("Filter"u8));
        if (handler.AsName() is not { } name || !name.Equals("Standard"u8))
        {
            Unsupported(reporter, "The security handler '" + FilterNames.Display(handler) + "' is not supported.");
        }

        long version = Integer(store, dictionary, "V"u8, 0);
        long revision = Integer(store, dictionary, "R"u8, 0);
        bool known = (version, revision) is (1 or 2, 2 or 3) or (4, 4) or (5, 6);
        if (!known)
        {
            Unsupported(reporter, "The version of the standard security handler is not supported.");
        }

        var filters = CryptFilterSet.Read(dictionary, version, store.Resolve);
        bool usesFileKey = filters.Streams == PdfCryptMethod.AesV3 || filters.Strings == PdfCryptMethod.AesV3 || filters.EmbeddedFiles == PdfCryptMethod.AesV3;
        if (!filters.IsSupported || (version == 4 && usesFileKey))
        {
            Unsupported(reporter, "A crypt filter of the document is not supported.");
        }

        // /P is a set of 32 bits; the same bits read as an unsigned number mean the same.
        int permissions = unchecked((int)Integer(store, dictionary, "P"u8, 0));
        bool encryptMetadata = version < 4 || (store.Resolve(dictionary.Get("EncryptMetadata"u8)).AsBoolean() ?? true);
        int keyLength = MinKeyLength;
        if (version is 4 or 5)
        {
            keyLength = version == 4 ? MaxKeyLength : Aes256KeyDerivation.KeyLength;
        }
        else if (version == 2 && revision == 3)
        {
            // Table 20: 40 to 128 bits in steps of 8. Revision 2 always has 40 (Algorithm 2 step h).
            long bits = Integer(store, dictionary, "Length"u8, MinKeyLength * 8);
            if (bits is < MinKeyLength * 8 or > MaxKeyLength * 8 || bits % 8 != 0)
            {
                Unsupported(reporter, Damaged);
            }

            keyLength = (int)(bits / 8);
        }

        ReadOnlyMemory<byte> owner = Bytes(store, dictionary, "O"u8);
        ReadOnlyMemory<byte> user = Bytes(store, dictionary, "U"u8);
        byte[]? fileKey;
        PdfAccess access;
        if (version == 5)
        {
            ReadOnlyMemory<byte> ownerKey = Bytes(store, dictionary, "OE"u8);
            ReadOnlyMemory<byte> userKey = Bytes(store, dictionary, "UE"u8);
            ReadOnlyMemory<byte> perms = Bytes(store, dictionary, "Perms"u8);
            if (owner.Length < Aes256KeyDerivation.EntryLength || user.Length < Aes256KeyDerivation.EntryLength
                || ownerKey.Length < Aes256KeyDerivation.KeyLength || userKey.Length < Aes256KeyDerivation.KeyLength)
            {
                Unsupported(reporter, Damaged);
            }

            var encryption = new Aes256Encryption(
                owner[..Aes256KeyDerivation.EntryLength],
                user[..Aes256KeyDerivation.EntryLength],
                ownerKey[..Aes256KeyDerivation.KeyLength],
                userKey[..Aes256KeyDerivation.KeyLength]);
            fileKey = Authenticate(
                password,
                Aes256KeyDerivation.EncodePassword,
                bytes => Aes256KeyDerivation.TryUserPassword(bytes, encryption),
                bytes => Aes256KeyDerivation.TryOwnerPassword(bytes, encryption),
                out access);
            if (fileKey is not null)
            {
                permissions = CheckPermissions(store.Guard.Aggregator, perms.Span, fileKey, permissions);
            }
        }
        else
        {
            if (owner.Length < LegacyKeyDerivation.EntryLength || user.Length < LegacyKeyDerivation.EntryLength)
            {
                Unsupported(reporter, Damaged);
            }

            var encryption = new LegacyEncryption(
                (int)revision, keyLength, owner[..LegacyKeyDerivation.EntryLength], user[..LegacyKeyDerivation.EntryLength], permissions, FileId(store, id), encryptMetadata);
            fileKey = Authenticate(
                password,
                LegacyKeyDerivation.EncodePassword,
                bytes => LegacyKeyDerivation.TryUserPassword(bytes, encryption),
                bytes => LegacyKeyDerivation.TryOwnerPassword(bytes, encryption),
                out access);
        }

        if (fileKey is null)
        {
            RefusePassword(reporter, given: password is { Length: > 0 });
        }

        var decryptor = new ObjectDecryptor(fileKey, filters, encryptMetadata, store.Guard, store.Resolve);
        store.SetDecryptor(decryptor, encrypt as PdfReference);
        return new PdfSecurity((int)version, (int)revision, keyLength * 8, permissions, access, filters.Streams) { Decryptor = decryptor };
    }

    private static byte[]? Authenticate(
        SecretValue? password,
        Func<ReadOnlySpan<char>, byte[]?> encode,
        Func<byte[], byte[]?> asUser,
        Func<byte[], byte[]?> asOwner,
        out PdfAccess access)
    {
        access = PdfAccess.User;
        byte[]? withoutPassword = asUser([]);
        byte[]? encoded = password is null || password.AsSpan().IsEmpty ? null : encode(password.AsSpan());
        if (encoded is null)
        {
            return withoutPassword;
        }

        try
        {
            if (withoutPassword is null && asUser(encoded) is { } userKey)
            {
                return userKey;
            }

            if (asOwner(encoded) is { } ownerKey)
            {
                if (withoutPassword is not null)
                {
                    CryptographicOperations.ZeroMemory(withoutPassword);
                }

                access = PdfAccess.Owner;
                return ownerKey;
            }

            return withoutPassword;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encoded);
        }
    }

    // Algorithm 13: /Perms holds the permissions under the file key. When /P says something else it was changed, and only what both permit counts.
    private static int CheckPermissions(ImportDiagnosticAggregator? diagnostics, ReadOnlySpan<byte> perms, ReadOnlySpan<byte> fileKey, int permissions)
    {
        if (perms.Length >= Aes256KeyDerivation.PermsLength
            && Aes256KeyDerivation.TryReadPermissions(fileKey, perms[..Aes256KeyDerivation.PermsLength], out int stored))
        {
            if (stored == permissions)
            {
                return permissions;
            }

            permissions &= stored;
        }

        diagnostics?.Report(DiagnosticDescriptors.PdfDecodeError);
        return permissions;
    }

    private static ReadOnlyMemory<byte> FileId(PdfObjectStore store, PdfArray? id)
    {
        return store.Resolve(id?[0]).AsString()?.Memory ?? default;
    }

    private static ReadOnlyMemory<byte> Bytes(PdfObjectStore store, PdfDictionary dictionary, ReadOnlySpan<byte> key)
    {
        return store.Resolve(dictionary.Get(key)).AsString()?.Memory ?? default;
    }

    private static long Integer(PdfObjectStore store, PdfDictionary dictionary, ReadOnlySpan<byte> key, long fallback)
    {
        PdfObject value = store.Resolve(dictionary.Get(key));
        return value.AsInteger() ?? (value.AsNumber() is { } number ? (long)number : fallback);
    }

    [DoesNotReturn]
    private static void Unsupported(DiagnosticsReporter reporter, string reason)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.PdfSecurityUnsupported;
        reporter.ReportAndThrow(
            descriptor,
            new FeatureNotSupportedException(descriptor.Code, descriptor.MessageTemplate.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty) + " " + reason));
    }

    [DoesNotReturn]
    private static void RefusePassword(DiagnosticsReporter reporter, bool given)
    {
        string message = given ? "The password of the PDF document was not accepted." : "The PDF document is encrypted and no password was given.";
        var diagnostic = new Diagnostic
        {
            Code = PasswordResolution.FailureCode,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.Security,
            Message = message,
        };
        reporter.ReportAndThrow(
            diagnostic,
            given ? new InvalidPasswordException(PasswordResolution.FailureCode, message) : new EncryptedDocumentException(PasswordResolution.FailureCode, message));
    }
}
