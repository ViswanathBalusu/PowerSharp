// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web;
using PowerSharp.Export.Xps;
using PowerSharp.Export.Xps.Requests;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Conversion;

/// <summary>What the dispatch writes to and what it tells while it does.</summary>
/// <param name="Output">Takes the files.</param>
/// <param name="FileName">The name of the file of a format with one file.</param>
/// <param name="Sink">Receives the diagnostics.</param>
internal sealed record DispatchTarget(IExportOutput Output, string FileName, IDiagnosticsSink Sink)
{
    /// <summary>Gets the name of the file of a slide, for a format with one file for each slide.</summary>
    public Func<Slide, int, string>? NameOf { get; init; }

    /// <summary>Gets what receives the progress.</summary>
    public IProgress<ProgressInfo>? Progress { get; init; }

    /// <summary>Gets a value indicating whether a web page has files beside it; otherwise everything is in the page.</summary>
    public bool HasFiles { get; init; }

    /// <summary>Gets a value indicating whether the options of XAML name the pages; otherwise they have the name of the output.</summary>
    public bool HasOwnNames { get; init; }
}

/// <summary>What a format wrote.</summary>
/// <param name="PageCount">The number of pages, slides or images.</param>
/// <param name="Result">The result record of the exporter, or <see langword="null"/>.</param>
internal sealed record DispatchResult(int PageCount, object? Result = null);

/// <summary>Leads from an <see cref="ExportFormat"/> to the writer or exporter of it. This is the only switch over all formats (spec 34 FR-LOW-005, spec 01 section 3.1).</summary>
internal static class FormatDispatch
{
    // The text of a slide show in UTF-8 without a byte order mark.
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    // Fonts that were embedded or subset since the presentation was loaded need the font service; the other services would lay the document out again.
    private static readonly SaveOptions s_save = new() { Layout = new LayoutServices { FontEmbedding = RenderingLayoutServices.Default.FontEmbedding } };

    private static readonly SaveOptions s_convert = new() { Layout = RenderingLayoutServices.Default };

    /// <summary>Finds the slides that a conversion takes (FR-LOW-022, FR-LOW-023).</summary>
    /// <returns>The positions from 1, in the order of the presentation.</returns>
    public static IReadOnlyList<int> Select(Presentation presentation, ExportFormat format, ConvertOptions options)
    {
        IReadOnlyList<int> selected = options.Slides.Resolve(presentation.Slides.Count);
        return options.IncludeHidden || ExportFormats.GetKind(format) == ExportFormatKind.Document
            ? selected
            : [.. selected.Where(position => !presentation.Slides[position - 1].Hidden)];
    }

