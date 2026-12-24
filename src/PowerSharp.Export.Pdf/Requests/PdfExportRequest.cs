// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Export.Requests;

namespace PowerSharp.Export.Pdf.Requests;

/// <summary>
/// The member <c>pdf</c> of an export request (spec 27 section 12.2, FR-PDF-482): everything that <see cref="PdfExportOptions"/> can do except callbacks. Its schema is published
/// as <c>pdf-export-request</c>.
/// </summary>
/// <remarks>A member that is <see langword="null"/> or missing keeps the default of the options.</remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PdfExportRequest
{
    /// <summary>The name of the published schema.</summary>
    internal const string SchemaName = "pdf-export-request";

    /// <summary>Gets the version and the profiles, such as <c>pdf-1.7</c>, <c>pdfa-2b</c> or <c>pdfa-2a+pdfua-1</c>.</summary>
    public string? Compliance { get; init; }

    /// <summary>Gets a value indicating whether each step of the animations of a slide has a page.</summary>
    public bool? PagePerBuildStep { get; init; }

    /// <summary>Gets how fonts are written.</summary>
    public PdfFontsRequest? Fonts { get; init; }

    /// <summary>Gets how pictures are written.</summary>
    public PdfImagesRequest? Images { get; init; }

    /// <summary>Gets how the file is compressed.</summary>
    public PdfCompressionRequest? Compression { get; init; }

    /// <summary>Gets the outline, the links and how a reader opens the file.</summary>
    public PdfNavigationRequest? Navigation { get; init; }

    /// <summary>Gets the properties of the document. What is missing comes from the presentation.</summary>
    public PdfMetadataRequest? Metadata { get; init; }

    /// <summary>Gets the tags for assistive technology.</summary>
    public PdfAccessibilityRequest? Accessibility { get; init; }

    /// <summary>Gets the files in the file.</summary>
    public PdfAttachmentsRequest? Attachments { get; init; }

    /// <summary>Gets the encryption, or <see langword="null"/> for none.</summary>
    public PdfEncryptionRequest? Encryption { get; init; }

    /// <summary>Gets the digital signature, or <see langword="null"/> for none.</summary>
    public PdfSignatureRequest? Signature { get; init; }
}

/// <summary>The member <c>pdf.fonts</c>; see <see cref="PdfFontOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PdfFontsRequest
{
    /// <summary>Gets whether a font is written whole or with the used characters.</summary>
    public PdfFontEmbedding? Embedding { get; init; }

    /// <summary>Gets a value indicating whether common fonts are written for text in ASCII too.</summary>
    public bool? EmbedCommonFontsForAscii { get; init; }

    /// <summary>Gets more families that count as common, at most 64 of at most 64 characters.</summary>
    public IReadOnlyList<string>? AdditionalCommonFamilies { get; init; }

    /// <summary>Gets what happens to text in a font that may not be embedded.</summary>
    public RestrictedFontHandling? Restricted { get; init; }

    /// <summary>Gets how a bold or italic style that a font lacks is made.</summary>
    public SyntheticStyleRendering? SyntheticStyles { get; init; }

    /// <summary>Gets a value indicating whether glyphs keep their colors.</summary>
    public bool? ColorGlyphs { get; init; }
}

/// <summary>The member <c>pdf.images</c>; see <see cref="PdfImageOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PdfImagesRequest
{
    /// <summary>Gets the quality of JPEG images, from 1 to 100.</summary>
    public int? JpegQuality { get; init; }

    /// <summary>Gets the resolution above which pictures are reduced, from 36 to 2400 dots per inch. An explicit <c>null</c> in the JSON means no reduction.</summary>
    public float? SufficientResolution { get; init; }

    /// <summary>Gets how pictures are compressed.</summary>
    public PdfImageCompression? Compression { get; init; }

    /// <summary>Gets a value indicating whether JPEG images are kept as they are.</summary>
    public bool? PassThroughJpeg { get; init; }

    /// <summary>Gets the color that is transparent.</summary>
    public PdfTransparentColorRequest? TransparentColor { get; init; }

    /// <summary>Gets a value indicating whether metafiles become PNG images.</summary>
    public bool? MetafilesAsPng { get; init; }

    /// <summary>Gets the resolution of metafiles that become images, from 72 to 1200 dots per inch.</summary>
    public float? MetafileRasterDpi { get; init; }

    /// <summary>Gets the resolution of effects that become images, from 72 to 1200 dots per inch.</summary>
    public float? RasterIslandDpi { get; init; }

    /// <summary>Gets a value indicating whether text that became an image can still be searched.</summary>
    public bool? InvisibleTextOverIslands { get; init; }
}

