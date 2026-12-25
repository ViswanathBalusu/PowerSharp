// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Ppt;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security;

/// <summary>
/// Recognizes encrypted containers without a password and routes them to the decryptor that handles their scheme (spec 32 section 4.1,
/// FR-SEC-001, FR-SEC-002, FR-SEC-011): encrypted OOXML packages (a compound file with <c>EncryptionInfo</c> and <c>EncryptedPackage</c>),
/// encrypted PPT files (the encrypted header token of the <c>Current User</c> stream, chapter 22) and encrypted ODF packages
/// (<c>manifest:encryption-data</c> in the manifest, chapter 23), including a whole-package archive whose manifest lists only the
/// <c>encrypted-package</c> entry (FR-ODP-348).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Classify(Stream, OperationScope, string?)"/> never rejects a scheme: it describes what it found in an
/// <see cref="EncryptedContainerInfo"/> whose <see cref="EncryptedContainerInfo.Rejection"/> is set when the scheme cannot be handled, so
/// that <c>Inspect</c> can report it. <see cref="Detect(Stream, OperationScope, string?)"/> is the same and throws the rejection, which is what a
/// load does. The pure classifiers (<see cref="ClassifyEncryptionInfo"/>, <see cref="ClassifyCryptSession"/>, <see cref="ClassifyOdf"/>) take
/// the facts that a reader has already read, so that the readers of the formats do not read a container twice.
/// </para>
/// <para>
/// The rules for an OOXML package follow FR-SEC-002 and [MS-OFFCRYPTO] 2.3.4: version 4.4 with the reserved value 0x40 is agile; versions
/// 2.2, 3.2 and 4.2 with <c>fCryptoAPI</c> (0x04) and <c>fAES</c> (0x20) are standard; 3.3 and 4.3 are extensible and rejected with PS3207, as
/// are standard headers with <c>fCryptoAPI</c> but without <c>fAES</c> (RC4 standard encryption, which FR-SEC-040 does not define for presentations)
/// and versions that the specification does not define. A header too short to hold the version and the flags, an agile version
/// whose reserved value is not 0x40, and a standard version without <c>fCryptoAPI</c> are damaged and are rejected with PS3208. Nothing
/// beyond the first 8 bytes of <c>EncryptionInfo</c> is read here; the descriptor itself belongs to the reader of story S32.01.
/// </para>
/// <para>
/// A PPT is encrypted when the <c>Current User</c> header token says so (<see cref="DetectedFormat.EncryptedPpt"/>); it is routed as
/// <see cref="EncryptedContainerScheme.Rc4CryptoApi"/>. PowerPoint writes no other binary scheme, and the session container that holds the
/// version is found through the user-edit chain of chapter 22, so it is checked by <see cref="ClassifyCryptSession"/> when the PPT reader
/// reaches it (FR-SEC-011, FR-SEC-070).
/// </para>
/// <para>
/// An ODF package is encrypted when any manifest entry has encryption data. A whole-package archive is found first
/// (<see cref="EncryptedPackageReader.TryOpen"/>) and is classified from its one manifest entry; the inner package is never decrypted here. OpenPGP recipients (<c>manifest:encrypted-key</c>) are supported; a <c>manifest:keyinfo</c> in the encryption data of an entry is rejected with
/// PS2336, the code of chapter 23 for unsupported ODF encryption (FR-ODP-349); the algorithms of the entries are judged by the ODF decryptor.
/// </para>
/// </remarks>
internal static class EncryptedContainerDetector
{
    /// <summary>The number of bytes at the start of <c>EncryptionInfo</c> that select the scheme: two 16-bit versions and 32 bits of flags.</summary>
    internal const int EncryptionInfoHeadLength = 8;

    /// <summary>The <c>fCryptoAPI</c> flag of the standard <c>EncryptionHeader</c> ([MS-OFFCRYPTO] 2.3.4.5).</summary>
    internal const uint CryptoApiFlag = 0x04;

    /// <summary>The <c>fAES</c> flag of the standard <c>EncryptionHeader</c> ([MS-OFFCRYPTO] 2.3.4.5).</summary>
    internal const uint AesFlag = 0x20;

    /// <summary>The value that agile encryption stores in the 32 bits after its version ([MS-OFFCRYPTO] 2.3.4.10).</summary>
    internal const uint AgileReservedValue = 0x40;

    private const string EncryptionInfoName = "EncryptionInfo";