    /// <summary>Gets the media type of the main file of a format.</summary>
    public static string MediaTypeOf(ExportFormat format)
    {
        return format switch
        {
            ExportFormat.Pptx => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            ExportFormat.Pptm => "application/vnd.ms-powerpoint.presentation.macroEnabled.12",
            ExportFormat.Ppsx => "application/vnd.openxmlformats-officedocument.presentationml.slideshow",
            ExportFormat.Ppsm => "application/vnd.ms-powerpoint.slideshow.macroEnabled.12",
            ExportFormat.Potx => "application/vnd.openxmlformats-officedocument.presentationml.template",
            ExportFormat.Potm => "application/vnd.ms-powerpoint.template.macroEnabled.12",
            ExportFormat.PptxFlatXml => "application/xml",
            ExportFormat.Ppt or ExportFormat.Pps or ExportFormat.Pot => "application/vnd.ms-powerpoint",
            ExportFormat.Odp => "application/vnd.oasis.opendocument.presentation",
            ExportFormat.Otp => "application/vnd.oasis.opendocument.presentation-template",
            ExportFormat.Fodp => "application/vnd.oasis.opendocument.presentation-flat-xml",
            ExportFormat.Pdf => "application/pdf",
            // The variant that is written unless the options or the extension .oxps ask for OpenXPS (spec 28 section 6.1).
            ExportFormat.Xps => "application/vnd.ms-xpsdocument",
            ExportFormat.Tiff or ExportFormat.TiffPerSlide => "image/tiff",
            ExportFormat.Gif or ExportFormat.GifPerSlide => "image/gif",
            ExportFormat.Html or ExportFormat.Html5 => "text/html",
            ExportFormat.Markdown => "text/markdown",
            ExportFormat.Xaml => "application/xaml+xml",
            ExportFormat.Png => "image/png",
            ExportFormat.Jpeg => "image/jpeg",
            ExportFormat.Bmp => "image/bmp",
            ExportFormat.Svg => "image/svg+xml",
            ExportFormat.Emf => "image/emf",
            ExportFormat.Text => "text/plain",
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "The format is not defined."),
        };
    }

    /// <summary>Writes slides of a presentation in a format.</summary>
    /// <param name="presentation">The presentation. It is not changed.</param>
    /// <param name="format">The format.</param>
    /// <param name="positions">The slides from 1, as <see cref="Select"/> gives them.</param>
    /// <param name="target">Where the files go.</param>
    /// <param name="options">The options.</param>
    /// <param name="ct">The token that cancels the export.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="FeatureNotSupportedException">The format cannot hold the presentation, and the loss policy of its options is to fail.</exception>
    /// <exception cref="InvalidOperationException">No slide is selected.</exception>
    public static DispatchResult Write(Presentation presentation, ExportFormat format, IReadOnlyList<int> positions, DispatchTarget target, ConvertOptions options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (positions.Count == 0 && ExportFormats.GetKind(format) is ExportFormatKind.FixedLayout or ExportFormatKind.PerSlide)
        {
            throw new InvalidOperationException("The conversion has no slide to write: the presentation has none, or those that are selected are hidden.");
        }

        // The saver signs packages of the PPTX family itself, because it encrypts them afterwards.
        SealedOutput? signed = ExportFormats.IsPackage(format) ? null : SealedOutput.For(presentation, target.Output);
        if (signed is null)
        {
            return WriteFiles(presentation, format, positions, target, options, ct);
        }

        if (format == ExportFormat.Pdf)
        {
            options = options with { Pdf = signed.Prepare(options.Pdf ?? new PdfExportOptions()) };
        }

        DispatchResult result = WriteFiles(presentation, format, positions, target with { Output = signed }, options, ct);
        signed.Complete();
        return result;
    }

    private static DispatchResult WriteFiles(Presentation presentation, ExportFormat format, IReadOnlyList<int> positions, DispatchTarget target, ConvertOptions options, CancellationToken ct)
    {
        ExportPageSelection pages = ExportPageSelection.FromPositions([.. positions]) with { IncludeHidden = true };
        switch (format)
        {
            case ExportFormat.Pptx or ExportFormat.Pptm or ExportFormat.Ppsx or ExportFormat.Ppsm or ExportFormat.Potx or ExportFormat.Potm or ExportFormat.PptxFlatXml
                or ExportFormat.Ppt or ExportFormat.Pps or ExportFormat.Pot or ExportFormat.Odp or ExportFormat.Otp or ExportFormat.Fodp:
                return WriteDocument(presentation, format, positions, target, options, ct);

            case ExportFormat.Pdf:
                {
                    PdfExportOptions pdf = options.Pdf ?? new PdfExportOptions();
                    using Stream file = Create(target, format);
                    PdfExportResult result = presentation.SaveAsPdf(file, pdf with { Pages = pages, Runtime = Runtime(pdf.Runtime, target, options) }, ct);
                    return new DispatchResult(result.Summary.PageCount, result);
                }

            case ExportFormat.Xps:
                {
                    XpsExportOptions xps = options.Xps ?? new XpsExportOptions();
                    using Stream file = target.Output.CreateFile(target.FileName, XpsRequestValidator.FileOf(xps.Variant).MediaType);
                    XpsExportResult result = presentation.SaveAsXps(file, xps with { Pages = pages, Runtime = Runtime(xps.Runtime, target, options) }, ct);
                    return new DispatchResult(result.Summary.PageCount, result);
                }

            case ExportFormat.Tiff:
                {
                    TiffOptions tiff = options.Tiff ?? new TiffOptions();
                    using Stream file = Create(target, format);
                    presentation.SaveAsTiff(file, tiff with { Render = Rendering(tiff.Render, target, options) }, Indices(positions), ct);
                    return new DispatchResult(positions.Count);
                }

            case ExportFormat.Gif:
                {
                    GifExportOptions gif = options.Gif ?? new GifExportOptions();
                    using Stream file = Create(target, format);
                    GifExportResult result = presentation.SaveAsGif(file, gif with { Pages = pages, IncludeHiddenSlides = true, Runtime = Runtime(gif.Runtime, target, options) }, ct);
                    return new DispatchResult(positions.Count, result);
                }

            case ExportFormat.Html:
                {
                    HtmlExportOptions html = options.Html ?? new HtmlExportOptions();
                    html = html with { Pages = pages, Runtime = Runtime(html.Runtime, target, options) };
                    using Stream? file = target.HasFiles ? null : Create(target, format);
                    WebExportResult result = file is null ? presentation.SaveAsHtml(target.Output, html, ct) : presentation.SaveAsHtml(file, html, ct);
                    return new DispatchResult(result.Summary.PageCount, result);
                }

            case ExportFormat.Html5:
                {
                    Html5ExportOptions html = options.Html5 ?? new Html5ExportOptions();
                    html = html with { Pages = pages, Runtime = Runtime(html.Runtime, target, options) };
                    using Stream? file = target.HasFiles ? null : Create(target, format);
                    WebExportResult result = file is null ? presentation.SaveAsHtml5(target.Output, html, ct) : presentation.SaveAsHtml5(file, html, ct);
                    return new DispatchResult(result.Summary.PageCount, result);
                }

            case ExportFormat.Markdown:
                {
                    MarkdownExportOptions markdown = options.Markdown ?? new MarkdownExportOptions();
                    MarkdownExportResult result = presentation.SaveAsMarkdown(
                        target.Output, markdown with { Pages = pages, FileName = target.FileName, Runtime = Runtime(markdown.Runtime, target, options) }, ct);
                    return new DispatchResult(result.Summary.PageCount, result);
                }

            case ExportFormat.Xaml:
                {
                    // The pages have the name of the output with their numbers; they refer to fonts and images in folders next to them.
                    XamlExportOptions xaml = options.Xaml ?? new XamlExportOptions();
                    string stem = Path.GetFileNameWithoutExtension(target.FileName).Replace('{', '_').Replace('}', '_');
                    WebExportResult result = presentation.SaveAsXaml(
                        target.Output, xaml with { Pages = pages, FileNamePattern = target.HasOwnNames ? xaml.FileNamePattern : stem + "-{0}.xaml", Runtime = Runtime(xaml.Runtime, target, options) }, ct);
                    return new DispatchResult(result.Summary.PageCount, result);
                }

            case ExportFormat.Svg:
                {
                    SvgExportOptions svg = options.Svg ?? SvgExportOptions.Default;
                    return WriteSlides(presentation, format, positions, target, (slide, file) => _ = slide.SaveAsSvg(file, svg with { Runtime = Quiet(svg.Runtime, target, options) }, ct), ct);
                }

            case ExportFormat.Emf:
                {
                    EmfExportOptions emf = options.Emf ?? EmfExportOptions.Default;
                    return WriteSlides(presentation, format, positions, target, (slide, file) => _ = slide.SaveAsEmf(file, emf with { Runtime = Quiet(emf.Runtime, target, options) }, ct), ct);
                }

            case ExportFormat.Png:
                return WriteImages(presentation, format, RasterFormat.Png, positions, target, options, ct);
            case ExportFormat.Jpeg:
                return WriteImages(presentation, format, RasterFormat.Jpeg, positions, target, options, ct);
            case ExportFormat.Bmp:
                return WriteImages(presentation, format, RasterFormat.Bmp, positions, target, options, ct);
            case ExportFormat.TiffPerSlide:
                return WriteImages(presentation, format, RasterFormat.Tiff, positions, target, options, ct);
            case ExportFormat.GifPerSlide:
                return WriteImages(presentation, format, RasterFormat.Gif, positions, target, options, ct);

            case ExportFormat.Text:
                {
                    var selected = new HashSet<int>(positions);
                    TextExtractionOptions text = (options.Text ?? new TextExtractionOptions()) with { IncludeHidden = true };
                    List<SlideText> slides = [.. PresentationText.Extract(presentation, text).Slides.Where(slide => selected.Contains(slide.Index + 1))];
                    using Stream file = Create(target, format);
                    file.Write(s_utf8.GetBytes(TextFormatters.ToPlainText(slides) + "\n"));
                    return new DispatchResult(slides.Count);
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, "The format is not defined.");
        }
    }

    private static DispatchResult WriteDocument(Presentation presentation, ExportFormat format, IReadOnlyList<int> positions, DispatchTarget target, ConvertOptions options, CancellationToken ct)
    {
        SaveOptions save = options.Save ?? (IsConverted(format) ? s_convert : s_save);
        save = save with
        {
            Slides = options.Slides.IsAll ? save.Slides : [.. positions.Select(position => presentation.Slides[position - 1])],
            Diagnostics = save.Diagnostics with { Sink = DiagnosticsSinks.Composite(save.Diagnostics.Sink, target.Sink) },
            Progress = save.Progress ?? target.Progress,
        };
        using (Stream file = Create(target, format))
        {
            Save(presentation, file, ExportFormats.ToDocumentFormat(format), save, ct);
            file.Flush();
        }

        return new DispatchResult(save.Slides?.Count ?? presentation.Slides.Count);
    }

    // PowerPoint 97-2003 and OpenDocument have no SmartArt, and no charts or equations of their own: these are laid out or drawn (spec 22 section 6.8, spec 23 section 6.10).
    private static bool IsConverted(ExportFormat format)
    {
        return format is ExportFormat.Ppt or ExportFormat.Pps or ExportFormat.Pot or ExportFormat.Odp or ExportFormat.Otp or ExportFormat.Fodp;
    }

    // The save takes its token in the asynchronous form alone; to a file or to memory it completes on this thread.
    private static void Save(Presentation presentation, Stream file, DocumentFormat format, SaveOptions options, CancellationToken ct)
    {
        if (ct.CanBeCanceled)
        {
            presentation.SaveAsync(file, format, options, ct).AsTask().GetAwaiter().GetResult();
        }
        else
        {
            presentation.Save(file, format, options);
        }
    }

    private static DispatchResult WriteSlides(Presentation presentation, ExportFormat format, IReadOnlyList<int> positions, DispatchTarget target, Action<Slide, Stream> write, CancellationToken ct)
    {
        for (int i = 0; i < positions.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            Slide slide = presentation.Slides[positions[i] - 1];
            using (Stream file = target.Output.CreateFile(NameOf(target, slide, positions[i]), MediaTypeOf(format)))
            {
                write(slide, file);
            }

            Report(target, i + 1, positions.Count, positions[i] - 1);
        }

        return new DispatchResult(positions.Count);
    }

    private static DispatchResult WriteImages(
        Presentation presentation, ExportFormat format, RasterFormat raster, IReadOnlyList<int> positions, DispatchTarget target, ConvertOptions options, CancellationToken ct)
    {
        Stream? open = null;
        int done = 0;
        try
        {
            presentation.SaveAsImages(
                page =>
                {
                    // The streams are asked for one after the other, so the one before is complete.
                    Close();
                    open = target.Output.CreateFile(NameOf(target, presentation.Slides[page.Index], page.Index + 1), MediaTypeOf(format));
                    return open;
                },
                (options.Raster ?? new RasterOptions()) with { Format = raster },
                Rendering(options.Rendering ?? new RenderOptions(), target, options),
                Indices(positions),
                ct);
            Close();
        }
        finally
        {
            open?.Dispose();
        }

        return new DispatchResult(positions.Count);

        void Close()
        {
            if (open is not null)
            {
                open.Dispose();
                open = null;
                Report(target, ++done, positions.Count, positions[done - 1] - 1);
            }
        }
    }

    private static string NameOf(DispatchTarget target, Slide slide, int position)
    {
        return target.NameOf is { } nameOf ? nameOf(slide, position) : target.FileName;
    }

    private static Stream Create(DispatchTarget target, ExportFormat format)
    {
        return target.Output.CreateFile(target.FileName, MediaTypeOf(format));
    }

    private static PageSelection Indices(IReadOnlyList<int> positions)
    {
        return PageSelection.Slides([.. positions.Select(static position => position - 1)]) with { IncludeHidden = true };
    }

    private static RenderOptions Rendering(RenderOptions render, DispatchTarget target, ConvertOptions options)
    {
        return render with
        {
            IncludeHiddenSlides = true,
            Diagnostics = render.Diagnostics is { } sink ? DiagnosticsSinks.Composite(sink, target.Sink) : target.Sink,
            MaxDegreeOfParallelism = render.MaxDegreeOfParallelism ?? options.MaxDegreeOfParallelism,
        };
    }

    internal static ExportRuntimeOptions Runtime(ExportRuntimeOptions runtime, DispatchTarget target, ConvertOptions options)
    {
        return Quiet(runtime, target, options) with
        {
            Progress = target.Progress is null ? runtime.Progress : new PageProgress(target.Progress, runtime.Progress),
        };
    }

    // Without progress: the export of one slide is one step of the conversion.
    internal static ExportRuntimeOptions Quiet(ExportRuntimeOptions runtime, DispatchTarget target, ConvertOptions options)
    {
        return runtime with
        {
            Diagnostics = runtime.Diagnostics is { } sink ? DiagnosticsSinks.Composite(sink, target.Sink) : target.Sink,
            MaxDegreeOfParallelism = Math.Max(runtime.MaxDegreeOfParallelism, options.MaxDegreeOfParallelism),
        };
    }

    internal static void Report(DispatchTarget target, int done, int count, int slideIndex)
    {
        target.Progress?.Report(new ProgressInfo(ProgressPhase.Exporting, (double)done / count, done, count, ProgressUnit.Pages, null, slideIndex));
    }

    // Not Progress<T>, which reports later and on another thread.
    private sealed class PageProgress(IProgress<ProgressInfo> to, IProgress<ExportProgress>? also) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            also?.Report(value);
            double fraction = value.PageCount == 0 ? 0 : Math.Clamp((double)value.PagesDone / value.PageCount, 0, 1);
            to.Report(new ProgressInfo(ProgressPhase.Exporting, fraction, value.PagesDone, value.PageCount, ProgressUnit.Pages));
        }
    }
}