/// <summary>The member <c>pdf.images.transparentColor</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PdfTransparentColorRequest
{
    /// <summary>Gets the color, as <c>#RRGGBB</c>.</summary>
    public required string Color { get; init; }

    /// <summary>Gets how far a color may be from it, from 0 to 64.</summary>
    public int? Tolerance { get; init; }
}

/// <summary>The member <c>pdf.compression</c>; see <see cref="PdfCompressionOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PdfCompressionRequest
{
    /// <summary>Gets how the content of the pages is compressed.</summary>
    public PdfStreamCompression? ContentStreams { get; init; }

    /// <summary>Gets the level: <c>fastest</c>, <c>optimal</c> or <c>smallest</c>.</summary>
    public PdfCompressionLevel? Level { get; init; }

    /// <summary>Gets a value indicating whether objects are compressed together.</summary>
    public bool? ObjectStreams { get; init; }

    /// <summary>Gets how many objects are compressed together, from 1 to 1000.</summary>
    public int? MaxObjectsPerObjectStream { get; init; }
}

/// <summary>The levels of compression of a request.</summary>
public enum PdfCompressionLevel
{
    /// <summary><see cref="CompressionLevel.Fastest"/>.</summary>
    Fastest = 0,

    /// <summary><see cref="CompressionLevel.Optimal"/>.</summary>
    Optimal = 1,

    /// <summary><see cref="CompressionLevel.SmallestSize"/>.</summary>
    Smallest = 2,
}

/// <summary>The member <c>pdf.navigation</c>; see <see cref="PdfNavigationOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PdfNavigationRequest
{
    /// <summary>Gets what the outline has.</summary>
    public PdfOutlineMode? Outlines { get; init; }

    /// <summary>Gets the outline text of a slide without a title, at most 64 characters; <c>{0}</c> is its number.</summary>
    public string? OutlineFallbackTitle { get; init; }

    /// <summary>Gets a value indicating whether the outline is open.</summary>
    public bool? OutlineOpen { get; init; }

    /// <summary>Gets a value indicating whether pages are labeled with the numbers of the slides.</summary>
    public bool? PageLabels { get; init; }

    /// <summary>Gets a value indicating whether links are written.</summary>
    public bool? Links { get; init; }

    /// <summary>Gets a value indicating whether pages have names that links from outside can use.</summary>
    public bool? NamedDestinations { get; init; }

    /// <summary>Gets a value indicating whether a reader shows the title instead of the name of the file.</summary>
    public bool? DisplayDocTitle { get; init; }

    /// <summary>Gets a value indicating whether transitions are written for the full-screen view.</summary>
    public bool? PageTransitions { get; init; }

    /// <summary>Gets a value indicating whether comments become annotations.</summary>
    public bool? CommentsAsAnnotations { get; init; }

    /// <summary>Gets how a reader opens the file.</summary>
    public PdfPageMode? PageMode { get; init; }
}

/// <summary>The member <c>pdf.metadata</c>; see <see cref="PdfMetadataOptions"/>. A text has at most 1,000 characters.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PdfMetadataRequest
{
    /// <summary>Gets the title.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the author.</summary>
    public string? Author { get; init; }

    /// <summary>Gets the subject.</summary>
    public string? Subject { get; init; }

    /// <summary>Gets the keywords.</summary>
    public string? Keywords { get; init; }

    /// <summary>Gets the program that made the presentation.</summary>
    public string? Creator { get; init; }

    /// <summary>Gets the program that made the PDF file.</summary>
    public string? Producer { get; init; }

    /// <summary>Gets when the document was created.</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>Gets when the document was changed.</summary>
    public DateTimeOffset? Modified { get; init; }

    /// <summary>Gets the language, as a BCP 47 tag.</summary>
    public string? Language { get; init; }

    /// <summary>Gets a value indicating whether the properties are written as XMP too.</summary>
    public bool? WriteXmp { get; init; }

    /// <summary>Gets a value indicating whether custom properties are written.</summary>
    public bool? IncludeCustomProperties { get; init; }

    /// <summary>Gets the identifier of the document.</summary>
    public Guid? DocumentId { get; init; }
}

/// <summary>The member <c>pdf.accessibility</c>; see <see cref="PdfAccessibilityOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PdfAccessibilityRequest
{
    /// <summary>Gets a value indicating whether the content is tagged.</summary>
    public bool? Tagged { get; init; }

    /// <summary>Gets a value indicating whether text from right to left has its characters in reading order.</summary>
    public bool? ActualTextForRtl { get; init; }

    /// <summary>Gets a value indicating whether notes are tagged as an aside.</summary>
    public bool? TagNotesAsAside { get; init; }

    /// <summary>Gets a value indicating whether equations have MathML.</summary>
    [JsonPropertyName("mathMLForFormulas")]
    public bool? MathMLForFormulas { get; init; }

    /// <summary>Gets a value indicating whether tags tell the layout.</summary>
    public bool? LayoutAttributes { get; init; }
}

