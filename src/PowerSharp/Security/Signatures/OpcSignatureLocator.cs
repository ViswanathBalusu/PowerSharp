// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>Why a part of the signature structure of a package was not used (FR-SEC-110).</summary>
internal enum SignatureLocationProblemKind
{
    /// <summary>The package has a relationship of the origin type that names no part of the package (external, damaged or dangling).</summary>
    OriginPartMissing,

    /// <summary>The origin part does not have the content type of a signature origin; the signatures that it refers to are not located.</summary>
    OriginContentTypeMismatch,

    /// <summary>A relationship of the origin part of the signature type names no part of the package.</summary>
    SignaturePartMissing,

    /// <summary>A part that the origin refers to as a signature does not have the content type of an XML signature; it is not read.</summary>
    SignatureContentTypeMismatch,

    /// <summary>A signature part is not well-formed XML, has a document type declaration, or has a character that XML forbids; it is not loaded.</summary>
    SignatureNotWellFormed,

    /// <summary>A signature part is well-formed XML whose root is not the <c>Signature</c> element of XML-DSig; it is not loaded.</summary>
    SignatureNotAnXmlSignature,

    /// <summary>A part has the content type of an XML signature but no signature relationship of the origin part refers to it; it is ignored.</summary>
    UnreferencedSignaturePart,
}

/// <summary>A part of the signature structure that the locator did not use, with the reason.</summary>
/// <param name="Kind">The reason.</param>
/// <param name="Part">The part concerned, or <see langword="null"/> when the relationship has no target in the package.</param>
internal sealed record SignatureLocationProblem(SignatureLocationProblemKind Kind, PartName? Part);

/// <summary>
/// One signature part that was found and loaded: the part, the hardened document that holds it and the certificate parts that its relationships
/// name (FR-SEC-110, FR-SEC-111).
/// </summary>
/// <param name="Part">The name of the signature part.</param>
/// <param name="Document">The signature XML. Whitespace is preserved, because the digests of the signature are computed over the canonical form of the text as written.</param>
/// <param name="CertificateParts">The existing certificate parts that the signature part's relationships name, in the order of the relationships.</param>
internal sealed record LocatedSignature(PartName Part, XmlDocument Document, IReadOnlyList<PartName> CertificateParts)
{
    /// <summary>Gets the <c>Signature</c> element, the root of the document.</summary>
    internal XmlElement Element => Document.DocumentElement!;
}

/// <summary>What <see cref="OpcSignatureLocator"/> found in a package.</summary>
/// <param name="OriginPart">The origin part that the signatures were located through, or <see langword="null"/> when the package has none that can be used.</param>
/// <param name="Signatures">The signature parts that were loaded, in the order of the origin part's relationships.</param>
/// <param name="Problems">What was not used and why, in the order it was found; empty for a package without signatures and for a well-formed signed package.</param>
internal sealed record LocatedSignatures(PartName? OriginPart, IReadOnlyList<LocatedSignature> Signatures, IReadOnlyList<SignatureLocationProblem> Problems)
{
    /// <summary>Gets the result for a package without any signature structure.</summary>
    internal static LocatedSignatures None { get; } = new(null, [], []);

    /// <summary>Gets a value indicating whether at least one signature part was loaded.</summary>
    internal bool HasSignatures => Signatures.Count > 0;
}

/// <summary>
/// The limits that bound what the locator reads of the signature parts of a package (FR-SEC-230). The defaults are the ones of
/// <see cref="SecurityLimits"/>.
/// </summary>
internal sealed record SignatureReadLimits
{
    /// <summary>The identifier of <see cref="MaxSignatures"/> in a <see cref="ResourceLimitExceededException"/>.</summary>
    internal const string MaxSignaturesName = "MaxSignaturesPerPackage";

    /// <summary>The identifier of <see cref="MaxPartBytes"/> in a <see cref="ResourceLimitExceededException"/>.</summary>
    internal const string MaxPartBytesName = "MaxSignaturePartBytes";

    /// <summary>The identifier of <see cref="MaxReferences"/> in a <see cref="ResourceLimitExceededException"/>.</summary>
    internal const string MaxReferencesName = "MaxReferencesPerSignature";

    private static readonly SignatureReadLimits s_default = new();

    /// <summary>Gets the defaults of FR-SEC-230.</summary>
    internal static SignatureReadLimits Default => s_default;

