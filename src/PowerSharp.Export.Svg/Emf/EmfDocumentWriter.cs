// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Shared;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Export.Svg.ShapeExport;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>One EMF export operation: the pages of a presentation, or a display list that is there already.</summary>
internal sealed class EmfDocumentWriter : IDisposable
{
    private const string MediaType = "image/x-emf";

    private readonly Presentation? _presentation;
    private readonly EmfExportOptions _options;
    private readonly long _version;
    private readonly CollectingDiagnosticsSink _collector = new();
    private readonly IDiagnosticsSink _sink;
    private readonly DiagnosticsReporter _reporter;
    private readonly ExportPageSource? _scene;
    private readonly EmfTextWriter? _text;
    private readonly ResourceBudget _budget;

    // The pictures of a display list that does not come from a presentation.
    private readonly BlobStore? _blobs;
    private readonly bool _ownsBlobs;

    private EmfDocumentWriter(Presentation? presentation, EmfExportOptions options, BlobStore? blobs = null, Func<FontFace, bool>? isSystemFont = null)
    {
        _presentation = presentation;
        _options = options;
        _sink = ExportSupport.Sink(_collector, options.Runtime.Diagnostics, options.Rendering.Diagnostics);
        _reporter = new DiagnosticsReporter(_sink);
        _budget = new ResourceBudget(options.Runtime.Limits ?? ResourceLimits.Server, _reporter, options.Runtime.Time, CancellationToken.None);
        if (presentation is not null)
        {
            _version = presentation.Version;
            _scene = new ExportPageSource(presentation, options.Rendering.WithoutChartDataTables() with { Diagnostics = _sink, CroppedVectorsAsImages = true }, SlidePageLayout.Default, options.Runtime.Limits);
        }
        else
        {
            _ownsBlobs = blobs is null;
            _blobs = blobs ?? new BlobStore();
        }

        if (options.Text == EmfTextMode.Glyphs)
        {
            _text = new EmfTextWriter(isSystemFont ?? EmfTextWriter.InstalledIn(FontProvider.Create()));
        }
    }

    public static EmfExportResult WriteSlide(Slide slide, Stream output, EmfExportOptions options, CancellationToken ct)
    {
        options.Validate();
        Presentation presentation = slide.Presentation ?? throw new ArgumentException("The slide is not part of a presentation.", nameof(slide));
        ct.ThrowIfCancellationRequested();
        using var writer = new EmfDocumentWriter(presentation, options);
        return writer.Guard(() =>
        {
            ExportPageSource scene = writer._scene!;
            IReadOnlyList<PageRef> pages = scene.GetPages(ExportPageSelection.FromRefs([ElementRef.Of(slide)]) with { IncludeHidden = true });
            return writer.WriteAlone(scene.Session.BuildPage(pages[0], ct).DisplayList, output, slide.GetTitle(), ct);
        });
    }

    public static EmfExportResult WriteShape(Shape shape, Stream output, EmfExportOptions options, CancellationToken ct)
    {
        options.Validate();
        ct.ThrowIfCancellationRequested();
        if (shape.Presentation is not { } presentation || !ElementRef.TryOf(shape, out ElementRef? reference))
        {
            throw new ArgumentException("The shape is not on a slide, layout or master of a presentation.", nameof(shape));
        }

        using var writer = new EmfDocumentWriter(presentation, options);
        return writer.Guard(() =>
        {
            ScenePage page = writer._scene!.Session.BuildShapePage(reference, ShapeExportBounds.PageOptions(options.ShapeExport), ct);
            return writer.WriteAlone(page.DisplayList, output, string.IsNullOrEmpty(shape.AltTextTitle) ? shape.Name : shape.AltTextTitle, ct);
        });
    }

    public static EmfExportResult WriteList(DisplayList list, Stream output, EmfExportOptions options, CancellationToken ct, BlobStore? blobs = null, Func<FontFace, bool>? isSystemFont = null)
    {
        using var writer = new EmfDocumentWriter(null, options, blobs, isSystemFont);
        return writer.WriteAlone(list, output, null, ct);
    }

