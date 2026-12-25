// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Shared;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Export.Svg.Effects;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Export.Svg.Navigation;
using PowerSharp.Export.Svg.ShapeExport;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg;

// One export operation: the render session, the diagnostics and the version of the presentation, and the writing of a page (spec 29
// section 6.2).
internal sealed class SvgDocumentWriter : IDisposable
{
    private readonly Presentation _presentation;
    private readonly SvgExportOptions _options;
    private readonly long _version;
    private readonly CollectingDiagnosticsSink _collector = new();
    private readonly IDiagnosticsSink _sink;
    private readonly SvgEventAttributes _events;
    private readonly bool _shareResources;
    private readonly Func<FontFace, bool>? _fontsByName;
    private readonly SvgResourceWriter? _resources;
    private readonly SvgSharedImages? _sharedImages;
    private readonly ResourceBudget _budget;
    private SvgFontFaces _fonts;

    private SvgDocumentWriter(Presentation presentation, SvgExportOptions options, PageLayoutOptions layout, bool shareResources, Func<FontFace, bool>? fontsByName)
    {
        _presentation = presentation;
        _options = options;
        _version = presentation.Version;
        _sink = ExportSupport.Sink(_collector, options.Runtime.Diagnostics, options.Rendering.Diagnostics);
        Reporter = new DiagnosticsReporter(_sink);
        _budget = new ResourceBudget(options.Runtime.Limits ?? ResourceLimits.Server, Reporter, options.Runtime.Time, CancellationToken.None);
        _events = new SvgEventAttributes(options.AllowEventAttributes, Reporter);
        _shareResources = shareResources;
        _fontsByName = fontsByName;
        _resources = options.Resources is { } output ? new SvgResourceWriter(output, options.ResourceUrl, shareResources) : null;
        _sharedImages = shareResources && options.Images == SvgResourceMode.External ? new SvgSharedImages() : null;
        _fonts = CreateFonts();

        // The callback of a span needs the markers of the runs (FR-SVG-086).
        ElementMarkerLevel markers = options.Callbacks?.OnTextSpan is null ? options.Rendering.ElementMarkers : ElementMarkerLevel.Run;
        Scene = new ExportPageSource(presentation, options.Rendering.WithoutChartDataTables() with { Diagnostics = _sink, ElementMarkers = markers, CroppedVectorsAsImages = options.DeleteCroppedAreas, MetafilesAsImages = options.MetafilesAsImages }, layout, options.Runtime.Limits);
    }

    public ExportPageSource Scene { get; }

    public RenderSession Session => Scene.Session;

    public DiagnosticsReporter Reporter { get; }

    public IDiagnosticsSink Sink => _sink;

    // shareResources: the pages of a deck use the same image and font files (FR-SVG-052, FR-SVG-064). fontsByName: the faces that are named and not
    // carried (FR-WEB-073).
    public static SvgDocumentWriter Start(Presentation presentation, SvgExportOptions options, PageLayoutOptions layout, bool shareResources = false, Func<FontFace, bool>? fontsByName = null)
    {
        return new SvgDocumentWriter(presentation, options, layout, shareResources, fontsByName);
    }

    public static SvgExportResult WriteSlide(Slide slide, Stream output, SvgExportOptions options, bool declaration, CancellationToken ct)
    {
        options.Validate();
        Presentation presentation = slide.Presentation ?? throw new ArgumentException("The slide is not part of a presentation.", nameof(slide));
        ct.ThrowIfCancellationRequested();
        using SvgDocumentWriter writer = Start(presentation, options, SlidePageLayout.Default);
        return writer.Guard(() =>
        {
            var selection = ExportPageSelection.FromRefs([ElementRef.Of(slide)]);
            IReadOnlyList<PageRef> pages = writer.Scene.GetPages(selection with { IncludeHidden = true });
            ScenePage page = writer.Session.BuildPage(pages[0], ct);
            using var document = new MemoryStream();
            SvgExportStatistics statistics = writer.WritePage(page, document, slide.GetTitle(), slide.Number, declaration, ct, links: new SvgDeckLinkResolver(null, writer.Reporter));
            document.WriteTo(output);
            return new SvgExportResult(writer.Summarize(1, document.Length), null, statistics);
        });
    }

    // FR-SVG-100: one shape, on the page that scene construction makes for it.
    public static SvgExportResult WriteShape(Shape shape, Stream output, SvgExportOptions options, CancellationToken ct)
    {
        options.Validate();
        ct.ThrowIfCancellationRequested();
        if (shape.Presentation is not { } presentation || !ElementRef.TryOf(shape, out ElementRef? reference))
        {
            throw new ArgumentException("The shape is not on a slide, layout or master of a presentation.", nameof(shape));
        }

        using SvgDocumentWriter writer = Start(presentation, options, SlidePageLayout.Default);
        return writer.Guard(() =>
        {
            ScenePage page = writer.Session.BuildShapePage(reference, ShapeExportBounds.PageOptions(options.ShapeExport), ct);
            using var document = new MemoryStream();
            string? title = string.IsNullOrEmpty(shape.AltTextTitle) ? shape.Name : shape.AltTextTitle;
            SvgExportStatistics statistics = writer.WritePage(page, document, title, 1, declaration: true, ct, roleDescription: "shape", links: new SvgDeckLinkResolver(null, writer.Reporter));
            document.WriteTo(output);
            return new SvgExportResult(writer.Summarize(1, document.Length), null, statistics);
        });
    }

