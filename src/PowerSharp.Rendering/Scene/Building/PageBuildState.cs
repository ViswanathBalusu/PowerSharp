// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>A diagnostic of content that several pages share, which each of them reports.</summary>
internal sealed record PageReport(DiagnosticDescriptor Descriptor, string Subject, string? ElementRef, KeyValuePair<string, string>[] Arguments);

/// <summary>What the build of one page shares between its stages. One thread uses it.</summary>
internal sealed class PageBuildState
{
    private readonly HashSet<(DiagnosticDescriptor Descriptor, string Subject)> _reported = [];
    private readonly Dictionary<ColorTone, Dictionary<VectorImage, SubListId>> _vectorImages = [];
    private readonly Dictionary<ColorTone, Dictionary<ColorGlyphContent, SubListId>> _colorGlyphs = [];

    internal PageBuildState(PageBuildRequest request, SceneComponents components, DisplayListBuilder builder, CancellationToken ct)
    {
        Request = request;
        Components = components;
        Builder = builder;
        CancellationToken = ct;
        Elements = new MetricsCollector(request.Caches.Work);
        PageElement = request.Page.Source.ToString();
        Animation = AnimatedSceneBuilder.Of(this);
        if (Options.ColorMode != OutputColorMode.Color || Animation is { HasTextColors: true })
        {
            builder.ColorFilter = new ColorModeFilter(Options.ColorMode);
        }

        Budget = new SceneBudget(this, request.Snapshot.Options.Limits);
    }

    internal PageBuildRequest Request { get; }

    internal SessionSnapshot Snapshot => Request.Snapshot;

    internal RenderOptions Options => Request.Snapshot.Options;

    internal SceneComponents Components { get; }

    internal DisplayListBuilder Builder { get; }

    internal SceneBudget Budget { get; }

    /// <summary>Gets what counts the work of the session.</summary>
    internal SceneWorkCounters Work => Request.Caches.Work;

    /// <summary>Gets what animates the shapes of the slide, or <see langword="null"/> when the page shows them as declared.</summary>
    internal AnimatedSceneBuilder? Animation { get; }

    /// <summary>Gets the parts of elements that contributors reported, in the order of the reports.</summary>
    internal List<SubElementMetrics> SubElements { get; } = [];

    /// <summary>Gets the elements that were drawn.</summary>
    internal MetricsCollector Elements { get; }

    /// <summary>Gets the shapes of the SmartArt diagrams that were laid out for this page, by frame and place.</summary>
    internal Dictionary<(Shape Frame, Matrix3x2 Place), IReadOnlyList<DrawnShape>> SmartArt { get; } = [];

    /// <summary>Gets what the text fields on the page show.</summary>
    internal FieldContext Fields => Request.Fields;

    /// <summary>Gets the colors that everything on the page is drawn with, inherited content included.</summary>
    internal PageColorContext Colors => Request.Colors;

    /// <summary>Gets the pattern tiles that the display list of the page has.</summary>
    internal Dictionary<PatternTileKey, SubListId> PatternTiles { get; } = [];

    /// <summary>Gets the tiles of ink effects that the display list of the page has.</summary>
    internal Dictionary<InkTileKey, SubListId> InkTiles { get; } = [];

    /// <summary>Gets the vector images that the display list of the page has.</summary>
    internal Dictionary<VectorImage, SubListId> VectorImages => ForTone(_vectorImages);

    /// <summary>Imports a picture made of drawing commands, in the colors that the current shape has pictures in.</summary>
    internal SubListId ImportPicture(DisplayList content)
    {
        return Builder.ImportRecolored(content, ToneFilter.Of(ColorModeFilter.Of(Builder)?.PictureTone));
    }

    // The same content can be on a page in several tones.
    private Dictionary<T, SubListId> ForTone<T>(Dictionary<ColorTone, Dictionary<T, SubListId>> tones)
        where T : class
    {
        ColorTone tone = ColorModeFilter.Of(Builder)?.PictureTone ?? ColorTone.Color;
        if (!tones.TryGetValue(tone, out Dictionary<T, SubListId>? images))
        {
            tones.Add(tone, images = new Dictionary<T, SubListId>(ReferenceEqualityComparer.Instance));
        }

        return images;
    }

    /// <summary>Gets the color glyphs that the display list of the page has.</summary>
    internal Dictionary<ColorGlyphContent, SubListId> ColorGlyphs => ForTone(_colorGlyphs);


    /// <summary>Gets what makes the input of text layout; its fields show the values of this page.</summary>
    internal TextLayoutInputBuilder TextInputs => field ??= new TextLayoutInputBuilder(Fields, MathLayouts);

    /// <summary>Gets the layouts of the equations of the page: measured with the text and drawn from the same boxes.</summary>
    internal MathInlineObjectProvider MathLayouts => field ??= new MathInlineObjectProvider(Snapshot.Fonts, Snapshot.Reporter);