    /// <summary>Gets the most signature parts of one package that are loaded (64).</summary>
    internal int MaxSignatures { get; init; } = SecurityLimits.MaxSignaturesPerPackage;

    /// <summary>Gets the most bytes of one signature part that are read (16 MiB).</summary>
    internal long MaxPartBytes { get; init; } = SecurityLimits.MaxSignaturePartBytes;

    /// <summary>Gets the most <c>Reference</c> elements of one signature part (100,000).</summary>
    internal int MaxReferences { get; init; } = SecurityLimits.MaxReferencesPerSignature;
}

/// <summary>
/// Finds the digital signatures of an OPC package and loads their XML with hardened settings (spec 32 section 4.7, FR-SEC-110, FR-SEC-111,
/// ECMA-376-2:2021 clause 12).
/// </summary>
/// <remarks>
/// <para>
/// The structure follows the relationships and the content types, as FR-SEC-110 says: the package relationship of the origin type names the
/// origin part, whose content type must be the origin content type; its relationships of the signature type name the signature parts, whose
/// content type must be the XML-signature content type. The relationship vocabulary and the content types are the ones of
/// <see cref="PackageSignatureInfo"/>, and so is the origin and the list of certificate parts of each signature, which the package layer reads
/// leniently (a signature with a wrong content type is still kept there, as PowerPoint does). A verifier has to be strict, so this class checks the
/// content types and reports every part that it did not use as a <see cref="SignatureLocationProblem"/> instead of ignoring it silently.
/// </para>
/// <para>
/// A signature part is read at most <see cref="SignatureReadLimits.MaxPartBytes"/> bytes (a larger one fails with
/// <see cref="ResourceLimitExceededException"/> before anything is parsed), scanned once without building anything (the root must be the XML-DSig
/// <c>Signature</c> element, and the <c>Reference</c> elements are counted against <see cref="SignatureReadLimits.MaxReferences"/>), and only then
/// loaded into an <see cref="XmlDocument"/>, so that a part that would build millions of nodes never does. Both reads go through
/// <see cref="SafeXml"/>: DTDs are prohibited, there is no resolver, characters are checked and not repaired (a repaired character would change
/// the digests), and the XML limits of the operation apply. The document has <see cref="XmlDocument.PreserveWhitespace"/> set and no resolver, so a
/// later canonicalization sees the text as written and nothing is fetched.
/// </para>
/// <para>
/// The locator does not verify anything: it does not look at references, transforms or algorithms, and it does not reject duplicate
/// <c>Id</c> values (the signature-wrapping defence of FR-SEC-234 is the verifier's job). The documents are meant for
/// <c>System.Security.Cryptography.Xml.SignedXml.LoadXml</c> together with a <see cref="PackagePartResolver"/>.
/// </para>
/// </remarks>
internal static class OpcSignatureLocator
{
    private const string XmlDsigNamespace = "http://www.w3.org/2000/09/xmldsig#";
    private const string SignatureName = "Signature";
    private const string ReferenceName = "Reference";
    private const int CopyBufferBytes = 81_920;
    private const int MaxUnreferencedProblems = 64;

    // Invalid characters are not recovered: a recovered part would not be the part that was signed. No other option differs from the default.
    private static readonly SafeXmlReaderOptions s_readerOptions = new(RecoverInvalidCharacters: false);

    /// <summary>Finds and loads the signatures of a package (FR-SEC-110, FR-SEC-111).</summary>
    /// <param name="package">The package.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="SignatureReadLimits.Default"/>.</param>
    /// <returns>The signatures that were loaded and the problems that were found; <see cref="LocatedSignatures.None"/> when the package has no origin relationship and no signature part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="package"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded: the number of signatures, the size of a signature part, the references of a signature, or an XML limit of the operation.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    /// <exception cref="ObjectDisposedException">The package was disposed or its operation has ended.</exception>
    internal static LocatedSignatures Locate(OpcPackage package, OperationScope scope, SignatureReadLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(scope);
        SignatureReadLimits effective = limits ?? SignatureReadLimits.Default;
        scope.Cancellation.ThrowIfCancellationRequested();

        PackageSignatureInfo structure = package.Signatures;
        var problems = new List<SignatureLocationProblem>();
        var referenced = new HashSet<PartName>();
        var signatures = new List<LocatedSignature>();
        PartName? origin = LocateOrigin(package, structure, problems);
        if (origin is { } originName && package.GetPart(originName) is { } originPart)
        {
            List<PartName> candidates = SignatureCandidates(originPart, package, referenced, problems);
            if (candidates.Count > effective.MaxSignatures)
            {
                ThrowLimit(scope, SignatureReadLimits.MaxSignaturesName, effective.MaxSignatures, candidates.Count, originName);
            }

            foreach (PartName candidate in candidates)
            {
                scope.Cancellation.ThrowIfCancellationRequested();
                if (Load(package, candidate, structure, effective, scope, problems) is { } signature)
                {
                    signatures.Add(signature);
                }
            }
        }
        else
        {
            origin = null;
        }

        ReportUnreferenced(package, referenced, effective, problems);
        return origin is null && problems.Count == 0 ? LocatedSignatures.None : new LocatedSignatures(origin, signatures, problems);
    }

