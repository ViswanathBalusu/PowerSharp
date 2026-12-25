// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Signatures;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Values;
using PowerSharp.Security;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>
/// Opens the package of a load whatever its encryption is (spec 23 FR-ODP-340 to FR-ODP-346): a package without encryption as it is, the inner package of a
/// whole-package archive, and a package with encrypted entries as a copy with the plain entries, so that the readers never see an encrypted entry.
/// </summary>
/// <remarks>
/// The copy is written to a temporary file of the operation and from there into the blob store, as the inner archive of whole-package encryption is, under the
/// same limits: every entry passes the decompression monitor of the decryptor. Disposing the object removes the copy and the password.
/// </remarks>
internal sealed class OdfPackageDecryption : IDisposable
{
    private readonly List<IDisposable> _owned = [];
    private readonly Func<Stream> _archive;

    private OdfPackageDecryption(OdfPackage package, Func<Stream> archive)
    {
        Package = package;
        IsSigned = OdfSignatureReader.IsSigned(package);
        _archive = archive;
    }

    /// <summary>Gets the package to read. No entry of it is encrypted.</summary>
    internal OdfPackage Package { get; private set; }

    /// <summary>Gets the password that opened the package, or <see langword="null"/> when it was not encrypted or an OpenPGP key opened it. It is cleared with this object.</summary>
    internal SecretValue? Password { get; private set; }

    /// <summary>Gets the description of the encryption, or <see langword="null"/> when there was none.</summary>
    internal EncryptionInfo? Encryption { get; private set; }

    /// <summary>Gets a value indicating whether the package has document signatures.</summary>
    internal bool IsSigned { get; }

    /// <summary>
    /// Keeps the archive that the document signatures sign: the file as it is, also when its entries are encrypted, or the package inside one that was encrypted as a whole.
    /// </summary>
    /// <param name="blobs">The store.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>The archive, or <see langword="null"/> when the package is not signed.</returns>
    internal BlobId? KeepSigned(BlobStore blobs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(blobs);
        if (!IsSigned)
        {
            return null;
        }

        using Stream archive = _archive();
        return blobs.Add(archive, cancellationToken);
    }

    /// <summary>Opens a package and decrypts it when it is encrypted.</summary>
    /// <param name="document">The file; what is opened of it lives as long as the object is used.</param>
    /// <param name="options">The load options: the password, the provider and the attempt limit.</param>
    /// <param name="blobs">The store that holds the decrypted copy.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The open package; dispose it when the load is complete.</returns>
    internal static OdfPackageDecryption Open(DocumentSource document, LoadOptions options, BlobStore blobs, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(scope);
        OdfEntryCipherFactory blowfish = BlowfishCfbDecryptor.CreateFactory(scope);
        OdfPackageDecryption? result = null;
        Stream source = document.OpenRead();
        try
        {
            using (var whole = EncryptedPackageReader.TryOpen(source, scope))
            {
                if (whole is not null)
                {
                    OdfDecryptedPackage inner = OperationTelemetry.Decrypt(DocumentFormat.Odp, () => whole.Decrypt(options, blobs, blowfish));
                    result = new OdfPackageDecryption(inner.Package, inner.OpenArchive) { Password = inner.Password, Encryption = Describe(whole.Manifest) };
                    result._owned.Add(source);
                    result._owned.Add(inner);
                }
            }

            if (result is null)
            {
                source.Position = 0;
                var package = OdfPackage.Open(source, scope);
                result = new OdfPackageDecryption(package, document.OpenRead);
                result._owned.Add(source);
                result._owned.Add(package);
            }

            if (result.Package.GetManifest().IsEncrypted)
            {
                OdfPackageDecryption encrypted = result;
                _ = OperationTelemetry.Decrypt(encrypted.Package.Format, () => encrypted.DecryptEntries(options, blobs, scope, blowfish));
            }

            return result;
        }
        catch
        {
            result?.Dispose();
            source.Dispose();
            throw;
        }
    }

    /// <summary>Closes the package and removes what was decrypted.</summary>
    public void Dispose()
    {
        for (int i = _owned.Count - 1; i >= 0; i--)
        {
            _owned[i].Dispose();
        }

        _owned.Clear();
    }

