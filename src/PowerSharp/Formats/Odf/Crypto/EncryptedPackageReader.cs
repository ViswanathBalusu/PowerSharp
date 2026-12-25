// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>
/// Reads a package whose whole content is encrypted (FR-ODP-348): a ZIP archive whose manifest lists one <c>encrypted-package</c> entry that holds
/// the inner ODF package, encrypted as any other entry of the format is (<see cref="OdfEntryDecryptor"/>), and decrypts it into an
/// <see cref="OdfPackage"/> that the normal reader takes from there.
/// </summary>
/// <remarks>
/// <para>
/// <b>Layout.</b> The outer archive is an ordinary ODF-style archive: <c>META-INF/manifest.xml</c> lists the entry named
/// <see cref="EntryName"/> with a <c>manifest:encryption-data</c> element, and the entry holds the inner package, which is a complete ODF archive
/// with its own <c>mimetype</c>, manifest and parts. The entry follows the rules of every encrypted entry (FR-ODP-341 to FR-ODP-344, FR-ODP-347):
/// the inner archive is compressed with raw DEFLATE, then encrypted with AES-256 in CBC or GCM mode, the checksum or the authentication tag
/// tells a wrong password from damage, and <c>manifest:size</c> is the size of the inner archive. Which other entries the outer archive has
/// (<c>mimetype</c>, signature files) does not matter: they are not read. The inner package keeps its own entry-level encryption, which the
/// normal reader decrypts with the same password.
/// </para>
/// <para>
/// <b>Use.</b> <see cref="TryOpen"/> looks at the archive and returns <see langword="null"/> when it is not a whole-package archive, so that the
/// caller goes on with <see cref="OdfPackage.Open"/>; otherwise <see cref="Decrypt"/> resolves the password against the checksum or the tag
/// (FR-ODP-343, FR-SEC-004), decrypts the inner archive into a <see cref="PackageSource"/> of the blob store (a temporary file or memory, as the
/// store allows) and opens it.
/// </para>
/// <para>
/// <b>Bounds.</b> The inner archive is the plaintext of one entry, so it is bounded as every entry is: by <c>MaxEntryUncompressedBytes</c>, the
/// compression ratio and the total of the operation (the decompression monitor of the decryptor), and by the memory budget of the store when it
/// is held in memory. Opening it enters one level of <c>MaxEmbeddedPackageDepth</c> (<c>depth</c> of <see cref="TryOpen"/> is the level of the
/// caller; nothing is read when the level is too deep), and an inner archive that is whole-package encrypted itself is refused (PS3208), so a
/// hostile file cannot make the reader decrypt in a loop.
/// </para>
/// </remarks>
internal sealed class EncryptedPackageReader : IDisposable
{
    /// <summary>The name of the entry that holds the inner package: <c>encrypted-package</c>.</summary>
    internal const string EntryName = "encrypted-package";

    private readonly ZipPackageReader _zip;
    private readonly ZipPackageEntry _zipEntry;
    private readonly OperationScope _scope;
    private readonly int _depth;
    private int _disposed;

    private EncryptedPackageReader(ZipPackageReader zip, ZipPackageEntry zipEntry, ManifestEntry entry, ImmutableArray<OdfPgpKeyInfo> encryptedKeys, OperationScope scope, int depth)
    {
        _zip = zip;
        _zipEntry = zipEntry;
        Entry = entry;
        _scope = scope;
        _depth = depth;
        Manifest = new OdfManifest(null, isReconstructed: false, [entry], ImmutableArray<string>.Empty) { EncryptedKeys = encryptedKeys };
    }

    /// <summary>Gets the manifest entry of the inner package: its size and encryption data.</summary>
    internal ManifestEntry Entry { get; }

    /// <summary>
    /// Gets the manifest that the password is judged by: the one entry of the inner package. Other entries of the outer archive are not part of the
    /// encryption, and their data does not decide whether the package can be decrypted.
    /// </summary>
    internal OdfManifest Manifest { get; }

