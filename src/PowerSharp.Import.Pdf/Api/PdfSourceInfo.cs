// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf;

/// <summary>What the user of an encrypted PDF file may do (ISO 32000-2 table 22). A file that is not encrypted, or opened with the owner password, permits everything.</summary>
[Flags]
[JsonConverter(typeof(JsonStringEnumConverter<PdfPermissions>))]
public enum PdfPermissions
{
    /// <summary>Nothing beyond viewing.</summary>
    [JsonStringEnumMemberName("none")]
    None = 0,

    /// <summary>Print, possibly at a low quality only (bit 3).</summary>
    [JsonStringEnumMemberName("print")]
    Print = 1 << 2,

    /// <summary>Change the content (bit 4).</summary>
    [JsonStringEnumMemberName("modify")]
    Modify = 1 << 3,

    /// <summary>Copy or otherwise extract text and graphics (bit 5).</summary>
    [JsonStringEnumMemberName("copy")]
    Copy = 1 << 4,

    /// <summary>Add or change annotations (bit 6).</summary>
    [JsonStringEnumMemberName("annotate")]
    Annotate = 1 << 5,

    /// <summary>Fill in form fields (bit 9).</summary>
    [JsonStringEnumMemberName("fillForms")]
    FillForms = 1 << 8,

    /// <summary>Extract text and graphics for accessibility (bit 10).</summary>
    [JsonStringEnumMemberName("accessibility")]
    Accessibility = 1 << 9,

    /// <summary>Insert, rotate or delete pages and make outlines (bit 11).</summary>
    [JsonStringEnumMemberName("assemble")]
    Assemble = 1 << 10,

    /// <summary>Print at full quality (bit 12).</summary>
    [JsonStringEnumMemberName("printHighQuality")]
    PrintHighQuality = 1 << 11,

    /// <summary>Everything.</summary>
    [JsonStringEnumMemberName("all")]
    All = Print | Modify | Copy | Annotate | FillForms | Accessibility | Assemble | PrintHighQuality,
}

/// <summary>How a PDF file is encrypted.</summary>
/// <param name="Method">The method of its streams: <c>RC4</c>, <c>AES-128</c>, <c>AES-256</c>, or <c>none</c> when the streams are not encrypted.</param>
/// <param name="KeyBits">The length of the key in bits.</param>
/// <param name="Revision">The revision of the standard security handler.</param>
/// <param name="OpenedAsOwner">Whether the file was opened with the owner password.</param>
public sealed record PdfEncryptionInfo(string Method, int KeyBits, int Revision, bool OpenedAsOwner);

/// <summary>
/// The information that a PDF file has about itself, from its XMP metadata and its information dictionary; <see langword="null"/> where neither says anything.
/// The text comes from the file and is not to be trusted.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="Author">The author; several are separated by a semicolon.</param>
/// <param name="Subject">The subject or description.</param>
/// <param name="Keywords">The keywords as the file has them.</param>
/// <param name="Creator">The program that made the original document.</param>
/// <param name="Producer">The program that made the PDF file.</param>
/// <param name="Created">When the document was created.</param>
/// <param name="Modified">When the document was last changed.</param>
public sealed record PdfDocumentInfo(
    string? Title, string? Author, string? Subject, string? Keywords, string? Creator, string? Producer, DateTimeOffset? Created, DateTimeOffset? Modified)
{
    internal static PdfDocumentInfo Empty { get; } = new(null, null, null, null, null, null, null, null);
}

/// <summary>What is on a page of a PDF file.</summary>
/// <param name="Number">The number of the page, from 1.</param>
/// <param name="SizePoints">The size of the crop box as it is displayed, in points: after the user unit and the rotation.</param>
/// <param name="Rotation">The clockwise rotation: 0, 90, 180 or 270.</param>
/// <param name="HasText">Whether the page shows text, invisible text of a recognized scan included.</param>
/// <param name="ImageOnly">Whether the page has no text and images that cover at least half of it, like a scan.</param>
/// <param name="ImageCount">The number of images that the page paints, counting an image again when it is painted again.</param>
/// <param name="AnnotationCount">The number of annotations.</param>
/// <param name="ApproximateOperatorCount">The number of content operators, those of the forms that the page paints included.</param>
public sealed record PdfPageInfo(
    int Number, SizeF SizePoints, int Rotation, bool HasText, bool ImageOnly, int ImageCount, int AnnotationCount, int ApproximateOperatorCount);

/// <summary>A font of a PDF file.</summary>
/// <param name="Name">The name of the font without the tag of a subset; empty when the file gives none.</param>
/// <param name="Subtype">The subtype of the font dictionary, for example <c>TrueType</c> or <c>Type0</c>.</param>
/// <param name="Embedded">Whether the file has the font program.</param>
/// <param name="HasToUnicode">Whether the file says which characters the glyphs are.</param>
/// <param name="Pages">The numbers of the pages whose resources have the font, in ascending order.</param>
public sealed record PdfFontInfo(string Name, string Subtype, bool Embedded, bool HasToUnicode, IReadOnlyList<int> Pages);

/// <summary>What <see cref="PdfImporter.Inspect"/> finds out about a PDF file without importing it (spec 31 section 3.5).</summary>
/// <remarks>The text in it comes from the file and is not to be trusted. <see cref="ToJson"/> writes the same text for the same file.</remarks>
/// <param name="PdfVersion">The version of PDF, for example <c>1.7</c>; empty when the file states none.</param>
/// <param name="PageCount">The number of pages.</param>
/// <param name="Encrypted">Whether the file is encrypted.</param>
/// <param name="Encryption">How it is encrypted, or <see langword="null"/>.</param>
/// <param name="Permissions">What the user may do with it.</param>
/// <param name="Tagged">Whether the file is tagged: it has a structure tree and says so.</param>
/// <param name="Language">The language of the document as the file has it, or <see langword="null"/>.</param>
/// <param name="Info">The information about the document.</param>
/// <param name="Pages">The pages.</param>
/// <param name="Fonts">The fonts, ordered by name.</param>
/// <param name="Repaired">Whether the file was damaged and its objects were found by scanning.</param>
public sealed record PdfSourceInfo(
    string PdfVersion,
    int PageCount,
    bool Encrypted,
    PdfEncryptionInfo? Encryption,
    PdfPermissions Permissions,
    bool Tagged,
    string? Language,
    PdfDocumentInfo Info,
    IReadOnlyList<PdfPageInfo> Pages,
    IReadOnlyList<PdfFontInfo> Fonts,
    bool Repaired)
{
    /// <summary>
    /// Writes the information as JSON with camelCase names, in the order of the properties and without white space. Everything outside of basic Latin, control
    /// characters and the characters that matter in HTML are written as escapes (spec 38 section 5.4).
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, PdfJsonContext.Default.PdfSourceInfo);
    }
}