    public static EmfDeckExportResult WriteDeck(Presentation presentation, IExportOutput output, EmfDeckOptions options, CancellationToken ct)
    {
        options.Validate();
        ct.ThrowIfCancellationRequested();
        using var writer = new EmfDocumentWriter(presentation, options.Emf);
        return writer.Guard(() =>
        {
            ExportPageSource scene = writer._scene!;
            IReadOnlyList<PageRef> pages = scene.GetPages(options.Pages);
            if (pages.Count == 0)
            {
                SvgExportException.Throw(writer._reporter, DiagnosticDescriptors.SelectionProducesNoPages3, "The presentation has no slide to export.");
            }

            SvgDeckOptions naming = options.Names;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = new List<string>(pages.Count);
            long bytes = 0;
            foreach (ScenePage page in scene.Build(pages, options.Emf.Runtime.MaxDegreeOfParallelism, ct))
            {
                ct.ThrowIfCancellationRequested();
                Slide slide = presentation.Slides[page.Page.Index];
                EmfCanvas canvas = writer.WritePage(page.DisplayList, slide.GetTitle(), ct, out _);
                string name = SvgDeckExporter.Unique(names, naming.FileName(slide.Number));
                using (Stream file = output.CreateFile(name, MediaType))
                {
                    file.Write(canvas.Records.Data.Written);
                }

                files.Add(name);
                bytes += canvas.Records.Data.Length;
                canvas.Release();
                options.Emf.Runtime.Progress?.Report(new ExportProgress(files.Count, pages.Count, ExportProgress.WritePhase));
            }

            return new EmfDeckExportResult(writer.Summarize(files.Count, bytes), files.AsReadOnly());
        });
    }

    public void Dispose()
    {
        _scene?.Dispose();
        _budget.Dispose();
        if (_ownsBlobs)
        {
            _blobs?.Dispose();
        }
    }

    private EmfExportResult WriteAlone(DisplayList list, Stream output, string? title, CancellationToken ct)
    {
        EmfCanvas canvas = WritePage(list, title, ct, out int islands);
        output.Write(canvas.Records.Data.Written);
        int length = canvas.Records.Data.Length;
        canvas.Release();
        return new EmfExportResult(Summarize(1, length), canvas.Plus?.Records ?? 0, canvas.Records.GdiRecords, islands);
    }

    private EmfCanvas WritePage(DisplayList list, string? title, CancellationToken ct, out int islandCount)
    {
        IImageMaterializer materializer = _scene?.Session.ImageMaterializer ?? new ImageMaterializer(new ImageMaterializerOptions { Blobs = _blobs!, Diagnostics = _sink });
        int? jpegQuality = _options.Images == EmfImageCompression.Jpeg ? _options.JpegQuality : null;
        var canvas = new EmfCanvas(_options.Mode);
        var islands = new EmfIslands(
            new ManagedRasterBackend(new RasterBackendOptions
            {
                ImageMaterializer = materializer,
                Diagnostics = _sink,
                Limits = RasterLimits.From(_budget.Limits),
                Budget = _budget,
            }),
            _options.RasterIslandDpi,
            _budget.Limits.MaxRasterIslandPixels,
            _reporter);
        var images = new SvgImageEncoder(materializer, ReadFile, _options.SufficientResolution, _options.JpegQuality);
        var emitter = new EmfPageEmitter(canvas, islands, images, _text, jpegQuality, _reporter, CheckSize);
        emitter.EmitPage(list, (int)MathF.Round(_options.ReferenceDpi), _options.Description ?? title ?? string.Empty, ct);
        CheckSize(canvas.Records.Data.Length);
        ThrowIfChanged(null);
        islandCount = islands.Count;
        return canvas;
    }

    private ReadOnlyMemory<byte>? ReadFile(BlobId id)
    {
        if (_presentation is not null)
        {
            return _presentation.Images.Find(id)?.ReadAllBytes();
        }

        if (!_blobs!.TryGet(id, out IBlobSource? source))
        {
            return null;
        }

        using Stream stream = source.OpenRead();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private void CheckSize(long bytes)
    {
        if (bytes > _budget.Limits.MaxExportBytes)
        {
            SvgExportException.Throw(_reporter, DiagnosticDescriptors.OutputExceededResourceLimitsMaxExportBytes, "A page is larger than the limit of one file.");
        }
    }

    // FR-SVG-002, for EMF as for SVG.
    private T Guard<T>(Func<T> export)
    {
        try
        {
            return export();
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or SvgExportException) && _presentation!.Version != _version)
        {
            ThrowIfChanged(exception);
            throw;
        }
    }

    private void ThrowIfChanged(Exception? cause)
    {
        if (_presentation is not null && _presentation.Version != _version)
        {
            SvgExportException.Throw(_reporter, DiagnosticDescriptors.PresentationChangedDuringExport, "The export was abandoned.", innerException: cause);
        }
    }

    private ExportSummary Summarize(int pages, long bytes)
    {
        _ = _reporter.Complete();
        return new ExportSummary("emf", pages, bytes, _collector.Diagnostics);
    }
}
