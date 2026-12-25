// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf;

/// <summary>A line of text that an <see cref="ITextRecognizer"/> found on the picture of a page.</summary>
/// <param name="Text">The text of the line in reading order. An empty text is ignored.</param>
/// <param name="Bounds">The box around the characters in points, from the top left corner of the page as it is shown, with y pointing down.</param>
public sealed record RecognizedLine(string Text, RectangleF Bounds);

/// <summary>
/// Recognizes text on pictures of pages (OCR). The import of PDF files asks it for the text of pages that are only pictures, such as scans, when
/// <see cref="PdfImportOptions.TextRecognizer"/> has one (spec 31 FR-IMP-229). PowerSharp has the interface and no recognizer.
/// </summary>
public interface ITextRecognizer
{
    /// <summary>Recognizes the lines of a page.</summary>
    /// <param name="pagePng">The page as a PNG file with at least 300 dots per inch, or fewer when it would be larger than <see cref="PagePictureOptions.MaxPixels"/>.</param>
    /// <param name="pageSizePoints">The size of the page as it is shown, in points.</param>
    /// <param name="languageHint">The language of the document as a BCP 47 tag, or <see langword="null"/> when the file does not say it.</param>
    /// <param name="ct">Cancels the recognition with the import.</param>
    /// <returns>The lines in reading order; none for a page without text.</returns>
    ValueTask<IReadOnlyList<RecognizedLine>> RecognizeAsync(ReadOnlyMemory<byte> pagePng, SizeF pageSizePoints, string? languageHint, CancellationToken ct);
}
