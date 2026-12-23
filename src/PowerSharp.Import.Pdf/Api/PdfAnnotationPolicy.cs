// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Pdf;

/// <summary>What becomes of the annotations of a page (spec 31 FR-IMP-263, FR-IMP-264).</summary>
public enum PdfAnnotationPolicy
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Links are imported.</summary>
    LinksOnly,

    /// <summary>Links are imported, and annotations that are printed are part of the page.</summary>
    LinksAndPrintableAppearances,

    /// <summary>Links are imported, and all annotations that are visible are part of the page.</summary>
    AllAppearances,
}
