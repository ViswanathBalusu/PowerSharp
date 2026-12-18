// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Opc;

/// <summary>How the content of a part of an inspected package is stored (FR-PKG-460).</summary>
public enum PackageCompressionMethod
{
    /// <summary>Stored as it is: a ZIP entry of method 0, a stream of a compound file, or a part of a flat OPC document.</summary>
    None = 0,

    /// <summary>Compressed with Deflate (ZIP method 8, RFC 1951).</summary>
    Deflate = 1,

    /// <summary>Compressed with Deflate64 (ZIP method 9).</summary>
    Deflate64 = 2,

    /// <summary>
    /// A method that PowerSharp cannot read (it is listed only for ZIP archives that are not OPC packages), or an interleaved part whose
    /// pieces do not all use one method.
    /// </summary>
    Other = 3,
}

/// <summary>
/// One part of an inspected package: its name, content type and sizes. The content of the part was not read to find any of it (FR-PKG-460,
/// FR-PKG-461).
/// </summary>
/// <param name="Name">
/// The canonical part name (<c>/ppt/slides/slide1.xml</c>) of an OPC package; the item name of a ZIP archive that is not an OPC package; the
/// path of a stream of a compound file (<c>/PowerPoint Document</c>, <c>/ObjectPool/Stream</c>), exactly as the file spells it.
/// </param>
/// <param name="ContentType">The content type the package declares for the part (or that was inferred for it), or <see langword="null"/> for containers that have none.</param>
/// <param name="CompressedSize">
/// The size of the stored bytes: the compressed size of a ZIP entry (the sum over the pieces of an interleaved part), and the size of the
/// content for everything that is not compressed.
/// </param>
/// <param name="UncompressedSize">The size of the content, as the container declares it (the central directory, the directory entry of the stream, or the decoded size of a flat OPC part).</param>
/// <param name="Method">How the content is stored.</param>
public sealed record PackagePartInfo(
    string Name,
    string? ContentType,
    long CompressedSize,
    long UncompressedSize,
    PackageCompressionMethod Method);

/// <summary>An external relationship of an inspected package: a link to a resource outside it (FR-PKG-460).</summary>
/// <param name="SourcePart">The name of the part that owns the relationship, or <see langword="null"/> for a package relationship.</param>
/// <param name="Id">The identifier of the relationship.</param>
/// <param name="Type">The relationship type, as written.</param>
/// <param name="TargetUri">The target, as written. It is never opened or resolved.</param>
public sealed record PackageExternalRelationship(string? SourcePart, string Id, string Type, string TargetUri);

/// <summary>
/// What <see cref="PackageInspector"/> found out about a package without loading the document model (spec 06 section 4.20, FR-PKG-460):
/// the format, the conformance class, the parts, the external relationships, the signature structure, the Zip64 and recovery flags and the
/// diagnostics that the inspection reported. The record is the source of the <c>package</c> object of <c>DeckView</c> (FR-PKG-500).
/// </summary>
/// <remarks>
/// The record is immutable. Which members are meaningful depends on the container: <see cref="OpcFormat"/> and <see cref="Conformance"/> are
/// <see langword="null"/> when the input is not an OPC package, <see cref="Parts"/> is empty for an input that is not an archive, a compound
/// file or a flat OPC document, and <see cref="UsesZip64"/> and <see cref="WasRecovered"/> are <see langword="false"/> for anything but a ZIP
/// archive.
/// </remarks>
public sealed record PackageInfo
{
    /// <summary>Gets the format of the input (spec 06 section 6.12).</summary>
    public required DetectedFormat Format { get; init; }

    /// <summary>Gets the container of the input: a ZIP archive, a compound file, an XML document (flat OPC), or another kind of input.</summary>
    public required ContainerKind Container { get; init; }

    /// <summary>Gets how sure the classification is.</summary>
    public DetectionConfidence Confidence { get; init; }

    /// <summary>Gets a value indicating whether the content is encrypted, so that it cannot be read without a password (an encrypted OOXML package or PPT).</summary>
    public bool IsEncrypted { get; init; }

    /// <summary>Gets the kind of OPC package (<see cref="PackageFormat.Zip"/> or <see cref="PackageFormat.FlatOpc"/>), or <see langword="null"/> when the input is not an OPC package.</summary>
    public PackageFormat? OpcFormat { get; init; }

    /// <summary>
    /// Gets the conformance class, or <see langword="null"/> when the input is not an OPC package. It is decided by the type of the main
    /// document relationship alone, because inspection reads no part content (FR-PKG-461): Strict for the Strict spelling of the
    /// officeDocument type, Transitional otherwise (<see cref="Namespaces.ConformanceDetector.DetectFromRelationships(RelationshipCollection)"/>).
    /// </summary>
    public ConformanceClass? Conformance { get; init; }

    /// <summary>Gets the content type of the main part of an OPC package, when the package has one that its package relationships name.</summary>
    public string? MainPartContentType { get; init; }

    /// <summary>
    /// Gets the parts, in package order (the order of the central directory, the directory tree of a compound file, the document order of a
    /// flat OPC document). Relationships parts are not among them, as they are not in <see cref="OpcPackage.Parts"/>.
    /// </summary>
    public IReadOnlyList<PackagePartInfo> Parts { get; init; } = [];

    /// <summary>Gets the total of the uncompressed sizes of <see cref="Parts"/> (the <c>package.uncompressedBytes</c> of <c>DeckView</c>).</summary>
    public long UncompressedBytes
    {
        get
        {
            long total = 0;
            foreach (PackagePartInfo part in Parts)
            {
                total = part.UncompressedSize > long.MaxValue - total ? long.MaxValue : total + part.UncompressedSize;
            }

            return total;
        }
    }

    /// <summary>Gets the relationships with an external target, package relationships first and then those of the parts in package order.</summary>
    public IReadOnlyList<PackageExternalRelationship> ExternalRelationships { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the package has a digital signature: a package relationship to an existing signature origin part whose
    /// own relationships lead to at least one existing signature part (ECMA-376-2:2021 clause 12). The signature parts are not read.
    /// </summary>
    public bool HasSignatures { get; init; }

    /// <summary>Gets a value indicating whether the archive uses Zip64 structures or values (FR-PKG-002, FR-PKG-003).</summary>
    public bool UsesZip64 { get; init; }

    /// <summary>Gets a value indicating whether the entry list was rebuilt from the local file headers because the central directory was damaged (FR-PKG-082).</summary>
    public bool WasRecovered { get; init; }

    /// <summary>Gets the diagnostics that the inspection reported, in the order they were reported.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; init; } = [];

    /// <summary>
    /// Writes the information as JSON with the source-generated contract that the <c>inspect</c> command of the CLI and the agent tools use
    /// (FR-PKG-460): camelCase names, enumerations as their member names, no insignificant white space, and the same text for the same
    /// information. Reading it back is not supported.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, PackageInfoJsonContext.Default.PackageInfo);
    }
}
