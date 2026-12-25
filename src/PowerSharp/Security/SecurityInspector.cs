// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Ppt;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Irm;

namespace PowerSharp.Security;

/// <summary>
/// Inspects the protection of a document without a password and checks a password against the verifier of its container (spec 32 section 4.1,
/// FR-SEC-006, FR-SEC-007, IR-SEC-003, FR-SEC-188, FR-SEC-201; spec 07 FR-DOM-305, FR-DOM-306, FR-DOM-308).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Inspect"/> reads the container and its descriptor and nothing of the encrypted package: encryption kind, cipher, key size, hash, spin
/// count and integrity presence for OOXML (agile and standard), PPT (RC4 CryptoAPI) and ODF packages; whether the properties can be read without the
/// password (FR-SEC-007); rights management (FR-SEC-200, by <see cref="IrmDetector"/>: the <c>DRMContent</c> stream and the DRM transform of the data spaces) with the format family
/// of the protected content (<see cref="SecurityInspection.InnerFormat"/>, FR-SEC-201); and, where the format
/// stores them unencrypted, write protection, signatures and the sensitivity labels. The labels of an OOXML package are listed (FR-SEC-188) from the label metadata part and the
/// <c>MSIP_Label_*</c> custom properties (<see cref="OoxmlLabelScanner"/>): no slide, layout, master or media part is opened, and no password is needed where the package is not
/// encrypted. The labels of a PPT file (the user-defined section of its document summary information stream, FR-SEC-186) and of an ODF package (the <c>meta:user-defined</c> elements of
/// <c>meta.xml</c>, FR-SEC-187) are listed the same way, by <see cref="BinaryLabelMapper"/>, also when the document is encrypted but its property sets or <c>meta.xml</c> are not.
/// It never throws for a scheme it cannot handle: the scheme is
/// described and the rejection is part of the result (FR-SEC-201), so that <c>Inspect</c> reports what a load would refuse.
/// </para>
/// <para>
/// <see cref="CheckPassword(Stream, OperationScope, string?, SecretValue, IEncryptionServices?)"/> opens the verifier that the decryptor of the scheme
/// provides (<see cref="IEncryptionServices"/>) and asks it, once, whether the password is the right one (FR-SEC-006). The verifier decrypts the
/// salted verifier of the descriptor and no package byte, so the cost does not grow with the size of the document (FR-SEC-004). A document that is not
/// password encrypted answers <see langword="false"/>: no password is the right one.
/// </para>
/// <para>
/// The seam to the entry points: the <c>Presentation.Inspect</c> contract of T07.15.04 calls <see cref="Inspect"/> with the stream, the operation scope
/// and the file name, and exposes <see cref="SecurityInspection.IsEncrypted"/>, <see cref="SecurityInspection.IsPasswordProtected"/>,
/// <see cref="SecurityInspection.IsWriteProtected"/>, <see cref="SecurityInspection.HasSignatures"/> and the description of the encryption;
/// <c>PresentationInfo.CheckPassword</c> calls <see cref="CheckPassword(Stream, OperationScope, string?, string, IEncryptionServices?)"/>. When the
/// document is encrypted and the caller gave no password, the entry point raises <see cref="EncryptedDocumentException"/> for what needs one
/// (FR-DOM-308) and the flags of this result are still reported.
/// </para>
/// </remarks>
internal static class SecurityInspector
{
    /// <summary>The name of the stream of an encrypted PPT that holds the property sets ([MS-OFFCRYPTO] 2.3.5.4, FR-SEC-076).</summary>
    internal const string EncryptedSummaryName = "EncryptedSummary";

    private const string EncryptionInfoName = "EncryptionInfo";
    private const string EncryptedPackageName = "EncryptedPackage";
    private const string OfficeDocumentRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string ModifyVerifierName = "modifyVerifier";
    private const string OdfSignaturesName = "META-INF/documentsignatures.xml";
    private const string OdfMetaName = "meta.xml";
    private static readonly string[] s_binarySignatureNames = ["_xmlsignatures", "_signatures"];

