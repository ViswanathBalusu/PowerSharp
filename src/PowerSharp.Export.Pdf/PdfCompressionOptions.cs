// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;

namespace PowerSharp.Export.Pdf;

/// <summary>The compression settings of a PDF export (spec 27 section 3.4).</summary>
public sealed record PdfCompressionOptions
{
    /// <summary>Gets how the drawing instructions of pages are stored. The default is <see cref="PdfStreamCompression.Flate"/>.</summary>
    public PdfStreamCompression ContentStreams { get; init; } = PdfStreamCompression.Flate;

    /// <summary>Gets the effort of the compression. The default is <see cref="CompressionLevel.Optimal"/>.</summary>
    public CompressionLevel Level { get; init; } = CompressionLevel.Optimal;

    /// <summary>
    /// Gets a value that tells whether small objects are compressed together. The default is <see langword="true"/>. PDF 1.4 and PDF/A-1 do
    /// not have this.
    /// </summary>
    public bool ObjectStreams { get; init; } = true;

    /// <summary>Gets the most objects that are compressed together, 1 to 1,000. The default is 100.</summary>
    public int MaxObjectsPerObjectStream { get; init; } = 100;

    internal void Validate()
    {
        PdfOptionChecks.Defined(ContentStreams, nameof(ContentStreams));
        PdfOptionChecks.Defined(Level, nameof(Level));
        PdfOptionChecks.Range(MaxObjectsPerObjectStream, 1, 1000, nameof(MaxObjectsPerObjectStream));
    }
}

/// <summary>How content streams are stored (spec 27 section 3.4).</summary>
public enum PdfStreamCompression
{
    /// <summary>Not compressed, with one operator on each line.</summary>
    None = 0,

    /// <summary>Compressed without loss.</summary>
    Flate = 1,
}
