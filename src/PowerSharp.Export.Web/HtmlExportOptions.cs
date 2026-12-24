// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Export.Web;

/// <summary>The options of the static HTML export (spec 30 section 3.3).</summary>
public sealed record HtmlExportOptions
{
    /// <summary>Gets how the slides are divided into pages.</summary>
    public HtmlLayout Layout { get; init; } = HtmlLayout.Document;

    /// <summary>Gets the image of a slide: SVG, or PNG or JPEG.</summary>
    public SlideImageFormat SlideImages { get; init; } = SlideImageFormat.Svg();

    /// <summary>Gets whether slide images are part of the page or files of their own.</summary>
    public HtmlSlideEmbedding SlideEmbedding { get; init; } = HtmlSlideEmbedding.Inline;

    /// <summary>Gets whether the content of the slides is also written as structured HTML, and whether it is shown.</summary>
    public HtmlSemanticLayer SemanticLayer { get; init; } = HtmlSemanticLayer.VisuallyHidden;

    /// <summary>Gets a value indicating whether slides scale to the width of the window.</summary>
    public bool Responsive { get; init; } = true;

    /// <summary>Gets a value indicating whether the slide titles are shown above the slides. They are always there for assistive technology.</summary>
    public bool ShowSlideTitles { get; init; } = true;

    /// <summary>Gets a style sheet that is written after the default one, or <see langword="null"/>. One with <c>@import</c>, <c>url()</c>, an escape or a legacy script construct is left out as a whole with <c>PS3003</c>.</summary>
    public string? Css { get; init; }

    /// <summary>Gets the slides to export.</summary>
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;

    /// <summary>Gets where notes and comments are written.</summary>
    public HtmlNotesOptions Notes { get; init; } = new();

    /// <summary>Gets how fonts are carried.</summary>
    public HtmlFontOptions Fonts { get; init; } = new();

    /// <summary>Gets how media are written.</summary>
    public HtmlMediaOptions Media { get; init; } = new();

    /// <summary>Gets how the pictures on SVG slides and JPEG slides are written.</summary>
    public HtmlImageOptions Images { get; init; } = new();

    /// <summary>
    /// Gets what decides about each file that the pages need, or <see langword="null"/> for the defaults: files, or data URLs in an export to one stream. It is asked once for a
    /// resource. Media that the deck refers to elsewhere have no <see cref="WebResource.Content"/> and their address as <see cref="WebResource.SuggestedPath"/>; pages
    /// only link to them unless the answer is <see cref="HtmlResourceDecisionKind.Link"/>.
    /// </summary>
    public HtmlResourcePolicy? ResourcePolicy { get; init; }

    /// <summary>Gets what gives the URL of a resource from the resource and the path of the page that refers to it, or <see langword="null"/> for relative URLs.</summary>
    public Func<WebResource, string, string>? ResourceUrl { get; init; }

    /// <summary>Gets the templates of the pages (FR-WEB-207). A fragment of one slide (<c>Slide.ToHtmlFragment</c>) and the HTML5 export do not use them.</summary>
    public HtmlTemplateSet Templates { get; init; } = HtmlTemplateSet.Default;

    /// <summary>Gets the hooks of the caller, or <see langword="null"/>.</summary>
    public HtmlHooks? Hooks { get; init; }

    /// <summary>Gets a value indicating whether links to other sites open in a new tab.</summary>
    public bool OpenExternalLinksInNewTab { get; init; }

    /// <summary>Gets the language of the page as a BCP 47 tag; empty for that of the deck.</summary>
    public string Language { get; init; } = string.Empty;

    /// <summary>Gets the options of scene construction. The export sets structure, element markers, title level and links itself.</summary>
    public RenderOptions Rendering { get; init; } = new();

    /// <summary>Gets diagnostics, progress and parallelism.</summary>
    public ExportRuntimeOptions Runtime { get; init; } = new();

