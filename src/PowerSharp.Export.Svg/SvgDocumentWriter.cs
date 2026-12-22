// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Shared;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Export.Svg;

// One export operation: the render session, the diagnostics and the version of the presentation, and the writing of a page (spec 29
// section 6.2).
internal sealed class SvgDocumentWriter : IDisposable
{
    // The default of ResourceLimits.MaxExportBytes of spec 29 section 8, which ResourceLimits does not have yet.
    internal const long MaxDocumentBytes = 256L * 1024 * 1024;

    private readonly Presentation _presentation;
    private readonly SvgExportOptions _options;
    private readonly long _version;
    private readonly CollectingDiagnosticsSink _collector = new();
    private readonly SvgEventAttributes _events;

    private SvgDocumentWriter(Presentation presentation, SvgExportOptions options, PageLayoutOptions layout)
    {
        _presentation = presentation;
        _options = options;
        _version = presentation.Version;
        IDiagnosticsSink sink = ExportSupport.Sink(_collector, options.Runtime.Diagnostics, options.Rendering.Diagnostics);
        Reporter = new DiagnosticsReporter(sink);
        _events = new SvgEventAttributes(options.AllowEventAttributes, Reporter);
        Session = RenderSession.Create(presentation, options.Rendering with { PageLayout = layout, Diagnostics = sink });
    }

    public RenderSession Session { get; }

    public DiagnosticsReporter Reporter { get; }

    public static SvgDocumentWriter Start(Presentation presentation, SvgExportOptions options, PageLayoutOptions layout)
    {
        return new SvgDocumentWriter(presentation, options, layout);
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
            IReadOnlyList<PageRef> pages = ExportSupport.GetPages(writer.Session, presentation, selection, includeHidden: true);
            ScenePage page = writer.Session.BuildPage(pages[0], ct);
            using var document = new MemoryStream();
            SvgExportStatistics statistics = writer.WritePage(page, document, slide.GetTitle(), slide.Number, declaration, ct);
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

    // Writes one page as a whole document into a buffer of the caller.
    public SvgExportStatistics WritePage(ScenePage page, MemoryStream document, string? title, int number, bool declaration, CancellationToken ct)
    {
        DisplayList list = page.DisplayList;
        var definitions = new SvgDefinitions(_options.IdPrefix);
        var body = new SvgPageBuffer(_options.CoordinateDecimals);
        var shared = new SvgSharedContent(definitions);
        shared.CountPage(list, ct);
        var invoker = SvgCallbackInvoker.For(_options.Callbacks, _presentation, Reporter);
        int writtenBefore = _events.HandlersWritten;
        int droppedBefore = _events.HandlersDropped;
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
            vectorMasks: !_options.CompatibilityMode);
        emitter.EmitPage(list, ct);
        _ = body.Seal();
        ThrowIfChanged();

        using var writer = new SvgXmlWriter(document, declaration, _options.CoordinateDecimals, Reporter);
        _ = SvgRootWriter.Start(
            writer,
            _options.Profile,
            _options.Size,
            list.PageSize.Width,
            list.PageSize.Height,
            _options.Responsive,
            _presentation.Properties.Core.Language);
        _ = SvgPageEmitter.WriteRootAccessibility(writer, _options.IdPrefix, _options.Accessibility);
        _ = SvgPageEmitter.WriteTitle(writer, _options.IdPrefix, _options.Accessibility, title, Math.Max(number, 1));
        definitions.WriteTo(writer);
        body.ReplayTo(writer);
        _ = writer.EndElement();
        writer.Finish();
        if (document.Length > MaxDocumentBytes)
        {
            SvgExportException.Throw(Reporter, DiagnosticDescriptors.OutputExceededResourceLimitsMaxExportBytes, "A page is larger than the limit of one file.");
        }

        return new SvgExportStatistics(
            writer.Elements,
            writer.Gradients,
            writer.Filters,
            RasterIslands: 0,
            ImagesEmbedded: 0,
            ImagesExternal: 0,
            FontsEmbedded: 0,
            OutlinedRuns: 0,
            _events.HandlersWritten - writtenBefore,
            _events.HandlersDropped - droppedBefore);
    }

    public void Dispose()
    {
        Session.Dispose();
    }

}
