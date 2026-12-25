// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Pdf.Attachments;

/// <summary>A file to embed in a PDF (spec 27 section 6.14): what an export extension adds, MathML and OLE data.</summary>
/// <param name="FileName">The name of the file, or <see langword="null"/> for <c>object-n</c> with <see cref="Extension"/>.</param>
/// <param name="MediaType">The media type, for example <c>application/pdf</c>.</param>
/// <param name="Data">The bytes of the file.</param>
/// <param name="Relationship">What the file is to the document.</param>
/// <param name="Description">What the file is, for a person, or <see langword="null"/>.</param>
internal sealed record AssociatedFilePayload(string? FileName, string MediaType, ReadOnlyMemory<byte> Data, PdfAfRelationship Relationship, string? Description = null)
{
    /// <summary>Gets the extension with its period for a payload without a name.</summary>
    public string Extension { get; init; } = ".bin";

    /// <summary>Gets a value that tells whether the catalog and pages list the file in <c>/AF</c>.</summary>
    public bool IsAssociated { get; init; } = true;

    /// <summary>
    /// Gets the <c>/AFRelationship</c> of a place that is written over when the PDF is complete, or <see langword="null"/> for any other file. Its bytes are not compressed and have no
    /// checksum, which would be that of the placeholder.
    /// </summary>
    public string? ReservedRelationship { get; init; }

    /// <summary>Gets when the file was changed, or <see langword="null"/> for the date that the writer has.</summary>
    public DateTimeOffset? Modified { get; init; }
}
