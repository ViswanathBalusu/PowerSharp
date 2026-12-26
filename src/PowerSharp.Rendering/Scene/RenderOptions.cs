// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Rendering;

/// <summary>
/// The settings that decide what the pages of a <see cref="RenderSession"/> show (spec 24 section 3.3). They mean the same for every
/// output format; the settings of one format are in the options of its exporter (FR-SCN-363).
/// </summary>
/// <remarks>The record is immutable and every property checks its value when it is set; change a copy with a <c>with</c> expression.</remarks>
public sealed partial record RenderOptions
{
    /// <summary>Gets what the pages show (spec 24 section 3.3). The default is <see cref="SlidePageLayout.Default"/>, one page for each slide.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public PageLayoutOptions PageLayout
    {
        get;
        init => field = PageLayoutChecks.NotNull(value, nameof(PageLayout));
    } = SlidePageLayout.Default;

    /// <summary>Gets a value that tells whether hidden slides are among the pages (FR-SCN-004). The default is <see langword="false"/>.</summary>
    public bool IncludeHiddenSlides { get; init; }

    /// <summary>Gets a value that tells whether hidden shapes are drawn (FR-SCN-046). The default is <see langword="false"/>.</summary>
    public bool RenderHiddenShapes { get; init; }

    /// <summary>
    /// Gets a value that tells whether placeholders without content are drawn with their fill, outline and prompt text, as an editor shows
    /// them (FR-SCN-044). The default is <see langword="false"/>.
    /// </summary>
    public bool RenderEmptyPlaceholders { get; init; }

    /// <summary>Gets the colors that pages are drawn in. The default is <see cref="OutputColorMode.Color"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public OutputColorMode ColorMode
    {
        get;
        init
        {
            if (value is not (OutputColorMode.Color or OutputColorMode.Grayscale or OutputColorMode.BlackAndWhite))
            {
                throw new ArgumentOutOfRangeException(nameof(ColorMode), value, "The color mode is not defined.");
            }

            field = value;
        }
    }

    /// <summary>Gets the most content that a page may have. The default is <see cref="SceneLimits.Default"/>.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public SceneLimits Limits
    {
        get;
        init => field = PageLayoutChecks.NotNull(value, nameof(Limits));
    } = SceneLimits.Default;

    /// <summary>
    /// Gets the sink that receives the diagnostics of the session, or <see langword="null"/> (the default) to report nothing. Pages can be
    /// built on several threads: the sink is called for one diagnostic at a time, on the thread that builds the page.
    /// </summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>Gets the fonts: the sources, the default fonts and the substitution rules (FR-SCN-361). With <see cref="FontOptions.Default"/>, the default, the presentation is drawn with the fonts that it was loaded with (<see cref="LoadOptions.Fonts"/>).</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public FontOptions Fonts
    {
        get;
        init => field = PageLayoutChecks.NotNull(value, nameof(Fonts));
    } = FontOptions.Default;

