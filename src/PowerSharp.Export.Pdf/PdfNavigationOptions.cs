// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Pdf;

/// <summary>The navigation and viewer settings of a PDF export (spec 27 section 3.4).</summary>
public sealed record PdfNavigationOptions
{
    /// <summary>Gets what the document outline (the bookmarks) lists. The default is <see cref="PdfOutlineMode.SectionsAndSlides"/>.</summary>
    public PdfOutlineMode Outlines { get; init; } = PdfOutlineMode.SectionsAndSlides;

    /// <summary>Gets the outline title of slides without a title; <c>{0}</c> is the slide number. The default is <c>Slide {0}</c>.</summary>
    public string OutlineFallbackTitle { get; init; } = "Slide {0}";

    /// <summary>Gets a value that tells whether the outline is expanded. The default is <see langword="true"/>.</summary>
    public bool OutlineOpen { get; init; } = true;

    /// <summary>Gets a value that tells whether viewers show slide numbers as page numbers. The default is <see langword="true"/>.</summary>
    public bool PageLabels { get; init; } = true;

    /// <summary>Gets a value that tells whether hyperlinks become links. The default is <see langword="true"/>.</summary>
    public bool Links { get; init; } = true;

    /// <summary>Gets a value that tells whether every slide gets a destination with a name, <c>slide-&lt;id&gt;</c>. The default is <see langword="false"/>.</summary>
    public bool NamedDestinations { get; init; }

    /// <summary>Gets what viewers show when they open the document. The default is <see cref="PdfPageMode.Auto"/>.</summary>
    public PdfPageMode PageMode { get; init; } = PdfPageMode.Auto;

    /// <summary>Gets a value that tells whether viewers show the title of the document instead of the file name. The default is <see langword="true"/>.</summary>
    public bool DisplayDocTitle { get; init; } = true;

    /// <summary>Gets a value that tells whether slide transitions become page transitions. The default is <see langword="false"/>.</summary>
    public bool PageTransitions { get; init; }

    /// <summary>Gets a value that tells whether slide comments become text annotations. The default is <see langword="false"/>.</summary>
    public bool CommentsAsAnnotations { get; init; }

    internal void Validate()
    {
        PdfOptionChecks.Defined(Outlines, nameof(Outlines));
        PdfOptionChecks.Defined(PageMode, nameof(PageMode));
        PdfOptionChecks.NotNull(OutlineFallbackTitle, nameof(OutlineFallbackTitle));
    }
}

/// <summary>What the document outline lists (spec 27 FR-PDF-250, FR-PDF-251).</summary>
public enum PdfOutlineMode
{
    /// <summary>There is no outline.</summary>
    None = 0,

    /// <summary>The slides.</summary>
    Slides = 1,

    /// <summary>The sections with their slides.</summary>
    SectionsAndSlides = 2,
}

/// <summary>What viewers show when they open the document (spec 27 FR-PDF-254).</summary>
public enum PdfPageMode
{
    /// <summary>The outline when there is one.</summary>
    Auto = 0,

    /// <summary>The page alone.</summary>
    UseNone = 1,

    /// <summary>The page and the outline.</summary>
    UseOutlines = 2,

    /// <summary>The page on the full screen.</summary>
    FullScreen = 3,
}
