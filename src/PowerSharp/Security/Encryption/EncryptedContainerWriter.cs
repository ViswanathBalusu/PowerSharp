// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// The last step of saving an OOXML presentation: it writes the plaintext package as it is, or, when the presentation has a password, the compound file of an
/// encrypted package (spec 32 section 4.4, FR-SEC-050, FR-SEC-055, FR-SEC-056, FR-SEC-057, FR-SEC-058; [MS-OFFCRYPTO] 2.3.4).
/// </summary>
/// <remarks>
/// <para>
/// The package writer of the format produces the ZIP package as a blob and hands it here with the <see cref="SecuritySettings"/> of the presentation. Without a
/// password (never set, or removed with <see cref="SecuritySettings.RemovePassword"/>) the blob is copied to the output unchanged, so the result is a plain
/// package (FR-SEC-058). With a password the output is a compound file whose root holds <c>\006DataSpaces</c> (<see cref="DataSpacesWriter"/>), the agile
/// <c>EncryptionInfo</c> and the <c>EncryptedPackage</c> (<see cref="AgileEncryptor"/>), written by the deterministic compound-file writer of spec 06 (FR-SEC-050).
/// </para>
/// <para>
/// The six package formats (PPTX, PPTM, PPSX, PPSM, POTX, POTM) differ only inside the package, so they are encrypted the same way and the format does not change
/// a byte of the container (FR-SEC-056); flat OPC XML and the binary formats are not packages and are refused. The settings of agile encryption come from
/// <see cref="SecuritySettings.CurrentSettings"/>: AES-CBC with its hash, key size and spin count. An OOXML package is never RC4-encrypted, so
/// <see cref="EncryptionKind.Rc4CryptoApi"/> is written as agile encryption with the same values; <see cref="EncryptionKind.Standard"/> is written by
/// <see cref="StandardEncryptor"/> (AES-128-ECB with SHA-1, no integrity value; it reports PS3201, FR-SEC-054).
/// </para>
/// <para>
/// The package is read from its blob in segments and encrypted on the fly, twice (once for the HMAC that <c>EncryptionInfo</c> carries, once into the file), so
/// memory stays at a few segments whatever the size of the package (FR-SEC-055). All randomness comes from the <see cref="IRandomSource"/>: the system source by
/// default, the deterministic source in tests, which then makes the output byte-identical across runs (FR-SEC-057). The output is written once from its current
/// position and is not sought.
/// </para>
/// </remarks>
internal static class EncryptedContainerWriter
{
    /// <summary>The name of the stream of the agile descriptor.</summary>
    internal const string EncryptionInfoStreamName = "EncryptionInfo";

    /// <summary>The name of the stream of the encrypted package.</summary>
    internal const string EncryptedPackageStreamName = "EncryptedPackage";

    private const int CopyBufferSize = 64 * 1024;
    private const string PackageLabel = "package";