    /// <summary>Gets the texts that were drawn, in drawing order.</summary>
    internal List<SceneText> Texts { get; } = [];

    /// <summary>Gets the hyperlinks that are no links of the page.</summary>
    internal List<DroppedLink> DroppedLinks { get; } = [];

    /// <summary>Gets the charts of the page, which debug builds check when the page is done.</summary>
    internal List<ChartVectorRule> Charts { get; } = [];

    /// <summary>Gets the reading order of the structure of the page.</summary>
    internal ReadingOrder ReadingOrder => field ??= ReadingOrder.Of(this);

    /// <summary>Gets where the elements of the page are; asked for when all content is drawn.</summary>
    internal SceneMetrics Metrics => field ??= new SceneMetrics(Elements.Elements, Request.Page.Kind == ScenePageKind.ShapeImage ? Builder.PageSize : PageGeometry.GetSize(Request));

    /// <summary>
    /// Gets or sets the matrix from the slide of a notes page to the page, set when the slide is drawn (FR-SCN-280); <see langword="null"/> without a picture of the slide.
    /// </summary>
    internal Matrix3x2? SlideImageTransform { get; set; }

    /// <summary>Gets the matrix from the slide to the page, which moves only the page of one shape.</summary>
    internal Matrix3x2 SlideToPage { get; init; } = Matrix3x2.Identity;

    /// <summary>Gets or sets how the notes of a notes page overflow their placeholder, or <see langword="null"/> when they fit (FR-SCN-283).</summary>
    internal OverflowInfo? NotesOverflow { get; set; }

    /// <summary>Gets or sets how deep the zooms of the page nest the slides that they draw live.</summary>
    internal int ZoomDepth { get; set; }

    internal CancellationToken CancellationToken { get; }

    /// <summary>Gets the ref of the element that the page shows.</summary>
    internal string PageElement { get; }

    /// <summary>Gets the diagnostics that were kept instead of being reported, or <see langword="null"/> for a page.</summary>
    internal List<PageReport>? Reports { get; private init; }

    /// <summary>Makes a state with a builder of its own for content that other pages share. It keeps its diagnostics.</summary>
    internal PageBuildState Detach()
    {
        var builder = new DisplayListBuilder(PageGeometry.GetSize(Request), PageGeometry.GetInfo(Request), background: null, Snapshot.Reporter)
        {
            CommandBudget = Builder.CommandBudget,
        };
        return new PageBuildState(Request, Components, builder, CancellationToken) { Reports = [] };
    }

    /// <summary>Reports a diagnostic once for this page and subject.</summary>
    /// <param name="descriptor">The diagnostic.</param>
    /// <param name="subject">What it is about, for example a part name, a limit or an element.</param>
    /// <param name="elementRef">The element to name, or <see langword="null"/> for the page.</param>
    /// <param name="arguments">The facts of the diagnostic, by name.</param>
    internal void ReportOnce(DiagnosticDescriptor descriptor, string subject, string? elementRef = null, ReadOnlySpan<KeyValuePair<string, string>> arguments = default)
    {
        if (!_reported.Add((descriptor, subject)))
        {
            return;
        }

        if (Reports is { } reports)
        {
            reports.Add(new PageReport(descriptor, subject, elementRef, arguments.ToArray()));
        }
        else
        {
            // The key names the page, so that the reporter does not join the diagnostics of different pages.
            PageRef page = Request.Page;
            Snapshot.Reporter.Report(
                descriptor,
                new DiagnosticLocation(PageIndex: page.Index),
                arguments,
                deduplicationKey: FormattableString.Invariant($"{page.Kind} {page.Index} {page.SubPage}: {subject}"),
                elementRef: elementRef ?? PageElement);
        }
    }

    /// <summary>Reports <c>PS2405</c> once for this page and subject: a contributor is missing or failed, and a fallback is drawn or nothing.</summary>
    /// <param name="contributor">What is missing or failed, for example <c>fill</c>.</param>
    /// <param name="subject">What it is about.</param>
    /// <param name="elementRef">The element to name, or <see langword="null"/> for the page.</param>
    /// <param name="exception">What it threw, of which only the type is shown, or <see langword="null"/>.</param>
    internal void ReportFallback(string contributor, string subject, string? elementRef = null, Exception? exception = null)
    {
        ReportOnce(
            PowerSharp.Rendering.Diagnostics.DiagnosticDescriptors.ContributorFallback,
            subject,
            elementRef,
            [new KeyValuePair<string, string>("contributor", contributor), new KeyValuePair<string, string>("exception", exception?.GetType().Name ?? "none")]);
    }

    /// <summary>Tells whether an exception means that drawing one thing failed and the page can go on without it.</summary>
    internal bool IsDrawingFailure(Exception exception)
    {
        // When the presentation changed, the session reports the change instead.
        return exception is not (OperationCanceledException or DiagnosticAbortedException or OutOfMemoryException) && !Snapshot.IsStale;
    }
}