    // The scheme of the model names the schemes of Office only; a save to one of those formats uses the strong one of them.
    private static EncryptionInfo? Describe(OdfManifest manifest)
    {
        return EncryptionDescriptorSummary.FindOdfEncryption(manifest.Entries) is { } data
            ? (EncryptionDescriptorSummary.DescribeOdf(data) with { Kind = EncryptionKind.Agile }).ToInfo()
            : null;
    }

    private OdfPackage DecryptEntries(LoadOptions options, BlobStore blobs, OperationScope scope, OdfEntryCipherFactory blowfish)
    {
        OdfPackage encrypted = Package;
        OdfManifest manifest = encrypted.GetManifest();
        using OdfEntryDecryptor decryptor = Unlock(encrypted, manifest, options, scope, blowfish);
        Encryption = Describe(manifest);
        using FileStream copy = scope.TemporaryFiles.Create("odf", options.Blobs.TemporaryDirectory);
        // The load has one phase, which is the reading of the presentation; this copy is a silent one.
        using ProgressScope silent = new ProgressReporter(null, scope.TimeProvider).BeginPhase(ProgressPhase.Writing, 1, null, ProgressUnit.Bytes);
        using (var writer = new DeterministicZipWriter(copy, ZipWriteOptions.Default with { CompressionLevel = 1 }, scope, silent))
        {
            WriteBytes(writer, OdfFormatDetection.MimetypeEntryName, EntryCompression.Store, output => output.Write(System.Text.Encoding.ASCII.GetBytes(encrypted.MediaType)));
            var entries = new List<ManifestEntry>();
            foreach (ManifestEntry entry in manifest.Entries)
            {
                if (!entry.IsRoot)
                {
                    entries.Add(entry with { Encryption = null, Size = null });
                }
            }

            WriteBytes(writer, OdfFormatDetection.ManifestEntryName, EntryCompression.Default, output => ManifestWriter.Write(output, OdfVersion.Odf13, encrypted.MediaType, entries));
            foreach (ZipPackageEntry entry in encrypted.Zip.Entries)
            {
                scope.Cancellation.ThrowIfCancellationRequested();
                if (entry.IsFolder || !entry.IsReadable || entry.Name is OdfFormatDetection.MimetypeEntryName or OdfFormatDetection.ManifestEntryName)
                {
                    continue;
                }

                using Stream content = manifest.TryGetEntry(entry.Name, out ManifestEntry? listed) && listed.IsEncrypted
                    ? decryptor.Open(listed, encrypted.Zip.OpenEntry(entry))
                    : encrypted.Zip.OpenEntry(entry);
                using Stream output = writer.CreateEntry(entry.Name);
                content.CopyTo(output);
            }

            writer.Finish();
        }

        copy.Position = 0;
        var held = PackageSource.Open(copy, SourceAccess.CopyToTemp, blobs, scope.Cancellation);
        _owned.Add(held);
        Stream reading = held.OpenRead();
        _owned.Add(reading);
        var plain = OdfPackage.Open(reading, scope);
        _owned.Add(plain);
        Package = plain;
        return plain;
    }

    private OdfEntryDecryptor Unlock(OdfPackage encrypted, OdfManifest manifest, LoadOptions options, OperationScope scope, OdfEntryCipherFactory blowfish)
    {
        if (OdfEncryption.OpenSessionKey(manifest, encrypted.Format, options, scope) is { } sessionKey)
        {
            try
            {
                return OdfEntryDecryptor.ForSessionKey(sessionKey, scope);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(sessionKey);
            }
        }

        SecretValue password = OdfEncryption.Unlock(
            manifest,
            encrypted.Format,
            options,
            scope,
            OdfEntryDecryptor.CreatePasswordVerifier(manifest, entry => OpenRaw(encrypted, scope, entry), scope, blowfish))!;
        _owned.Add(password);
        Password = password;
        return new OdfEntryDecryptor(password, scope, blowfish);
    }

    private static Stream OpenRaw(OdfPackage package, OperationScope scope, ManifestEntry entry)
    {
        if (!package.TryGetEntry(entry.FullPath, out ZipPackageEntry? stored))
        {
            OdfErrors.ThrowMissingPart(scope.Diagnostics, package.Format, entry.FullPath);
        }

        return package.Zip.OpenEntry(stored);
    }

    private static void WriteBytes(DeterministicZipWriter writer, string name, EntryCompression compression, Action<Stream> write)
    {
        using Stream output = writer.CreateEntry(name, compression);
        write(output);
    }
}