    /// <summary>
    /// Opens an archive and finds out whether it is a whole-package encrypted ODF package: the archive has an entry named
    /// <see cref="EntryName"/>, a manifest that parses and lists it, and the listing has encryption data.
    /// </summary>
    /// <param name="seekableSource">The archive, readable and seekable. The reader does not close it, and nothing else may read it while the reader is in use.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="depth">The nesting depth of the archive: 0 for the document of the operation, more for a package that was found inside another one.</param>
    /// <returns>
    /// The reader, which the caller disposes; <see langword="null"/> when the archive is not a whole-package archive (it has no such entry, no
    /// usable manifest, or the manifest lists the entry without encryption data), in which case nothing was reported but the findings of the
    /// archive layer, and the caller reads the archive as a normal package.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="depth"/> is negative.</exception>
    /// <exception cref="ArgumentException"><paramref name="seekableSource"/> cannot be read or sought.</exception>
    /// <exception cref="CorruptDocumentException">The source is not a readable ZIP archive (PS0610).</exception>
    /// <exception cref="ResourceLimitExceededException">The archive or the manifest exceeds a limit (PS0511).</exception>
    internal static EncryptedPackageReader? TryOpen(Stream seekableSource, OperationScope scope, int depth = 0)
    {
        ArgumentNullException.ThrowIfNull(seekableSource);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentOutOfRangeException.ThrowIfNegative(depth);

        ZipPackageReader zip;
        try
        {
            zip = ZipPackageReader.Open(seekableSource, scope);
        }
        catch (PowerSharpException exception) when (OdfErrors.Tag(exception, DocumentFormat.Odp))
        {
            throw;
        }

        try
        {
            if (!zip.TryGetEntry(EntryName, out ZipPackageEntry? zipEntry))
            {
                zip.Dispose();
                return null;
            }

            OdfManifestParse parse = ManifestReader.Parse(zip, scope);
            if (parse.Status == OdfManifestStatus.Parsed)
            {
                foreach (ManifestEntry entry in parse.Entries)
                {
                    if (string.Equals(entry.FullPath, EntryName, StringComparison.Ordinal) && entry.Encryption is not null)
                    {
                        return new EncryptedPackageReader(zip, zipEntry, entry, parse.EncryptedKeys, scope, depth);
                    }
                }
            }

            zip.Dispose();
            return null;
        }
        catch
        {
            zip.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Decrypts the inner package and opens it. The password comes from the options as for every encrypted document (FR-SEC-003, FR-SEC-004) and
    /// is verified before any byte is decrypted whole: by the checksum of the first 1,024 bytes, or by the tag of AES-GCM.
    /// </summary>
    /// <param name="options">The load options: the password, the provider and the attempt limit.</param>
    /// <param name="store">The blob store that holds the decrypted inner archive, in a temporary file or in memory within its budget.</param>
    /// <param name="blowfishFactory">Creates the transform of a Blowfish entry, or <see langword="null"/> to reject such an entry with PS2336.</param>
    /// <returns>The inner package; dispose it when done. It is also released when the operation scope ends.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The reader is disposed.</exception>
    /// <exception cref="EncryptedDocumentException">No password was given.</exception>
    /// <exception cref="InvalidPasswordException">The password was rejected.</exception>
    /// <exception cref="UnsupportedFormatException">The entry uses an algorithm that is not supported (PS2336), or the inner archive is not an ODP or OTP package.</exception>
    /// <exception cref="CorruptDocumentException">The encryption data or the data is damaged, the inner archive is not a package, or it is a whole-package archive itself (PS3208, PS0610).</exception>
    /// <exception cref="ResourceLimitExceededException">The nesting is too deep, or the inner archive exceeds a limit (PS0511, PS0552).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal OdfDecryptedPackage Decrypt(LoadOptions options, BlobStore store, OdfEntryCipherFactory? blowfishFactory = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(store);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        try
        {
            return DecryptCore(options, store, blowfishFactory);
        }
        catch (PowerSharpException exception) when (OdfErrors.Tag(exception, DocumentFormat.Odp))
        {
            throw;
        }
    }

    /// <summary>Releases the outer archive. The source stream stays open; inner packages that were opened stay valid.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _zip.Dispose();
        }
    }

    private OdfDecryptedPackage DecryptCore(LoadOptions options, BlobStore store, OdfEntryCipherFactory? blowfishFactory)
    {
        var location = new DiagnosticLocation(PartName: EntryName);

        // One level of nesting, entered before a byte of the inner package is read; the level that was entered is the depth of the result.
        using DepthScope level = _scope.Budget.EnterInheritedDepth(LimitIds.MaxEmbeddedPackageDepth, _depth, location);

        byte[]? sessionKey = OdfEncryption.OpenSessionKey(Manifest, DocumentFormat.Odp, options, _scope);
        OdfEntryDecryptor? withSessionKey;
        try
        {
            withSessionKey = sessionKey is null ? null : OdfEntryDecryptor.ForSessionKey(sessionKey, _scope);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(sessionKey);
        }

        using SecretValue? password = withSessionKey is not null
            ? null
            : OdfEncryption.Unlock(
                Manifest,
                DocumentFormat.Odp,
                options,
                _scope,
                OdfEntryDecryptor.CreatePasswordVerifier(Manifest, _ => _zip.OpenEntry(_zipEntry), _scope, blowfishFactory));
        using OdfEntryDecryptor decryptor = withSessionKey ?? new OdfEntryDecryptor(password!, _scope, blowfishFactory);

        PackageSource? source = null;
        Stream? reading = null;
        OdfPackage? inner = null;
        try
        {
            using (Stream plain = decryptor.Open(Entry, _zip.OpenEntry(_zipEntry)))
            {
                source = PackageSource.Open(plain, SourceAccess.CopyToTemp, store, _scope.Cancellation);
            }

            reading = source.OpenRead();
            inner = OdfPackage.Open(reading, _scope);
            if (inner.TryGetEntry(EntryName, out _))
            {
                ThrowNested();
            }

            return _scope.Register(new OdfDecryptedPackage(inner, reading, source, level.Depth, password));
        }
        catch
        {
            inner?.Dispose();
            reading?.Dispose();
            source?.Dispose();
            throw;
        }
    }

    [DoesNotReturn]
    private void ThrowNested()
    {
        var location = new DiagnosticLocation(PartName: EntryName);
        const string Message = "The inner package of an encrypted package is an encrypted package itself, which is not read.";
        var exception = new CorruptDocumentException(DiagnosticDescriptors.InvalidEncryptionParametersOrStructure.Code, Message, location, null);
        _scope.Diagnostics.ReportAndThrow(DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, exception, location);
    }
}