    // The origin part: the first origin relationship that names an existing part, as the package layer reads it, and only when its content type says
    // it is an origin. An origin relationship that names no part is a problem; a package without one is simply not signed.
    private static PartName? LocateOrigin(OpcPackage package, PackageSignatureInfo structure, List<SignatureLocationProblem> problems)
    {
        if (structure.OriginPart is not { } name || package.GetPart(name) is not { } part)
        {
            if (package.Relationships.GetByType(PackageSignatureInfo.OriginRelationshipType).FirstOrDefault() is { } dangling)
            {
                problems.Add(new SignatureLocationProblem(SignatureLocationProblemKind.OriginPartMissing, dangling.TargetMode == TargetMode.Internal ? dangling.ResolvedTarget : null));
            }

            return null;
        }

        if (!IsContentType(part.ContentType, PackageSignatureInfo.OriginContentType))
        {
            problems.Add(new SignatureLocationProblem(SignatureLocationProblemKind.OriginContentTypeMismatch, name));
            return null;
        }

        return name;
    }

    // The signature parts that the origin names, in relationship order and without repeats; a relationship that names no part is a problem. Every
    // target is recorded as referenced, whether or not it is loaded, so that it is not reported again as unreferenced.
    private static List<PartName> SignatureCandidates(OpcPart origin, OpcPackage package, HashSet<PartName> referenced, List<SignatureLocationProblem> problems)
    {
        var candidates = new List<PartName>();
        foreach (Relationship relationship in origin.Relationships.GetByType(PackageSignatureInfo.SignatureRelationshipType))
        {
            if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && package.GetPart(target) is not null)
            {
                if (referenced.Add(target))
                {
                    candidates.Add(target);
                }
            }
            else
            {
                problems.Add(new SignatureLocationProblem(SignatureLocationProblemKind.SignaturePartMissing, relationship.TargetMode == TargetMode.Internal ? relationship.ResolvedTarget : null));
            }
        }