    /// <summary>Learns what a document says about its protection without a password and without decrypting it (FR-SEC-006, FR-SEC-007, IR-SEC-003).</summary>
    /// <param name="source">The document, readable and seekable, whose first byte is at position 0. The position is restored; the stream is not disposed.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="fileName">The file name or path, which only selects the member of the PPT family (FR-PKG-409), or <see langword="null"/>.</param>
    /// <param name="services">The decryptors that describe their scheme, or <see langword="null"/> for <see cref="EncryptionServices.BuiltIn"/>.</param>
    /// <returns>What was found; a scheme that cannot be handled is described and its rejection is part of the result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> cannot be read or sought.</exception>
    /// <exception cref="CorruptDocumentException">The container cannot be read (the compound file or the ZIP archive is damaged).</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded while the container is read.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static SecurityInspection Inspect(Stream source, OperationScope scope, string? fileName = null, IEncryptionServices? services = null)
    {
        return Examine(source, scope, fileName, services ?? EncryptionServices.BuiltIn, describe: true);
    }

    /// <summary>
    /// Checks a password against the verifier of the container, through the verifier only (FR-SEC-006): no package byte is decrypted, and no property of
    /// the document is read.
    /// </summary>
    /// <param name="source">The document, readable and seekable, whose first byte is at position 0. The position is restored; the stream is not disposed.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="fileName">The file name or path, which only selects the member of the PPT family (FR-PKG-409), or <see langword="null"/>.</param>
    /// <param name="password">The password, used as UTF-16 code units without normalization (FR-SEC-005). It is not kept and is not changed.</param>
    /// <param name="services">The decryptors that provide the verifier, or <see langword="null"/> for <see cref="EncryptionServices.BuiltIn"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the verifier accepts the password; <see langword="false"/> when it rejects it, and for a document that is not
    /// password encrypted (and for a rights-managed one), which no password opens.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="fileName"/> or <paramref name="services"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> cannot be read or sought.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="password"/> is disposed.</exception>
    /// <exception cref="UnsupportedFormatException">The scheme of the encryption is not supported (PS3207, or PS2336 for ODF).</exception>
    /// <exception cref="CorruptDocumentException">The container or its encryption descriptor is damaged.</exception>
    /// <exception cref="FeatureNotSupportedException">No decryptor provides a verifier for the scheme yet.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static bool CheckPassword(Stream source, OperationScope scope, string? fileName, SecretValue password, IEncryptionServices? services = null)
    {
        RequireSeekable(source);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(password);
        _ = password.AsSpan();
        IEncryptionServices effective = services ?? EncryptionServices.BuiltIn;

        long start = source.Position;
        try
        {
            SecurityInspection inspection = Examine(source, scope, fileName, effective, describe: false);
            EncryptedContainerInfo container = inspection.Container;
            if (!container.IsEncrypted || inspection.IsIrmProtected)
            {
                return false;
            }

            EncryptedContainerDetector.ThrowIfRejected(container, scope.Diagnostics);
            if (container.NeedsOpenPgpKey)
            {
                return false;
            }

            source.Position = 0;
            using IPasswordVerifier verifier = effective.OpenVerifier(container, source, scope) ?? throw NoVerifier(container, scope);
            scope.Cancellation.ThrowIfCancellationRequested();
            return verifier.Verify(password);
        }
        finally
        {
            source.Position = start;
        }
    }

    /// <summary>Checks a password given as a string against the verifier of the container; see <see cref="CheckPassword(Stream, OperationScope, string?, SecretValue, IEncryptionServices?)"/>.</summary>
    /// <param name="source">The document, readable and seekable, whose first byte is at position 0.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="fileName">The file name or path, or <see langword="null"/>.</param>
    /// <param name="password">The password. It is copied into a <see cref="SecretValue"/> that is zeroed before the method returns.</param>
    /// <param name="services">The decryptors that provide the verifier, or <see langword="null"/> for <see cref="EncryptionServices.BuiltIn"/>.</param>
    /// <returns>As the overload with a <see cref="SecretValue"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="fileName"/> or <paramref name="services"/> is <see langword="null"/>.</exception>
    internal static bool CheckPassword(Stream source, OperationScope scope, string? fileName, string password, IEncryptionServices? services = null)
    {
        ArgumentNullException.ThrowIfNull(password);
        using var secret = SecretValue.FromChars(password);
        return CheckPassword(source, scope, fileName, secret, services);
    }

