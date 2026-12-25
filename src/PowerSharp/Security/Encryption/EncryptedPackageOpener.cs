// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Irm;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// The first step of the load of an encrypted OOXML package (FR-PPTX-008, spec 32 sections 4.2 and 4.3): it unlocks the compound file with the password of the
/// <see cref="LoadOptions"/> and writes the plain package to the blob store, where the reader of the format opens it as it opens any other package.
/// </summary>
/// <remarks>
/// The password is verified before a byte of <c>EncryptedPackage</c> is decrypted (FR-SEC-004), and the blob exists only after the integrity check of agile encryption
/// passed (FR-SEC-029), so that no reader sees unverified content. The key of the package is cleared when the call ends.
/// </remarks>
internal static class EncryptedPackageOpener
{
    private const string EncryptionInfoName = "EncryptionInfo";
    private const string EncryptedPackageName = "EncryptedPackage";

    private static ReadOnlySpan<byte> CompoundFileSignature => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>Tells whether a stream starts with the signature of a compound file, which no ZIP package and no XML document does.</summary>
    /// <param name="source">The readable and seekable stream; its position is restored.</param>
    /// <returns><see langword="true"/> for a compound file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    internal static bool IsCompoundFile(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        long start = source.Position;
        Span<byte> head = stackalloc byte[8];
        int read = source.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        source.Position = start;
        return head[..read].StartsWith(CompoundFileSignature);
    }

    /// <summary>Decrypts an encrypted OOXML package.</summary>
    /// <param name="source">The compound file, readable and seekable; it is not closed.</param>
    /// <param name="options">The options of the load, which give the password.</param>
    /// <param name="format">The format that a password request and the exceptions name.</param>
    /// <param name="blobs">The store that receives the plain package.</param>
    /// <param name="scope">The operation of the load.</param>
    /// <returns>The plain package, which the caller disposes, or <see langword="null"/> when the compound file is not an encrypted OOXML package.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="EncryptedDocumentException">No password was given (FR-SEC-003).</exception>
    /// <exception cref="InvalidPasswordException">Every password was rejected (FR-SEC-004).</exception>
    /// <exception cref="UnsupportedFormatException">The encryption is not supported (PS3207), or the document is rights managed.</exception>
    /// <exception cref="CorruptDocumentException">The container is damaged (PS3208), or the integrity check failed (PS3202).</exception>
    internal static DecryptedPackage? TryDecrypt(Stream source, LoadOptions options, DocumentFormat format, BlobStore blobs, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(scope);
        IrmDetector.ThrowIfRightsManaged(source, scope);
        EncryptedContainerInfo container = EncryptedContainerDetector.Detect(source, scope);
        if (container.Scheme is not (EncryptedContainerScheme.Agile or EncryptedContainerScheme.Standard))
        {
            return null;
        }

        return OperationTelemetry.Decrypt(format, () => Decrypt(source, options, format, blobs, scope));
    }

    private static DecryptedPackage Decrypt(Stream source, LoadOptions options, DocumentFormat format, BlobStore blobs, OperationScope scope)
    {
        source.Position = 0;
        using var file = CompoundFile.Open(source, scope);
        byte[] descriptor = ReadDescriptor(file, scope);
        EncryptionInfoReadResult read = EncryptionInfoReader.Read(descriptor, scope);
        using Stream encrypted = RequireStream(file, EncryptedPackageName, scope).OpenRead();
        return read.Agile is { } agile
            ? DecryptAgile(encrypted, agile, descriptor, options, format, blobs, scope)
            : DecryptStandard(encrypted, read.Standard!, descriptor, options, format, blobs, scope);
    }

    private static DecryptedPackage DecryptAgile(
        Stream encrypted, AgileEncryptionInfo info, byte[] descriptor, LoadOptions options, DocumentFormat format, BlobStore blobs, OperationScope scope)
    {
        using var verifier = new AgilePasswordVerifier(info, scope);
        SecretValue password = PasswordResolution.Unlock(options, format, scope, verifier.Verify);
        try
        {
            using var integrity = DataIntegrityVerifier.Create(info, verifier.PackageKey, scope);
            BlobId package = EncryptedPackageReader.DecryptAgile(encrypted, info, verifier.PackageKey, blobs, scope, progress: null, integrity);
            return new DecryptedPackage(package, Describe(EncryptionDescriptorSummary.DescribeAgile(descriptor, scope)), password);
        }
        catch
        {
            password.Dispose();
            throw;
        }
    }

    private static DecryptedPackage DecryptStandard(
        Stream encrypted, StandardEncryptionInfo info, byte[] descriptor, LoadOptions options, DocumentFormat format, BlobStore blobs, OperationScope scope)
    {
        using var verifier = new StandardPasswordVerifier(info, scope);
        SecretValue password = PasswordResolution.Unlock(options, format, scope, verifier.Verify);
        try
        {
            BlobId package = EncryptedPackageReader.DecryptStandard(encrypted, info, verifier.PackageKey, blobs, scope);
            return new DecryptedPackage(package, Describe(EncryptionDescriptorSummary.DescribeStandard(descriptor)), password);
        }
        catch
        {
            password.Dispose();
            throw;
        }
    }

    // The descriptor was read once already, so its description has no rejection.
    private static EncryptionInfo Describe(DescriptionResult result)
    {
        return result.Description!.ToInfo()!;
    }

    private static byte[] ReadDescriptor(CompoundFile file, OperationScope scope)
    {
        CfbStreamEntry entry = RequireStream(file, EncryptionInfoName, scope);

        // One byte more than the limit is read, so that the reader rejects a stream that is too large without the stream being read to its end.
        byte[] bytes = new byte[(int)Math.Min(entry.Length, EncryptionInfoReader.MaxEncryptionInfoBytes + 1L)];
        using Stream stream = entry.OpenRead();
        int read = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        return read == bytes.Length ? bytes : bytes[..read];
    }

    private static CfbStreamEntry RequireStream(CompoundFile file, string name, OperationScope scope)
    {
        return file.Root.GetStream(name)
            ?? throw AgileKeyDerivation.Fail(
                scope,
                DiagnosticDescriptors.InvalidEncryptionParametersOrStructure,
                FormattableString.Invariant($"The compound file has no {name} stream."),
                structural: true);
    }
}

/// <summary>What <see cref="EncryptedPackageOpener"/> found in an encrypted container. Disposing it clears the password; the blob stays in its store.</summary>
/// <param name="Package">The identifier of the plain package in the blob store.</param>
/// <param name="Encryption">The encryption of the container.</param>
/// <param name="Password">The accepted password.</param>
internal sealed record DecryptedPackage(BlobId Package, EncryptionInfo Encryption, SecretValue Password) : IDisposable
{
    /// <inheritdoc/>
    public void Dispose()
    {
        Password.Dispose();
    }
}
