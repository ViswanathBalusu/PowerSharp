// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf;

/// <summary>An annotation of a page that is not a link: a comment or a paperclip.</summary>
/// <param name="X">The left edge in default user space.</param>
/// <param name="Y">The bottom edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
/// <param name="Contents">The text of <c>/Contents</c>.</param>
/// <param name="Appearance">The content of the normal appearance, which paints in a box from the origin with the size above.</param>
/// <param name="WriteEntries">Writes <c>/Subtype</c> and the entries of the kind.</param>
internal sealed record PdfPageAnnotation(
    double X,
    double Y,
    double Width,
    double Height,
    string Contents,
    ReadOnlyMemory<byte> Appearance,
    Action<PdfValueWriter> WriteEntries);