    /// <summary>
    /// Gets when emoji and other glyphs with colors of their own are drawn in these colors instead of the fill of the text (FR-LYT-338).
    /// The default is <see cref="ColorGlyphMode.PowerPoint"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not defined.</exception>
    public ColorGlyphMode ColorGlyphs
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(ColorGlyphs), value, "The mode is not defined.");
    }

    /// <summary>Gets a value that tells whether text is shaped without ligatures. The default is <see langword="false"/>.</summary>
    public bool DisableLigatures { get; init; }

    /// <summary>
    /// Gets a value that tells whether text with 3D formatting of its own is drawn flat, as glyph runs with their fills, outlines and two-dimensional effects (FR-SCN-366). The 3D formatting of the
    /// shape around the text is drawn all the same. The default is <see langword="false"/>.
    /// </summary>
    public bool DisableText3D { get; init; }

    /// <summary>Gets whether lines run to their ends under the arrowheads instead of stopping short of the tips (FR-SCN-367). The default is <see langword="false"/>.</summary>
    public bool DisableLineEndCropping { get; init; }

    /// <summary>Gets a value that tells whether the SVG form of a picture is drawn when it has one (FR-SCN-364). The default is <see langword="true"/>.</summary>
    public bool PreferSvg { get; init; } = true;

    /// <summary>Gets a value that tells whether the orientation that a picture file declares is applied (FR-SCN-364). The default is <see langword="false"/>.</summary>
    public bool ApplyImageOrientation { get; init; }

    /// <summary>Gets what reads linked images and media posters (FR-SCN-365), or <see langword="null"/> (the default) to read none.</summary>
    public IResourceResolver? Resources { get; init; }

    /// <summary>Gets whether fields show computed values or the text stored in the file. The default is <see cref="FieldRendering.Evaluated"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public FieldRendering Fields
    {
        get;
        init => field = PageLayoutChecks.Defined(value, nameof(Fields));
    }

    /// <summary>Gets the clock of date and time fields. The default is <see cref="TimeProvider.System"/>.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public TimeProvider Time
    {
        get;
        init => field = PageLayoutChecks.NotNull(value, nameof(Time));
    } = TimeProvider.System;

    /// <summary>Gets what draws over every page (FR-SCN-432), or <see langword="null"/> (the default) for nothing.</summary>
    public ISceneOverlay? Overlay { get; init; }

    /// <summary>Gets whether pages carry a logical structure. The default is <see cref="StructureMode.None"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public StructureMode Structure
    {
        get;
        init
        {
            if (value is not (StructureMode.None or StructureMode.Tagged))
            {
                throw new ArgumentOutOfRangeException(nameof(Structure), value, "The structure mode is not defined.");
            }

            field = value;
        }
    }

    /// <summary>Gets the order in which the elements of a tagged page are read (FR-SCN-408). The default is <see cref="ReadingOrderMode.Document"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public ReadingOrderMode ReadingOrder
    {
        get;
        init
        {
            if (value is not (ReadingOrderMode.Document or ReadingOrderMode.TitleFirst or ReadingOrderMode.Visual))
            {
                throw new ArgumentOutOfRangeException(nameof(ReadingOrder), value, "The reading order is not defined.");
            }

            field = value;
        }
    }

    // The SVG export with DeleteCroppedAreas: a cropped vector picture is an image draw that names its crop, not a clipped sub-list (FR-SVG-054).
    internal bool CroppedVectorsAsImages { get; init; }

    // The exports that can draw metafiles as pixels: an EMF or WMF picture is an image draw that names its format, not a sub-list (FR-XPS-085).
    internal bool MetafilesAsImages { get; init; }

    /// <summary>
    /// Gets how fine the element markers of the pages are (FR-SCN-501). Markers draw nothing; exports find the parts of a page with them. The default is
    /// <see cref="ElementMarkerLevel.Shape"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public ElementMarkerLevel ElementMarkers
    {
        get;
        init
        {
            if (value is not (ElementMarkerLevel.Shape or ElementMarkerLevel.Paragraph or ElementMarkerLevel.Run or ElementMarkerLevel.Word or ElementMarkerLevel.Letter))
            {
                throw new ArgumentOutOfRangeException(nameof(ElementMarkers), value, "The level of element markers is not defined.");
            }

            field = value;
        }
    }

    /// <summary>Gets the heading level of slide titles in tagged pages, 1 to 6. The default is 1.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is outside 1 to 6.</exception>
    public int TitleHeadingLevel
    {
        get;
        init
        {
            if (value is < 1 or > 6)
            {
                throw new ArgumentOutOfRangeException(nameof(TitleHeadingLevel), value, "The heading level must be from 1 to 6.");
            }

            field = value;
        }
    } = 1;

    /// <summary>Gets a value that tells whether hyperlinks become link regions. The default is <see langword="true"/>.</summary>
    public bool EmitLinks { get; init; } = true;

    /// <summary>Gets a value that tells whether <c>javascript:</c> links are kept (FR-SCN-402). The default is <see langword="false"/>.</summary>
    public bool AllowScriptLinks { get; init; }

    /// <summary>Gets the most pages that are built at the same time, or <see langword="null"/> (the default) for no limit of its own.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is below 1.</exception>
    public int? MaxDegreeOfParallelism
    {
        get;
        init
        {
            if (value < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(MaxDegreeOfParallelism), value, "The degree of parallelism must be at least 1.");
            }

            field = value;
        }
    }

    /// <summary>Gets what is told how far the building of pages is, or <see langword="null"/> (the default).</summary>
    /// <remarks>
    /// <see cref="RenderSession.BuildPages(PageSelection, System.Threading.CancellationToken)"/>, and what builds its pages with it, reports every page once, in page order and on the thread that takes the pages:
    /// <see cref="ProgressInfo.Completed"/> pages of <see cref="ProgressInfo.Total"/> are done, so the page has the index <c>Completed - 1</c>, and
    /// <see cref="ProgressInfo.SlideIndex"/> is its slide, <see langword="null"/> for a handout page. The reports are not throttled. After a cancellation nothing is
    /// reported, and an exception of the handler ends the enumeration.
    /// </remarks>
    public IProgress<ProgressInfo>? Progress { get; init; }

    /// <summary>Gets the renderers of tables, charts, SmartArt, math, ink and 3D models. The default is <see cref="SceneContributors.Default"/>.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public SceneContributors Contributors
    {
        get;
        init => field = PageLayoutChecks.NotNull(value, nameof(Contributors));
    } = SceneContributors.Default;
}