    private static SecurityInspection Examine(Stream source, OperationScope scope, string? fileName, IEncryptionServices services, bool describe)
    {
        RequireSeekable(source);
        ArgumentNullException.ThrowIfNull(scope);

        long start = source.Position;
        try
        {
            source.Position = 0;
            DetectionResult detection = FormatDetector.Detect(source, fileName, scope);
            source.Position = 0;
            scope.Cancellation.ThrowIfCancellationRequested();

            if (detection.Container == ContainerKind.Cfb)
            {
                using var file = CompoundFile.Open(source, scope);
                return ExamineCompoundFile(file, detection.Format, source, scope, fileName, services, describe);
            }

            if (detection.Format is DetectedFormat.Odp or DetectedFormat.Otp)
            {
                return ExamineOdf(source, scope, services, describe, detection.Format);
            }

            return detection.Format switch
            {
                DetectedFormat.Pptx or DetectedFormat.Pptm or DetectedFormat.Ppsx or DetectedFormat.Ppsm or DetectedFormat.Potx or DetectedFormat.Potm
                    => ExamineOoxml(source, scope, describe),
                _ => Unprotected(signatures: null),
            };
        }
        finally
        {
            source.Position = start;
        }
    }

    private static SecurityInspection ExamineCompoundFile(
        CompoundFile file,
        DetectedFormat format,
        Stream source,
        OperationScope scope,
        string? fileName,
        IEncryptionServices services,
        bool describe)
    {
        if (IrmDetector.Detect(file.Root, scope) != IrmEvidence.None)
        {
            return new SecurityInspection(
                EncryptedContainerInfo.NotEncrypted,
                Encryption: null,
                IsDescriptorRead: false,
                PropertiesReadable: false,
                IsIrmProtected: true,
                IsWriteProtected: null,
                HasSignatures: null,
                HasSensitivityLabels: null,
                InnerFormat: InnerFormatOfRightsManaged(file.Root, fileName));
        }

        switch (format)
        {
            case DetectedFormat.EncryptedOoxml:
                return ExamineEncryptedOoxml(file, source, scope, services, describe);

            case DetectedFormat.EncryptedPpt:
                return ExamineEncryptedPpt(file, source, scope, fileName, services, describe);

            case DetectedFormat.Ppt or DetectedFormat.Pps or DetectedFormat.Pot or DetectedFormat.Ppt95:
                return Unprotected(HasBinarySignatures(file.Root), describe ? BinaryLabelMapper.ReadPpt(file, scope) : null);

            default:
                return Unprotected(signatures: null);
        }
    }

    // The family of what a rights-managed compound file protects, from the names of its root entries and the file name only (FR-SEC-201): an OOXML
    // package is stored as the EncryptedPackage stream, and a binary document as the DRMContent stream alone. Nothing of the protected content or of the
    // publishing license is read (FR-SEC-202).
    private static DocumentFormat InnerFormatOfRightsManaged(CfbStorage root, string? fileName)
    {
        return root.GetStream(EncryptedPackageName) is not null ? DocumentFormat.Pptx : PptFormatDetection.FromPath(fileName);
    }