/// <summary>The member <c>pdf.attachments</c>; see <see cref="PdfAttachmentOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PdfAttachmentsRequest
{
    /// <summary>Gets a value indicating whether the data of embedded objects is written.</summary>
    public bool? EmbedOleData { get; init; }

    /// <summary>Gets a value indicating whether the pages have a mark for them.</summary>
    public bool? FileAttachmentAnnotations { get; init; }
}

/// <summary>The member <c>pdf.encryption</c>; see <see cref="PdfEncryptionOptions"/>. It has references to passwords, never passwords (FR-PDF-483).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PdfEncryptionRequest
{
    /// <summary>Gets the algorithm: <c>rc4-40</c>, <c>rc4-128</c>, <c>aes-128</c> or <c>aes-256</c>.</summary>
    public string? Algorithm { get; init; }

    /// <summary>Gets the reference to the password that opens the file. The host knows what it stands for.</summary>
    public string? UserPasswordRef { get; init; }

    /// <summary>Gets the reference to the password that allows everything.</summary>
    public string? OwnerPasswordRef { get; init; }

    /// <summary>Gets what the password that opens the file allows. Everything when it is missing.</summary>
    public IReadOnlyList<PdfPermissionName>? Permissions { get; init; }

    /// <summary>Gets a value indicating whether the properties are encrypted too.</summary>
    public bool? EncryptMetadata { get; init; }
}

/// <summary>The names of <see cref="PdfPermissions"/> in a request.</summary>
public enum PdfPermissionName
{
    /// <summary><see cref="PdfPermissions.Print"/>.</summary>
    Print = 0,

    /// <summary><see cref="PdfPermissions.Modify"/>.</summary>
    Modify = 1,

    /// <summary><see cref="PdfPermissions.Copy"/>.</summary>
    Copy = 2,

    /// <summary><see cref="PdfPermissions.Annotate"/>.</summary>
    Annotate = 3,

    /// <summary><see cref="PdfPermissions.FillForms"/>.</summary>
    FillForms = 4,

    /// <summary><see cref="PdfPermissions.ExtractForAccessibility"/>.</summary>
    ExtractForAccessibility = 5,

    /// <summary><see cref="PdfPermissions.Assemble"/>.</summary>
    Assemble = 6,

    /// <summary><see cref="PdfPermissions.PrintHighQuality"/>.</summary>
    PrintHighQuality = 7,
}

/// <summary>The member <c>pdf.signature</c>. It has a reference to a certificate; the host has the certificate and its key.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PdfSignatureRequest
{
    /// <summary>Gets the reference to the certificate.</summary>
    public required string CertificateRef { get; init; }

    /// <summary>Gets the level: <c>b-b</c>, <c>b-t</c>, <c>b-lt</c> or <c>b-lta</c>.</summary>
    public string? Level { get; init; }

    /// <summary>Gets the digest: <c>sha256</c>, <c>sha384</c> or <c>sha512</c>.</summary>
    public string? Digest { get; init; }

    /// <summary>Gets why the document is signed.</summary>
    public string? Reason { get; init; }

    /// <summary>Gets where the document is signed.</summary>
    public string? Location { get; init; }

    /// <summary>Gets how the signer is reached.</summary>
    public string? ContactInfo { get; init; }

    /// <summary>Gets the room for the signature, from 4096 to 262144 bytes.</summary>
    public int? ReservedContentsBytes { get; init; }
}

/// <summary>The source-generated metadata of <see cref="PdfExportRequest"/>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters =
    [
        typeof(ExportRequestJson.Names<PdfFontEmbedding>), typeof(ExportRequestJson.Names<RestrictedFontHandling>), typeof(ExportRequestJson.Names<SyntheticStyleRendering>),
        typeof(ExportRequestJson.Names<PdfImageCompression>), typeof(ExportRequestJson.Names<PdfStreamCompression>), typeof(ExportRequestJson.Names<PdfCompressionLevel>),
        typeof(ExportRequestJson.Names<PdfOutlineMode>), typeof(ExportRequestJson.Names<PdfPageMode>), typeof(ExportRequestJson.Names<PdfPermissionName>),
    ])]
[JsonSerializable(typeof(PdfExportRequest))]
internal sealed partial class PdfExportRequestJsonContext : JsonSerializerContext;