    /// <summary>Gets for which parts of a text the pictures of slides have groups. The HTML5 export needs those of characters when an animation starts or ends inside a paragraph.</summary>
    internal ElementMarkerLevel ElementMarkers { get; init; } = ElementMarkerLevel.Paragraph;

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">An option is not valid; <see cref="ArgumentException.ParamName"/> names it.</exception>
    public void Validate()
    {
        WebOptionsValidation.RequireDefined(Layout, nameof(Layout));
        WebOptionsValidation.RequireDefined(SlideEmbedding, nameof(SlideEmbedding));
        WebOptionsValidation.RequireDefined(SemanticLayer, nameof(SemanticLayer));
        WebOptionsValidation.RequireCss(Css, nameof(Css));
        WebOptionsValidation.RequireLanguage(Language, nameof(Language));
        WebOptionsValidation.RequireNotNull(SlideImages, nameof(SlideImages));
        WebOptionsValidation.RequireNotNull(Pages, nameof(Pages));
        WebOptionsValidation.RequireNotNull(Notes, nameof(Notes));
        WebOptionsValidation.RequireNotNull(Fonts, nameof(Fonts));
        WebOptionsValidation.RequireNotNull(Media, nameof(Media));
        WebOptionsValidation.RequireNotNull(Images, nameof(Images));
        WebOptionsValidation.RequireNotNull(Templates, nameof(Templates));
        WebOptionsValidation.RequireNotNull(Rendering, nameof(Rendering));
        WebOptionsValidation.RequireNotNull(Runtime, nameof(Runtime));
        WebOptionsValidation.RequireDefined(Notes.Notes, nameof(Notes));
        WebOptionsValidation.RequireDefined(Notes.Comments, nameof(Notes));
        WebOptionsValidation.RequireDefined(Fonts.Embedding, nameof(Fonts));
        WebOptionsValidation.RequireNotNull(Fonts.ExcludedFamilies, nameof(Fonts));
        if (Fonts.ExcludedFamilies.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("An excluded font family has no name.", nameof(Fonts));
        }

        WebOptionsValidation.RequireDefined(Media.Mode, nameof(Media));
        WebOptionsValidation.RequireDefined(Media.Files, nameof(Media));
        WebOptionsValidation.RequireMaxEmbeddedBytes(Media.MaxEmbeddedBytes, nameof(Media));
        if (Media.BaseUri is { } start && (!UrlPolicy.Check(start, UrlUse.Resource).IsAllowed || start.AsSpan().IndexOfAny('?', '#') >= 0))
        {
            throw new ArgumentException("The base of media URLs is not an address that pages use, or it has a query or a fragment.", nameof(Media));
        }

        WebOptionsValidation.RequireJpegQuality(Images.JpegQuality, nameof(Images));
        WebOptionsValidation.RequireSufficientResolution(Images.SufficientResolution, nameof(Images));
        if (SlideImages is SlideImageFormat.BitmapImage { Format: not (RasterFormat.Png or RasterFormat.Jpeg) })
        {
            throw new ArgumentException("A web page shows slides as SVG, PNG or JPEG.", nameof(SlideImages));
        }
    }
}

/// <summary>How slides are divided into pages.</summary>
public enum HtmlLayout
{
    /// <summary>One page with all slides below each other.</summary>
    Document = 0,

    /// <summary>One page that shows one slide at a time.</summary>
    SlideShow = 1,

    /// <summary>A page for each slide and one with the table of contents.</summary>
    SlidePerFile = 2,
}

/// <summary>Where slide images are.</summary>
public enum HtmlSlideEmbedding
{
    /// <summary>In the page: SVG elements, or pictures as data URLs.</summary>
    Inline = 0,

    /// <summary>In files of their own. An export to one stream has none and embeds them as data URLs.</summary>
    External = 1,
}

/// <summary>Whether the content of slides is written as structured HTML.</summary>
public enum HtmlSemanticLayer
{
    /// <summary>Written for assistive technology and search, and not shown until a link in it has the focus.</summary>
    VisuallyHidden = 0,

    /// <summary>Shown below the slide as a transcript.</summary>
    Visible = 1,

    /// <summary>Not written.</summary>
    None = 2,
}

/// <summary>Where notes and comments are written.</summary>
/// <param name="Notes">The place of the speaker notes.</param>
/// <param name="Comments">The place of the comments.</param>
/// <param name="CommentsWithoutAuthor">Whether comments without an author are written.</param>
public sealed record HtmlNotesOptions(HtmlSidePlacement Notes = HtmlSidePlacement.None, HtmlSidePlacement Comments = HtmlSidePlacement.None, bool CommentsWithoutAuthor = true)
{
    /// <summary>Gets the places that correspond to a page layout: the bottom of a page is below a slide, its right side beside it. Notes are never cut.</summary>
    /// <param name="layout">The layout of slides or notes pages; handouts have nothing beside a slide.</param>
    /// <returns>The options.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    public static HtmlNotesOptions FromPageLayout(PageLayoutOptions layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return layout switch
        {
            SlidePageLayout slide => new HtmlNotesOptions(HtmlSidePlacement.None, ToPlace(slide.Comments), slide.CommentsArea.ShowCommentsWithoutAuthor),
            NotesPageLayout notes => new HtmlNotesOptions(
                notes.Notes == NotesPlacement.None ? HtmlSidePlacement.None : HtmlSidePlacement.Below,
                ToPlace(notes.Comments),
                notes.CommentsArea.ShowCommentsWithoutAuthor),
            _ => new HtmlNotesOptions(),
        };
    }

    private static HtmlSidePlacement ToPlace(CommentsPlacement place)
    {
        return place switch
        {
            CommentsPlacement.Bottom => HtmlSidePlacement.Below,
            CommentsPlacement.Right => HtmlSidePlacement.Aside,
            _ => HtmlSidePlacement.None,
        };
    }
}

