// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Pdf;

/// <summary>What a PDF export embeds as files (spec 27 section 3.4).</summary>
public sealed record PdfAttachmentOptions
{
    /// <summary>
    /// Gets a value that tells whether embedded OLE objects, such as workbooks, are embedded as files. The default is <see langword="false"/>:
    /// they can hold more data than the slide shows.
    /// </summary>
    public bool EmbedOleData { get; init; }

    /// <summary>Gets a value that tells whether every embedded OLE object is marked with an attachment annotation. The default is <see langword="false"/>.</summary>
    public bool FileAttachmentAnnotations { get; init; }
}
