// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// How a PPTX save shares the image parts of a presentation (spec 14 section 6.2.2, SR-IMG-023). It is a member of <see cref="PptxSaveOptions.ImageDeduplication"/>.
/// </summary>
/// <remarks>
/// Images with the same bytes are one <see cref="PowerSharp.Pictures.PresentationImage"/> whatever the mode; the mode only says how many parts hold them in the file.
/// The names and values are stable: they appear in the JSON of save requests (<c>imageDeduplication</c>: <c>preserveParts</c>, <c>full</c>).
/// </remarks>
public enum ImageDeduplication
{
    /// <summary>
    /// Write every loaded reference to the part it was read from, also when several parts hold the same bytes, and share parts only among the images that were added or
    /// replaced since the load (the default). It keeps the parts of the file as they were.
    /// </summary>
    PreserveParts = 0,

    /// <summary>Write one part for each distinct image. Each loaded part that is merged into another one is reported with <c>PS1419</c>.</summary>
    Full = 1,
}