    private static SecurityInspection ExamineEncryptedOoxml(CompoundFile file, Stream source, OperationScope scope, IEncryptionServices services, bool describe)
    {
        CfbStreamEntry? entry = file.Root.GetStream(EncryptionInfoName);
        if (entry is null)
        {
            return Encrypted(
                new EncryptedContainerInfo(
                    EncryptedContainerScheme.Unrecognized,
                    DocumentFormat.Pptx,
                    Version: null,
                    new EncryptionRejection(
                        DiagnosticDescriptors.InvalidEncryptionParametersOrStructure,
                        "The compound file has no EncryptionInfo stream.",
                        EncryptionInfoName,
                        IsStructural: true)),
                null,
                isDescriptorRead: false,
                propertiesReadable: false);
        }

        Span<byte> head = stackalloc byte[EncryptedContainerDetector.EncryptionInfoHeadLength];
        int read;
        using (Stream stream = entry.OpenRead())
        {
            read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        }

        EncryptedContainerInfo container = EncryptedContainerDetector.ClassifyEncryptionInfo(head[..read]);
        if (container.Rejection is not null || !describe)
        {
            return Encrypted(container, null, isDescriptorRead: false, propertiesReadable: false);
        }

        scope.Cancellation.ThrowIfCancellationRequested();
        source.Position = 0;
        if (services.Describe(container, source, scope) is { } described)
        {
            return Encrypted(container, described, isDescriptorRead: true, propertiesReadable: false);
        }

        DescriptionResult result = container.Scheme == EncryptedContainerScheme.Agile
            ? DescribeAgile(entry, scope)
            : EncryptionDescriptorSummary.DescribeStandard(ReadHead(entry, EncryptionDescriptorSummary.MaxStandardHeaderBytes));
        return result.Rejection is { } rejection
            ? Encrypted(container with { Rejection = rejection }, null, isDescriptorRead: false, propertiesReadable: false)
            : Encrypted(container, result.Description, isDescriptorRead: true, propertiesReadable: false);
    }

    private static SecurityInspection ExamineEncryptedPpt(
        CompoundFile file,
        Stream source,
        OperationScope scope,
        string? fileName,
        IEncryptionServices services,
        bool describe)
    {
        // The encrypted PPT announces its scheme in the Current User stream; the session container with the key size is reached through the user-edit
        // chain of chapter 22, which a decryptor of story S32.02 reads. Until one answers, the description is PowerPoint's default and says so.
        var container = new EncryptedContainerInfo(EncryptedContainerScheme.Rc4CryptoApi, PptFormatDetection.FromPath(fileName));
        bool propertiesReadable = file.Root.GetStream(EncryptedSummaryName) is null;
        bool signatures = HasBinarySignatures(file.Root);
        if (!describe)
        {
            return Encrypted(container, null, isDescriptorRead: false, propertiesReadable, signatures);
        }

        // The property sets of an encrypted PPT are plain unless they were moved into the EncryptedSummary stream (FR-SEC-007), and then so are the labels (FR-SEC-186).
        IReadOnlyList<InspectedLabel>? labels = propertiesReadable ? BinaryLabelMapper.ReadPpt(file, scope) : null;
        source.Position = 0;
        EncryptionDescription? described = services.Describe(container, source, scope);
        return described is not null
            ? Encrypted(container, described, isDescriptorRead: true, propertiesReadable, signatures, labels)
            : Encrypted(container, EncryptionDescriptorSummary.DescribeRc4(new EncryptionSettings().Rc4KeyBits), isDescriptorRead: false, propertiesReadable, signatures, labels);
    }