    /// <summary>Recognizes the encryption of a container and throws when the scheme cannot be handled.</summary>
    /// <param name="source">The document, readable and seekable, whose first byte is at position 0. The position is restored; the stream is not disposed.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="fileName">The file name or path, which only selects the member of the PPT family (FR-PKG-409), or <see langword="null"/>.</param>
    /// <returns>What was found; <see cref="EncryptedContainerInfo.IsSupported"/> is <see langword="true"/> when the container is encrypted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> cannot be read or sought.</exception>
    /// <exception cref="UnsupportedFormatException">The scheme is not supported: PS3207 for OOXML, PS2336 for ODF.</exception>
    /// <exception cref="CorruptDocumentException">The encryption header is damaged (PS3208), or the container cannot be read.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static EncryptedContainerInfo Detect(Stream source, OperationScope scope, string? fileName = null)
    {
        EncryptedContainerInfo info = Classify(source, scope, fileName);
        ThrowIfRejected(info, scope.Diagnostics);
        return info;
    }

    /// <summary>Recognizes the encryption of a container and describes it, without rejecting a scheme that cannot be handled.</summary>
    /// <param name="source">The document, readable and seekable, whose first byte is at position 0. The position is restored; the stream is not disposed.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="fileName">The file name or path, which only selects the member of the PPT family (FR-PKG-409), or <see langword="null"/>.</param>
    /// <returns>What was found, with <see cref="EncryptedContainerInfo.Rejection"/> set when the scheme cannot be handled.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> cannot be read or sought.</exception>
    /// <exception cref="CorruptDocumentException">The container cannot be read (the compound file or the ZIP archive is damaged).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static EncryptedContainerInfo Classify(Stream source, OperationScope scope, string? fileName = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("The source must be readable and seekable.", nameof(source));
        }

        long start = source.Position;
        try
        {
            source.Position = 0;
            DetectionResult detection = FormatDetector.Detect(source, fileName, scope);
            source.Position = 0;
            return detection.Format switch
            {
                DetectedFormat.EncryptedOoxml => ClassifyOoxmlContainer(source, scope),
                DetectedFormat.EncryptedPpt => new EncryptedContainerInfo(EncryptedContainerScheme.Rc4CryptoApi, PptFormatDetection.FromPath(fileName)),
                DetectedFormat.Odp or DetectedFormat.Otp => ClassifyOdfPackage(source, scope, detection.Format),
                _ => EncryptedContainerInfo.NotEncrypted,
            };
        }
        finally
        {
            source.Position = start;
        }
    }

    /// <summary>
    /// Classifies the first bytes of the <c>EncryptionInfo</c> stream of an encrypted OOXML package (FR-SEC-002).
    /// </summary>
    /// <param name="head">The first bytes of the stream: <c>vMajor</c>, <c>vMinor</c> (16 bits each) and the 32-bit flags or reserved value, little-endian; more bytes are ignored.</param>
    /// <returns>
    /// <see cref="EncryptedContainerScheme.Agile"/> or <see cref="EncryptedContainerScheme.Standard"/>, or a scheme with a
    /// <see cref="EncryptedContainerInfo.Rejection"/> (PS3207 for extensible, RC4 standard and unknown versions, PS3208 for a damaged header).
    /// </returns>
    internal static EncryptedContainerInfo ClassifyEncryptionInfo(ReadOnlySpan<byte> head)
    {
        if (head.Length < EncryptionInfoHeadLength)
        {
            return Rejected(
                EncryptedContainerScheme.Unrecognized,
                DiagnosticDescriptors.InvalidEncryptionParametersOrStructure,
                string.Create(CultureInfo.InvariantCulture, $"The EncryptionInfo stream has {head.Length} bytes, fewer than the {EncryptionInfoHeadLength} that hold its version and flags."),
                EncryptionInfoName,
                isStructural: true,
                format: DocumentFormat.Pptx,
                version: null);
        }

        var version = new EncryptionVersion(
            BinaryPrimitives.ReadUInt16LittleEndian(head),
            BinaryPrimitives.ReadUInt16LittleEndian(head[sizeof(ushort)..]),
            BinaryPrimitives.ReadUInt32LittleEndian(head[(2 * sizeof(ushort))..]));
        const DocumentFormat PackageFormat = DocumentFormat.Pptx;

        switch (version.Major, version.Minor)
        {
            case (4, 4):
                return version.Flags == AgileReservedValue
                    ? new EncryptedContainerInfo(EncryptedContainerScheme.Agile, PackageFormat, version)
                    : Rejected(
                        EncryptedContainerScheme.Unrecognized,
                        DiagnosticDescriptors.InvalidEncryptionParametersOrStructure,
                        string.Create(CultureInfo.InvariantCulture, $"The agile EncryptionInfo has the reserved value 0x{version.Flags:X}, not 0x40."),
                        EncryptionInfoName,
                        isStructural: true,
                        PackageFormat,
                        version);

            case (2 or 3 or 4, 2):
                if ((version.Flags & CryptoApiFlag) == 0)
                {
                    return Rejected(
                        EncryptedContainerScheme.Unrecognized,
                        DiagnosticDescriptors.InvalidEncryptionParametersOrStructure,
                        string.Create(CultureInfo.InvariantCulture, $"The standard EncryptionInfo {version.Major}.{version.Minor} does not have the fCryptoAPI flag."),
                        EncryptionInfoName,
                        isStructural: true,
                        PackageFormat,
                        version);
                }

                return (version.Flags & AesFlag) != 0
                    ? new EncryptedContainerInfo(EncryptedContainerScheme.Standard, PackageFormat, version)
                    : Rejected(
                        EncryptedContainerScheme.Unrecognized,
                        DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm,
                        string.Create(CultureInfo.InvariantCulture, $"The standard EncryptionInfo {version.Major}.{version.Minor} uses RC4 (the fAES flag is not set); only AES is supported."),
                        EncryptionInfoName,
                        isStructural: false,
                        PackageFormat,
                        version);

            case (3 or 4, 3):
                return Rejected(
                    EncryptedContainerScheme.Extensible,
                    DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm,
                    string.Create(CultureInfo.InvariantCulture, $"The EncryptionInfo version {version.Major}.{version.Minor} is extensible encryption, which is not supported."),
                    EncryptionInfoName,
                    isStructural: false,
                    PackageFormat,
                    version);

            default:
                return Rejected(
                    EncryptedContainerScheme.Unrecognized,
                    DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm,
                    string.Create(CultureInfo.InvariantCulture, $"The EncryptionInfo version {version.Major}.{version.Minor} is not an encryption scheme that [MS-OFFCRYPTO] defines for Office packages."),
                    EncryptionInfoName,
                    isStructural: false,
                    PackageFormat,
                    version);
        }
    }

    /// <summary>
    /// Classifies the version information at the start of the <c>CryptSession10Container</c> of an encrypted PPT (FR-SEC-011, FR-SEC-070):
    /// only RC4 with CryptoAPI is a scheme that PowerPoint uses for presentations.
    /// </summary>
    /// <param name="major">The <c>vMajor</c> of <c>EncryptionVersionInfo</c>.</param>
    /// <param name="minor">The <c>vMinor</c> of <c>EncryptionVersionInfo</c>.</param>
    /// <param name="flags">The <c>Flags</c> of the <c>EncryptionHeader</c>.</param>
    /// <param name="format">The member of the PPT family to report.</param>
    /// <returns>
    /// <see cref="EncryptedContainerScheme.Rc4CryptoApi"/> for version 2.2, 3.2 or 4.2 with <c>fCryptoAPI</c> set and <c>fAES</c> clear; otherwise a
    /// scheme with a PS3207 rejection: <see cref="EncryptedContainerScheme.BinaryRc4"/> for version 1.1 (RC4 without CryptoAPI),
    /// <see cref="EncryptedContainerScheme.XorObfuscation"/> for a major version of 0 and
    /// <see cref="EncryptedContainerScheme.Unrecognized"/> for anything else, including AES flags and the OOXML versions.
    /// </returns>
    internal static EncryptedContainerInfo ClassifyCryptSession(ushort major, ushort minor, uint flags, DocumentFormat format = DocumentFormat.Ppt)
    {
        var version = new EncryptionVersion(major, minor, flags);
        if (major is 2 or 3 or 4 && minor == 2 && (flags & CryptoApiFlag) != 0 && (flags & AesFlag) == 0)
        {
            return new EncryptedContainerInfo(EncryptedContainerScheme.Rc4CryptoApi, format, version);
        }

        const string PartName = "PowerPoint Document";
        if (major == 1 && minor == 1)
        {
            return Rejected(
                EncryptedContainerScheme.BinaryRc4,
                DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm,
                "The presentation uses binary RC4 encryption without CryptoAPI, which PowerPoint does not use for presentations and which is not supported.",
                PartName,
                isStructural: false,
                format,
                version);
        }

        if (major == 0)
        {
            return Rejected(
                EncryptedContainerScheme.XorObfuscation,
                DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm,
                "The presentation uses XOR obfuscation, which PowerPoint does not use for presentations and which is not supported.",
                PartName,
                isStructural: false,
                format,
                version);
        }

        return Rejected(
            EncryptedContainerScheme.Unrecognized,
            DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm,
            string.Create(CultureInfo.InvariantCulture, $"The encryption session {version} is not RC4 CryptoAPI encryption ([MS-OFFCRYPTO] 2.3.5), the only scheme supported for binary presentations."),
            PartName,
            isStructural: false,
            format,
            version);
    }

    /// <summary>Classifies the encryption of an ODF package from its manifest (FR-ODP-340, FR-ODP-349).</summary>
    /// <param name="manifest">The manifest of the package.</param>
    /// <param name="format">The format of the package: <see cref="DocumentFormat.Odp"/> or <see cref="DocumentFormat.Otp"/>.</param>
    /// <returns>
    /// <see cref="EncryptedContainerScheme.None"/> when no entry is encrypted; <see cref="EncryptedContainerScheme.Odf"/> when some are; the same
    /// with a PS2336 rejection when an encrypted entry has a <c>manifest:keyinfo</c> of its own.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="manifest"/> is <see langword="null"/>.</exception>
    internal static EncryptedContainerInfo ClassifyOdf(OdfManifest manifest, DocumentFormat format)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (!manifest.IsEncrypted)
        {
            return EncryptedContainerInfo.NotEncrypted;
        }

        bool needsKey = false;
        foreach (ManifestEntry entry in manifest.Entries)
        {
            needsKey |= entry.Encryption?.KeyDerivation == OdfKeyDerivation.OpenPgp;
            if (entry.Encryption is { HasKeyInfo: true })
            {
                return Rejected(
                    EncryptedContainerScheme.Odf,
                    DiagnosticDescriptors.UnsupportedEncryptionAlgorithm,
                    "An entry of the package has a key of its own (manifest:keyinfo in its encryption data), which is not supported.",
                    OdfFormatDetection.ManifestEntryName,
                    isStructural: false,
                    format,
                    version: null);
            }
        }

        return new EncryptedContainerInfo(EncryptedContainerScheme.Odf, format) { NeedsOpenPgpKey = needsKey };
    }

    /// <summary>Throws the rejection of an <see cref="EncryptedContainerInfo"/>, after reporting its diagnostic (FR-DIA-112).</summary>
    /// <param name="info">What a classifier found.</param>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The scheme is not supported (PS3207, or PS2336 for ODF).</exception>
    /// <exception cref="CorruptDocumentException">The encryption header is damaged (PS3208).</exception>
    internal static void ThrowIfRejected(EncryptedContainerInfo info, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(reporter);
        EncryptionRejection? rejection = info.Rejection;
        if (rejection is null)
        {
            return;
        }

        var location = new DiagnosticLocation(PartName: rejection.PartName);
        PowerSharpException exception = rejection.IsStructural
            ? new CorruptDocumentException(rejection.Descriptor.Code, rejection.Message, location, null)
            : new UnsupportedFormatException(rejection.Descriptor.Code, rejection.Message, location);
        reporter.ReportAndThrow(rejection.Descriptor, exception, location);
    }

    private static EncryptedContainerInfo ClassifyOoxmlContainer(Stream source, OperationScope scope)
    {
        using var file = CompoundFile.Open(source, scope);
        CfbStreamEntry? entry = file.Root.GetStream(EncryptionInfoName);
        if (entry is null)
        {
            return Rejected(
                EncryptedContainerScheme.Unrecognized,
                DiagnosticDescriptors.InvalidEncryptionParametersOrStructure,
                "The compound file has no EncryptionInfo stream.",
                EncryptionInfoName,
                isStructural: true,
                DocumentFormat.Pptx,
                version: null);
        }

        Span<byte> head = stackalloc byte[EncryptionInfoHeadLength];
        using Stream stream = entry.OpenRead();
        int read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        return ClassifyEncryptionInfo(head[..read]);
    }

    // A whole-package archive (FR-ODP-348) is looked for first: its outer archive has no content.xml, so the normal reader would take it for a damaged
    // package. Only the outer archive and its manifest are read; the inner package is not decrypted.
    private static EncryptedContainerInfo ClassifyOdfPackage(Stream source, OperationScope scope, DetectedFormat detected)
    {
        using (var whole = EncryptedPackageReader.TryOpen(source, scope))
        {
            if (whole is not null)
            {
                return ClassifyOdf(whole.Manifest, detected == DetectedFormat.Otp ? DocumentFormat.Otp : DocumentFormat.Odp);
            }
        }

        source.Position = 0;
        using var package = OdfPackage.Open(source, scope);
        return ClassifyOdf(package.GetManifest(), package.Format);
    }

    private static EncryptedContainerInfo Rejected(
        EncryptedContainerScheme scheme,
        DiagnosticDescriptor descriptor,
        string message,
        string? partName,
        bool isStructural,
        DocumentFormat? format,
        EncryptionVersion? version)
    {
        return new EncryptedContainerInfo(scheme, format, version, new EncryptionRejection(descriptor, message, partName, isStructural));
    }
}