/// <summary>A place beside a slide.</summary>
public enum HtmlSidePlacement
{
    /// <summary>Nowhere.</summary>
    None = 0,

    /// <summary>Below the slide.</summary>
    Below = 1,

    /// <summary>Beside the slide.</summary>
    Aside = 2,
}

/// <summary>How the fonts of SVG slides are carried.</summary>
public sealed record HtmlFontOptions
{
    /// <summary>Gets the format of the fonts.</summary>
    public HtmlFontEmbedding Embedding { get; init; } = HtmlFontEmbedding.Woff2;

    /// <summary>Gets the families that are never carried, compared without regard to case. Their text names the family.</summary>
    public IReadOnlyList<string> ExcludedFamilies { get; init; } = [];

    /// <summary>Gets a value indicating whether a font holds only the characters that the slides use.</summary>
    public bool Subset { get; init; } = true;
}

/// <summary>The format in which fonts are carried.</summary>
/// <remarks>An export with files writes each font once as a file that its pages refer to; an export to one stream holds the fonts as data URLs.</remarks>
public enum HtmlFontEmbedding
{
    /// <summary>No font is carried; text names its family.</summary>
    None = 0,

    /// <summary>WOFF2.</summary>
    Woff2 = 1,

    /// <summary>WOFF 1.0.</summary>
    Woff = 2,

    /// <summary>Embedded OpenType for old browsers, with WOFF2 for the others.</summary>
    Eot = 3,

    /// <summary>WOFF2 files.</summary>
    Link = 4,
}

/// <summary>How media are written.</summary>
public sealed record HtmlMediaOptions
{
    /// <summary>Gets what is written for a video or a sound.</summary>
    public HtmlMediaMode Mode { get; init; } = HtmlMediaMode.Players;

    /// <summary>Gets whether media are files or data URLs.</summary>
    public HtmlResourceMode Files { get; init; } = HtmlResourceMode.Link;

    /// <summary>Gets the size in bytes above which media are always files (<c>PS3009</c>). An export to one stream has none and fails with <c>PS3010</c>, unless the resource policy links to the media or ignores them.</summary>
    public long MaxEmbeddedBytes { get; init; } = 10 * 1024 * 1024;

    /// <summary>Gets the absolute base of media URLs, or <see langword="null"/>.</summary>
    public string? BaseUri { get; init; }

    /// <summary>Gets a value indicating whether captions are written.</summary>
    public bool Captions { get; init; } = true;
}

/// <summary>What is written for media.</summary>
public enum HtmlMediaMode
{
    /// <summary>A player.</summary>
    Players = 0,

    /// <summary>The poster picture, which links to the media.</summary>
    Posters = 1,

    /// <summary>Nothing.</summary>
    Omit = 2,
}

/// <summary>Whether a resource is a file or part of the page.</summary>
public enum HtmlResourceMode
{
    /// <summary>A file.</summary>
    Link = 0,

    /// <summary>A data URL.</summary>
    Embed = 1,
}

/// <summary>How pictures are written.</summary>
/// <param name="JpegQuality">The quality of JPEG pictures, 1 to 100.</param>
/// <param name="SufficientResolution">The dots per inch above which pictures are reduced, or <see langword="null"/> to keep them.</param>
/// <param name="DeleteCroppedAreas">Whether the hidden parts of cropped pictures are left out.</param>
public sealed record HtmlImageOptions(int JpegQuality = 90, float? SufficientResolution = 150f, bool DeleteCroppedAreas = true);

/// <summary>Decides what is done with a resource.</summary>
/// <param name="resource">The resource.</param>
/// <returns>The decision.</returns>
public delegate HtmlResourceDecision HtmlResourcePolicy(WebResource resource);

/// <summary>What is done with a resource.</summary>
/// <param name="Kind">The decision.</param>
/// <param name="Url">The URL of a linked resource, or <see langword="null"/>.</param>
public readonly record struct HtmlResourceDecision(HtmlResourceDecisionKind Kind, string? Url = null);

/// <summary>The decisions for a resource.</summary>
public enum HtmlResourceDecisionKind
{
    /// <summary>As the options say.</summary>
    Default = 0,

    /// <summary>A link.</summary>
    Link = 1,

    /// <summary>A data URL.</summary>
    Embed = 2,

    /// <summary>Left out.</summary>
    Ignore = 3,
}