    private static SecurityInspection ExamineOdf(Stream source, OperationScope scope, IEncryptionServices services, bool describe, DetectedFormat detected)
    {
        // A whole-package archive (FR-ODP-348) has no content.xml of its own; it is reported from its one manifest entry and the inner package, which
        // holds the properties and the signatures, is neither decrypted nor read.
        using (var whole = EncryptedPackageReader.TryOpen(source, scope))
        {
            if (whole is not null)
            {
                return ExamineWholePackage(whole, source, scope, services, describe, detected == DetectedFormat.Otp ? DocumentFormat.Otp : DocumentFormat.Odp);
            }
        }

        source.Position = 0;
        using var package = OdfPackage.Open(source, scope);
        OdfManifest manifest = package.GetManifest();
        EncryptedContainerInfo container = EncryptedContainerDetector.ClassifyOdf(manifest, package.Format);
        bool signatures = package.TryGetEntry(OdfSignaturesName, out _);
        if (!container.IsEncrypted)
        {
            IReadOnlyList<InspectedLabel>? plainLabels = describe ? BinaryLabelMapper.ReadOdf(package, scope) : null;
            return new SecurityInspection(
                container,
                Encryption: null,
                IsDescriptorRead: false,
                PropertiesReadable: true,
                IsIrmProtected: false,
                IsWriteProtected: null,
                HasSignatures: signatures,
                HasSensitivityLabels: plainLabels is null ? null : plainLabels.Count > 0,
                Labels: plainLabels);
        }

        bool propertiesReadable = !(manifest.TryGetEntry(OdfMetaName, out ManifestEntry? meta) && meta.Encryption is not null);
        IReadOnlyList<InspectedLabel>? labels = describe && propertiesReadable ? BinaryLabelMapper.ReadOdf(package, scope) : null;
        EncryptionDescription? description = null;
        bool isDescriptorRead = false;
        if (describe)
        {
            source.Position = 0;
            description = services.Describe(container, source, scope);
            isDescriptorRead = description is not null;
            if (description is null && EncryptionDescriptorSummary.FindOdfEncryption(manifest.Entries) is { } data)
            {
                description = EncryptionDescriptorSummary.DescribeOdf(data);
                isDescriptorRead = true;
            }
        }

        return Encrypted(container, description, isDescriptorRead, propertiesReadable, signatures, labels);
    }

    private static SecurityInspection ExamineWholePackage(
        EncryptedPackageReader whole,
        Stream source,
        OperationScope scope,
        IEncryptionServices services,
        bool describe,
        DocumentFormat format)
    {
        EncryptedContainerInfo container = EncryptedContainerDetector.ClassifyOdf(whole.Manifest, format);

        // The properties and the signatures are inside the encrypted package: the first cannot be read and the second cannot be known (FR-SEC-007).
        EncryptionDescription? description = null;
        bool isDescriptorRead = false;
        if (describe)
        {
            source.Position = 0;
            description = services.Describe(container, source, scope);
            isDescriptorRead = description is not null;
            if (description is null && EncryptionDescriptorSummary.FindOdfEncryption(whole.Manifest.Entries) is { } data)
            {
                description = EncryptionDescriptorSummary.DescribeOdf(data);
                isDescriptorRead = true;
            }
        }

        return Encrypted(container, description, isDescriptorRead, propertiesReadable: false);
    }

    private static SecurityInspection ExamineOoxml(Stream source, OperationScope scope, bool describe)
    {
        if (!describe)
        {
            return Unprotected(signatures: null);
        }

        var options = new PackageReadOptions { NormalizeStrictRelationshipTypes = true };
        using var package = OpcPackage.Open(source, options, scope);
        bool signatures = package.Signatures.HasSignatures;
        IReadOnlyList<InspectedLabel> labelList = OoxmlLabelScanner.Read(package, scope, out bool hasLabelPart);
        bool writeProtected = false;
        if (package.Relationships.GetByType(OfficeDocumentRelationshipType).FirstOrDefault()?.ResolvedTarget is { } mainName
            && package.GetPart(mainName) is { } main)
        {
            writeProtected = HasModifyVerifier(main, scope);
        }

        return new SecurityInspection(
            EncryptedContainerInfo.NotEncrypted,
            Encryption: null,
            IsDescriptorRead: false,
            PropertiesReadable: true,
            IsIrmProtected: false,
            IsWriteProtected: writeProtected,
            HasSignatures: signatures,
            HasSensitivityLabels: hasLabelPart || labelList.Count > 0,
            Labels: labelList);
    }