        return candidates;
    }

    private static LocatedSignature? Load(
        OpcPackage package,
        PartName name,
        PackageSignatureInfo structure,
        SignatureReadLimits limits,
        OperationScope scope,
        List<SignatureLocationProblem> problems)
    {
        OpcPart part = package.GetPart(name)!;
        if (!IsContentType(part.ContentType, PackageSignatureInfo.SignatureContentType))
        {
            problems.Add(new SignatureLocationProblem(SignatureLocationProblemKind.SignatureContentTypeMismatch, name));
            return null;
        }

        using MemoryStream bytes = ReadBounded(part, limits.MaxPartBytes, scope);
        string text = MessageText.Sanitize(name.Value);
        SignatureShape shape = Scan(bytes, text, limits, scope, name);
        if (shape != SignatureShape.Valid)
        {
            problems.Add(new SignatureLocationProblem(
                shape == SignatureShape.NotASignature ? SignatureLocationProblemKind.SignatureNotAnXmlSignature : SignatureLocationProblemKind.SignatureNotWellFormed,
                name));
            return null;
        }

        bytes.Position = 0;
        XmlDocument? document = LoadDocument(bytes, text, scope);
        if (document is null)
        {
            problems.Add(new SignatureLocationProblem(SignatureLocationProblemKind.SignatureNotWellFormed, name));
            return null;
        }

        IReadOnlyList<PartName> certificates = [];
        foreach (PackageSignature known in structure.Signatures)
        {
            if (known.Part == name)
            {
                certificates = known.CertificateParts;
                break;
            }
        }

        return new LocatedSignature(name, document, certificates);
    }

    // Reads the part into memory, at most max bytes: the declared size is checked first, and the bytes are counted as they come, so a part whose
    // header lies is still stopped.
    private static MemoryStream ReadBounded(OpcPart part, long max, OperationScope scope)
    {
        if (part.Length is { } declared && declared > max)
        {
            ThrowLimit(scope, SignatureReadLimits.MaxPartBytesName, max, declared, part.Name);
        }

        var buffer = new MemoryStream(part.Length is { } size ? (int)Math.Min(Math.Min(size, max), int.MaxValue) : 0);
        try
        {
            using Stream input = part.OpenRead();
            byte[] chunk = new byte[CopyBufferBytes];
            long total = 0;
            int read;
            while ((read = input.Read(chunk, 0, (int)Math.Min(chunk.Length, max + 1 - total))) > 0)
            {
                total += read;
                if (total > max)
                {
                    ThrowLimit(scope, SignatureReadLimits.MaxPartBytesName, max, total, part.Name);
                }

                buffer.Write(chunk, 0, read);
                scope.Cancellation.ThrowIfCancellationRequested();
            }

            buffer.Position = 0;
            return buffer;
        }
        catch
        {
            buffer.Dispose();
            throw;
        }
    }

    private enum SignatureShape
    {
        Valid,
        NotWellFormed,
        NotASignature,
    }

    // The first pass: nothing is built. The root must be the XML-DSig Signature element, and the Reference elements are counted.
    private static SignatureShape Scan(MemoryStream bytes, string partText, SignatureReadLimits limits, OperationScope scope, PartName name)
    {
        try
        {
            using XmlReader reader = SafeXml.CreateReader(bytes, s_readerOptions, scope, partText);
            if (reader.MoveToContent() != XmlNodeType.Element || !IsDsig(reader, SignatureName))
            {
                return SignatureShape.NotASignature;
            }

            long references = 0;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && IsDsig(reader, ReferenceName) && ++references > limits.MaxReferences)
                {
                    ThrowLimit(scope, SignatureReadLimits.MaxReferencesName, limits.MaxReferences, references, name);
                }
            }

            return SignatureShape.Valid;
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            return SignatureShape.NotWellFormed;
        }
    }

    // The second pass builds the document; the first pass has shown that the part is well-formed and small enough in references.
    internal static XmlDocument? LoadDocument(MemoryStream bytes, string partText, OperationScope scope)
    {
        try
        {
            // PreserveWhitespace: the digests are computed over the text as written, so insignificant whitespace must stay in the tree.
            var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
            using XmlReader reader = SafeXml.CreateReader(bytes, s_readerOptions, scope, partText);
            document.Load(reader);
            return document;
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException or ArgumentException)
        {
            // XmlDocument refuses with ArgumentException what the reader accepts, such as a wrong version in the XML declaration.
            return null;
        }
    }

    private static void ReportUnreferenced(OpcPackage package, HashSet<PartName> referenced, SignatureReadLimits limits, List<SignatureLocationProblem> problems)
    {
        int reported = 0;
        foreach (OpcPart part in package.Parts)
        {
            if (IsContentType(part.ContentType, PackageSignatureInfo.SignatureContentType) && !referenced.Contains(part.Name))
            {
                problems.Add(new SignatureLocationProblem(SignatureLocationProblemKind.UnreferencedSignaturePart, part.Name));
                if (++reported >= Math.Min(MaxUnreferencedProblems, limits.MaxSignatures))
                {
                    return;
                }
            }
        }
    }

    // The expected content types have no parameters, so two content types are the same exactly when the texts are equal up to the case of ASCII
    // letters and the white space around them (FR-PKG-135).
    private static bool IsContentType(string actual, string expected)
    {
        return actual.AsSpan().Trim().Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsDsig(XmlReader reader, string localName)
    {
        return string.Equals(reader.LocalName, localName, StringComparison.Ordinal)
            && string.Equals(reader.NamespaceURI, XmlDsigNamespace, StringComparison.Ordinal);
    }

    [DoesNotReturn]
    private static void ThrowLimit(OperationScope scope, string limitName, long configured, long observed, PartName part)
    {
        scope.Diagnostics.ThrowLimitExceeded(new LimitId(limitName), configured, observed, new DiagnosticLocation(PartName: MessageText.Sanitize(part.Value)));
    }
}