/// <summary>
/// The inner package of a whole-package encrypted archive, decrypted and open (<see cref="EncryptedPackageReader.Decrypt"/>): the package of the
/// normal reader, with the decrypted bytes that it reads from. Disposing it closes the package and releases the bytes, which clears the temporary
/// file or the memory of the store.
/// </summary>
internal sealed class OdfDecryptedPackage : IDisposable
{
    private readonly Stream _reading;
    private readonly PackageSource _source;
    private int _disposed;

    internal OdfDecryptedPackage(OdfPackage package, Stream reading, PackageSource source, int nestingDepth, SecretValue? password)
    {
        Package = package;
        _reading = reading;
        _source = source;
        NestingDepth = nestingDepth;
        Password = password is null ? null : SecretValue.FromChars(password.AsSpan());
    }

    /// <summary>Gets the inner package, which the caller reads as any ODF package.</summary>
    internal OdfPackage Package { get; }

    /// <summary>Gets the password that opened the package: a copy that is cleared when this object is disposed. It is <see langword="null"/> when an OpenPGP key opened it.</summary>
    internal SecretValue? Password { get; }

    /// <summary>Gets the nesting depth of the inner package: one more than that of the outer archive.</summary>
    internal int NestingDepth { get; }

    /// <summary>Gets the size of the decrypted inner archive in bytes.</summary>
    internal long Length => _source.Length;

    /// <summary>Opens a new stream over the decrypted inner archive, from its start (for a caller that keeps or re-reads the archive, such as one that preserves it).</summary>
    /// <returns>A readable, seekable stream; dispose it when done. It stays valid until this object is disposed.</returns>
    /// <exception cref="ObjectDisposedException">The decrypted package is disposed.</exception>
    internal Stream OpenArchive()
    {
        return _source.OpenRead();
    }

    /// <summary>Closes the package and releases the decrypted bytes. Calling it again has no effect.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            Package.Dispose();
            _reading.Dispose();
            _source.Dispose();
            Password?.Dispose();
        }
    }
}