    // A presentation is write protected when p:presentation has a modifyVerifier child (FR-SEC-090). Only the children of the root are looked at; their
    // content is skipped, so the scan reads the part once and builds nothing.
    private static bool HasModifyVerifier(OpcPart main, OperationScope scope)
    {
        using Stream stream = main.OpenRead();
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, main.Name.ToString());
        if (reader.MoveToContent() != XmlNodeType.Element || reader.IsEmptyElement)
        {
            return false;
        }

        int rootDepth = reader.Depth;
        reader.Read();
        while (!reader.EOF && reader.Depth > rootDepth)
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                if (reader.LocalName == ModifyVerifierName)
                {
                    return true;
                }

                reader.Skip();
            }
            else
            {
                reader.Read();
            }
        }

        return false;
    }

    private static DescriptionResult DescribeAgile(CfbStreamEntry entry, OperationScope scope)
    {
        long length = entry.Length;
        long limit = Math.Min(EncryptionDescriptorSummary.MaxAgileDescriptorBytes, scope.Limits.MaxXmlPartBytes);
        if (length > limit)
        {
            return new DescriptionResult(
                null,
                new EncryptionRejection(
                    DiagnosticDescriptors.InvalidEncryptionParametersOrStructure,
                    string.Create(CultureInfo.InvariantCulture, $"The agile EncryptionInfo has {length} bytes, more than the {limit} that are read."),
                    EncryptionInfoName,
                    IsStructural: true));
        }

        byte[] bytes = new byte[(int)length];
        using Stream stream = entry.OpenRead();
        int read = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        return EncryptionDescriptorSummary.DescribeAgile(bytes.AsMemory(0, read), scope);
    }

    private static byte[] ReadHead(CfbStreamEntry entry, int maxBytes)
    {
        byte[] bytes = new byte[(int)Math.Min(entry.Length, maxBytes)];
        using Stream stream = entry.OpenRead();
        int read = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        return bytes[..read];
    }

    private static bool HasBinarySignatures(CfbStorage root)
    {
        foreach (string name in s_binarySignatureNames)
        {
            if (root.GetStorage(name) is not null || root.GetStream(name) is not null)
            {
                return true;
            }
        }

        return false;
    }

    private static SecurityInspection Unprotected(bool? signatures, IReadOnlyList<InspectedLabel>? labels = null)
    {
        return new SecurityInspection(
            EncryptedContainerInfo.NotEncrypted,
            Encryption: null,
            IsDescriptorRead: false,
            PropertiesReadable: true,
            IsIrmProtected: false,
            IsWriteProtected: null,
            HasSignatures: signatures,
            HasSensitivityLabels: labels is null ? null : labels.Count > 0,
            Labels: labels);
    }

    private static SecurityInspection Encrypted(
        EncryptedContainerInfo container,
        EncryptionDescription? description,
        bool isDescriptorRead,
        bool propertiesReadable,
        bool? signatures = null,
        IReadOnlyList<InspectedLabel>? labels = null)
    {
        return new SecurityInspection(
            container,
            description,
            isDescriptorRead,
            propertiesReadable,
            IsIrmProtected: false,
            IsWriteProtected: null,
            HasSignatures: signatures,
            HasSensitivityLabels: labels is null ? null : labels.Count > 0,
            Labels: labels);
    }

    private static void RequireSeekable(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("The source must be readable and seekable.", nameof(source));
        }
    }

    private static FeatureNotSupportedException NoVerifier(EncryptedContainerInfo container, OperationScope scope)
    {
        string message = string.Create(
            CultureInfo.InvariantCulture,
            $"Checking a password of {container.Scheme} encryption is not implemented yet; the verifier of its decryptor is registered in EncryptionServices.BuiltIn.");
        var location = new DiagnosticLocation();
        var diagnostic = new Diagnostic
        {
            Code = FormatErrorCodes.Read,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.Security,
            Message = message,
            Location = location,
        };
        var exception = new FeatureNotSupportedException(FormatErrorCodes.Read, message, location);
        scope.Diagnostics.ReportAndThrow(diagnostic, exception);
        return exception;
    }
}