    // FR-SVG-002: a change of the presentation, by a callback or another thread, fails the export with PS2901, however it shows.
    public T Guard<T>(Func<T> export)
    {
        try
        {
            T result = export();
            return result;
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or SvgExportException) && _presentation.Version != _version)
        {
            SvgExportException.Throw(Reporter, DiagnosticDescriptors.PresentationChangedDuringExport, "The export was abandoned.", innerException: exception);
            throw;
        }
    }

    public void ThrowIfChanged()
    {
        if (_presentation.Version != _version)
        {
            SvgExportException.Throw(Reporter, DiagnosticDescriptors.PresentationChangedDuringExport, "The export was abandoned.");
        }
    }

    public ExportSummary Summarize(int pages, long bytes)
    {
        _ = Reporter.Complete();
        return new ExportSummary("svg", pages, bytes, _collector.Diagnostics);
    }

    // Writes one page as a whole document into a buffer of the caller. A page that stands inside another document (spec 30, FR-WEB-055 and
    // FR-WEB-070) uses the fonts of that document, which declares them, and an ID prefix of its own.
    public SvgExportStatistics WritePage(
        ScenePage page,
        MemoryStream document,
        string? title,
        int number,
        bool declaration,
        CancellationToken ct,
        SvgFontFaces? hostFonts = null,
        string? idPrefix = null,
        string? roleDescription = null,
        SvgDeckLinkResolver? links = null,
        int pageIndex = 0,
        SvgLayerPlan? layers = null)
    {
        return WriteList(page.DisplayList, document, title, number, declaration, ct, hostFonts, idPrefix, roleDescription, links, pageIndex, layers);
    }

    // The page of a display list that no scene made: the snapshots and the fuzz target of this assembly (spec 29 TR-SVG-002, TR-SVG-009).
    public SvgExportStatistics WriteList(
        DisplayList list,
        MemoryStream document,
        string? title,
        int number,
        bool declaration,
        CancellationToken ct,
        SvgFontFaces? hostFonts = null,
        string? idPrefix = null,
        string? roleDescription = null,
        SvgDeckLinkResolver? links = null,
        int pageIndex = 0,
        SvgLayerPlan? layers = null)
    {
        idPrefix ??= _options.IdPrefix;
        var definitions = new SvgDefinitions(idPrefix);
        var body = new SvgPageBuffer(_options.CoordinateDecimals);
        var shared = new SvgSharedContent(definitions);
        shared.CountPage(list, ct);
        var invoker = SvgCallbackInvoker.For(_options.Callbacks, _presentation, Reporter);
        int writtenBefore = _events.HandlersWritten;
        int droppedBefore = _events.HandlersDropped;
        // An embedded subset holds the characters of its own page only.
        if (hostFonts is not null)
        {
            _fonts = hostFonts;
        }
        else if (!_shareResources || _options.Fonts != SvgFontMode.Link)
        {
            _fonts = CreateFonts();
        }

        _fonts.BeginPage();
        _resources?.BeginPage();
        var text = new SvgTextWriter(definitions, _fonts, _options.Profile, _options.Text, _options.Fonts, _presentation.Properties.Core.Language, Reporter) { Log = _options.Log };
        var images = new SvgImageWriter(
            definitions,
            _options.Profile,
            new SvgImageEncoder(Session.ImageMaterializer, id => _presentation.Images.Find(id)?.ReadAllBytes(), _options.SufficientResolution, _options.JpegQuality),
            SvgImageUsage.Count(list, _options.DeleteCroppedAreas, ct),
            _options.DeleteCroppedAreas,
            _options.Images == SvgResourceMode.External ? _resources : null,
            _sharedImages);
        var islands = new SvgRasterIslandWriter(
            new ManagedRasterBackend(new RasterBackendOptions
            {
                ImageMaterializer = Session.ImageMaterializer,
                Diagnostics = _sink,
                Limits = RasterLimits.From(_budget.Limits),
                Budget = _budget,
            }),
            images,
            _options.Profile,
            _options.RasterIslandDpi,
            _budget.Limits.MaxRasterIslandPixels,
            text,
            Reporter,
            _budget);
        var services = new SvgPageServices
        {
            Text = text,
            Images = images,
            Islands = islands,
            Effects = new SvgEffectRouter(_options.Effects, _options.Profile, Reporter),
            MetafileDpi = _options.MetafilesAsImages ? _options.MetafileRasterDpi : null,
            OnTextSpan = invoker.HasTextSpanCallback ? invoker.InvokeTextSpan : null,
            Layers = layers,
            Log = _options.Log,
        };
        var emitter = new SvgPageEmitter(
            body,
            definitions,
            _options.Accessibility,
            invoker.HasShapeCallback ? invoker.InvokeShape : null,
            Reporter,
            _options.CompatibilityMode ? SvgStrokeWriter.SimpleHairlineWidth : null,
            _events,
            _options.Profile,
            shared,
            _options.Accessibility ? reference => reference.Resolve(_presentation).Node : null,
            splitRectGradients: _options.SplitRectGradients,
            vectorMasks: !_options.CompatibilityMode,
            services: services);
        emitter.EmitPage(list, ct);

        // Only the SVG export writes links: a page of another export gets them from it (spec 30), or is shown as a picture.
        if (links is not null)
        {
            WriteLinks(list, body, definitions, links, pageIndex, ct);
        }

        _ = body.Seal();
        ThrowIfChanged();

        // The images are most of a page that has some; with room for them the document need not grow, which would copy it again and again.
        document.Capacity = (int)Math.Max(document.Capacity, Math.Min(document.Length + images.InlineLength + 65_536, Math.Min(_budget.Limits.MaxExportBytes, Array.MaxLength)));
        using var writer = new SvgXmlWriter(document, declaration, _options.CoordinateDecimals, Reporter);
        _ = SvgRootWriter.Start(
            writer,
            _options.Profile,
            _options.Size,
            list.PageSize.Width,
            list.PageSize.Height,
            _options.Responsive,
            _presentation.Properties.Core.Language);
        _ = SvgPageEmitter.WriteRootAccessibility(writer, idPrefix, _options.Accessibility, roleDescription);
        _ = SvgPageEmitter.WriteTitle(writer, idPrefix, _options.Accessibility, title, Math.Max(number, 1));
        definitions.WriteTo(writer, hostFonts is not null || _fonts.PageFontCount == 0 ? null : output => _fonts.WriteStyle(output, _options.Profile, _resources));
        body.ReplayTo(writer);
        _ = writer.EndElement();
        writer.Finish();
        if (document.Length > _budget.Limits.MaxExportBytes)
        {
            SvgExportException.Throw(Reporter, DiagnosticDescriptors.OutputExceededResourceLimitsMaxExportBytes, "A page is larger than the limit of one file.");
        }

        return new SvgExportStatistics(
            writer.Elements,
            writer.Gradients,
            writer.Filters,
            RasterIslands: islands.Count,
            ImagesEmbedded: images.EmbeddedCount,
            ImagesExternal: images.ExternalCount,
            _options.Fonts is SvgFontMode.EmbedWoff2 or SvgFontMode.EmbedWoff ? _fonts.PageFontCount : 0,
            text.OutlinedRuns,
            _events.HandlersWritten - writtenBefore,
            _events.HandlersDropped - droppedBefore);
    }

    // FR-SVG-080 to FR-SVG-082: the links lie above the drawing, in the order of the display list, so that those in a raster island or a shared list are written too.
    private void WriteLinks(DisplayList list, SvgPageBuffer body, SvgDefinitions definitions, SvgDeckLinkResolver resolver, int pageIndex, CancellationToken ct)
    {
        IReadOnlyList<LinkRegion> regions = LinkRegions.Of(list);
        if (regions.Count == 0)
        {
            return;
        }

        var writer = new SvgLinkWriter(body, new SvgGroupWriter(body, definitions), _options.Profile, Reporter, _options.Accessibility);
        foreach (LinkRegion region in regions)
        {
            ct.ThrowIfCancellationRequested();
            Path area = PathTransform.Transform(region.Region, region.ToPage);
            LinkTarget target = region.Target;
            string? name = target.ScreenTip;
            _ = target.Kind switch
            {
                LinkTargetKind.Email => writer.WriteEmail(area, target.EmailAddress, target.EmailSubject, name),
                LinkTargetKind.Page => writer.WriteUri(area, resolver.ResolvePage(target.PageIndex!.Value, pageIndex, region.ElementRef), region.ElementRef, name),
                LinkTargetKind.NamedAction => writer.WriteUri(area, resolver.ResolveJump(target.Action!.Value, pageIndex, region.ElementRef), region.ElementRef, name),
                _ => writer.WriteUri(area, target.Uri, region.ElementRef, name),
            };
        }
    }

    // The files that the pages of a deck share and that grow until the last page.
    public void WriteSharedFiles()
    {
        if (_shareResources && _resources is not null)
        {
            _fonts.WriteSharedFiles(_resources);
        }
    }

    public void Dispose()
    {
        Scene.Dispose();
        _budget.Dispose();
    }

    private SvgFontFaces CreateFonts()
    {
        return new SvgFontFaces(_options.IdPrefix, _options.Fonts, Reporter, _shareResources, _fontsByName);
    }
}
