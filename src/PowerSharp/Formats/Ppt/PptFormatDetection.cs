// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// Tells which of the PowerPoint 97-2003 binary formats a presentation is: <c>.ppt</c> a presentation, <c>.pps</c> a slide show and
/// <c>.pot</c> a template (FR-PPT-001). All three have the same structure; only the extension tells them apart.
/// </summary>
/// <remarks>
/// <para>
/// The reader reports the format of the extension when it loads from a path and <see cref="DocumentFormat.Ppt"/> when it loads from a
/// stream. The content decides whether a file is a PPT at all (the <c>PowerPoint Document</c> stream, spec 06 section 6.12, found by
/// the container detector); the extension only picks the member of the family. A path without an extension, or with one that names
/// another format or none, therefore also gives <see cref="DocumentFormat.Ppt"/>: a template that was saved as <c>report.bin</c> is still a
/// PPT file, and calling it a <c>.pptx</c> would be wrong.
/// </para>
/// <para>
/// The extension is compared by the table of the built-in readers (<see cref="FormatTable.FromExtension"/>), without regard to case, so
/// the two never disagree. Nothing here opens a file or allocates.
/// </para>
/// </remarks>
internal static class PptFormatDetection
{
    /// <summary>Returns whether a format is one of the three PowerPoint 97-2003 binary formats that the reader and writer serve.</summary>
    /// <param name="format">The format.</param>
    /// <returns><see langword="true"/> for <see cref="DocumentFormat.Ppt"/>, <see cref="DocumentFormat.Pps"/> and <see cref="DocumentFormat.Pot"/>; <see cref="DocumentFormat.Ppt95"/> is detected but not served.</returns>
    internal static bool IsPptFamily(DocumentFormat format)
    {
        return format is DocumentFormat.Ppt or DocumentFormat.Pps or DocumentFormat.Pot;
    }

    /// <summary>Maps the extension of a path to the format that a PPT file of that name has (FR-PPT-001).</summary>
    /// <param name="path">The path or file name that the presentation is loaded from, or <see langword="null"/> when it is loaded from a stream.</param>
    /// <returns>
    /// <see cref="DocumentFormat.Pps"/> for <c>.pps</c>, <see cref="DocumentFormat.Pot"/> for <c>.pot</c>, and <see cref="DocumentFormat.Ppt"/> for
    /// <c>.ppt</c>, for a path without a name, and for any other extension; the extension is compared without regard to case.
    /// </returns>
    internal static DocumentFormat FromPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return DocumentFormat.Ppt;
        }

        DocumentFormat named = FormatTable.FromExtension(path);
        return named is DocumentFormat.Pps or DocumentFormat.Pot ? named : DocumentFormat.Ppt;
    }

    /// <summary>Returns the extension of a PPT format, with the dot, as the writer names a file of that format.</summary>
    /// <param name="format">The format.</param>
    /// <returns><c>.ppt</c>, <c>.pps</c> or <c>.pot</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a member of the family (<see cref="IsPptFamily"/>).</exception>
    internal static string GetExtension(DocumentFormat format)
    {
        return format switch
        {
            DocumentFormat.Ppt => ".ppt",
            DocumentFormat.Pps => ".pps",
            DocumentFormat.Pot => ".pot",
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "The format is not a PowerPoint 97-2003 binary format."),
        };
    }
}