    /// <summary>Writes a presentation package, encrypted when the security settings have a password.</summary>
    /// <param name="package">The plaintext ZIP package that the package writer produced.</param>
    /// <param name="format">The format: one of the six OOXML package formats.</param>
    /// <param name="security">The security settings of the presentation, or <see langword="null"/> when it has none.</param>
    /// <param name="output">A writable stream; it is written from its current position and not sought or closed.</param>
    /// <param name="scope">The operation scope: limits, diagnostics and cancellation.</param>
    /// <param name="random">The source of the random values, or <see langword="null"/> for the system source.</param>
    /// <exception cref="ArgumentNullException"><paramref name="package"/>, <paramref name="output"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not an OOXML package format.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written.</exception>
    /// <exception cref="ResourceLimitExceededException">The spin count or the size of the encrypted package exceeds a limit (PS0511).</exception>
    /// <exception cref="CorruptDocumentException">The package changed its length while it was written (PS0553).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void Write(IBlobSource package, DocumentFormat format, SecuritySettings? security, Stream output, OperationScope scope, IRandomSource? random = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        RequirePackageFormat(format);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The output stream cannot be written.", nameof(output));
        }

        if (security?.Password is not { } password || security.CurrentSettings is not { } settings)
        {
            CopyPlain(package, output, scope);
            return;
        }

        if (settings.Kind == EncryptionKind.Standard)
        {
            WriteStandard(package, password.AsSpan(), output, scope, random ?? RandomSource.System);
            return;
        }

        WriteAgile(package, AgileEncryptionParameters.FromSettings(settings), password.AsSpan(), output, scope, random ?? RandomSource.System);
    }

    /// <summary>Writes the compound file of a package encrypted with agile encryption (FR-SEC-050 to FR-SEC-053, FR-SEC-055).</summary>
    /// <param name="package">The plaintext package.</param>
    /// <param name="parameters">The algorithms and the spin count.</param>
    /// <param name="password">The password as UTF-16 code units; it is not kept.</param>
    /// <param name="output">A writable stream; it is written from its current position and not sought or closed.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="random">The source of the random values.</param>
    /// <param name="certificates">Certificates whose holders may open the package too (FR-SEC-030), or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">An algorithm is not in the matrix of <see cref="AgileCipherFactory"/> (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The key size does not fit the cipher (PS3208), or the package changed its length (PS0553).</exception>
    /// <exception cref="ResourceLimitExceededException">The spin count or the size of the encrypted package exceeds a limit (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void WriteAgile(
        IBlobSource package,
        AgileEncryptionParameters parameters,
        ReadOnlySpan<char> password,
        Stream output,
        OperationScope scope,
        IRandomSource random,
        IReadOnlyList<X509Certificate2>? certificates = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(random);

        using var encryptor = AgileEncryptor.Create(parameters, password, random, scope);
        foreach (X509Certificate2 certificate in certificates ?? [])
        {
            encryptor.AddCertificateKeyEncryptor(certificate);
        }

        IBlobSource encryptedPackage = encryptor.CreatePackageSource(package, scope);
        AgileDataIntegrity integrity = encryptor.ComputeDataIntegrity(encryptedPackage, scope);
        byte[] encryptionInfo = AgileEncryptor.WriteEncryptionInfo(encryptor.Describe(integrity));

        using var file = CompoundFile.Create(CfbVersion.V3);
        CfbStorage root = file.Root;
        DataSpacesWriter.Write(root);
        root.AddStream(EncryptionInfoStreamName).SetContent(encryptionInfo);
        root.AddStream(EncryptedPackageStreamName).SetContent(encryptedPackage);
        file.Save(output, new CfbWriteOptions(), scope);
    }

    /// <summary>
    /// Writes the compound file of a package encrypted with standard encryption: AES-128 in ECB mode with SHA-1, as <see cref="StandardEncryptor"/> writes it
    /// (FR-SEC-054). It reports <c>PS3201</c>. The data-space streams are the same as for agile encryption (SR-SEC-005).
    /// </summary>
    /// <param name="package">The plaintext package.</param>
    /// <param name="password">The password as UTF-16 code units; it is not kept.</param>
    /// <param name="output">A writable stream; it is written from its current position and not sought or closed.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="random">The source of the random values.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The package changed its length (PS0553).</exception>
    /// <exception cref="ResourceLimitExceededException">The size of the encrypted package exceeds a limit (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void WriteStandard(IBlobSource package, ReadOnlySpan<char> password, Stream output, OperationScope scope, IRandomSource random)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(random);

        using var encryptor = StandardEncryptor.Create(password, random, scope);
        IBlobSource encryptedPackage = encryptor.CreatePackageSource(package, scope);
        byte[] encryptionInfo = encryptor.WriteEncryptionInfo();

        using var file = CompoundFile.Create(CfbVersion.V3);
        CfbStorage root = file.Root;
        DataSpacesWriter.Write(root);
        root.AddStream(EncryptionInfoStreamName).SetContent(encryptionInfo);
        root.AddStream(EncryptedPackageStreamName).SetContent(encryptedPackage);
        file.Save(output, new CfbWriteOptions(), scope);
    }

    /// <summary>Checks that a format is one of the six OOXML package formats (FR-SEC-056).</summary>
    /// <param name="format">The format.</param>
    /// <exception cref="ArgumentOutOfRangeException">The format is not one of them.</exception>
    internal static void RequirePackageFormat(DocumentFormat format)
    {
        if (!PptxVariants.TryGetByFormat(format, out _))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "The format is not an OOXML package format (PPTX, PPTM, PPSX, PPSM, POTX or POTM).");
        }
    }

    // The package as it is: the plain output after RemovePassword or without a password (FR-SEC-058).
    private static void CopyPlain(IBlobSource package, Stream output, OperationScope scope)
    {
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);
        long remaining = package.Length;
        byte[] buffer = new byte[(int)Math.Min(CopyBufferSize, Math.Max(remaining, 1))];
        using Stream input = package.OpenRead();
        while (remaining > 0)
        {
            checkpoint.Check();
            int read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
            if (read == 0)
            {
                scope.Diagnostics.ThrowSourceModified(PackageLabel);
            }

            output.Write(buffer, 0, read);
            remaining -= read;
        }

        if (input.Read(buffer, 0, 1) != 0)
        {
            scope.Diagnostics.ThrowSourceModified(PackageLabel);
        }

        output.Flush();
    }
}
