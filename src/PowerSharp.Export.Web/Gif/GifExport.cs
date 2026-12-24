// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>The result of <see cref="GifExport.SaveAsGif"/>.</summary>
/// <param name="Summary">The number of slides, the bytes and the diagnostics.</param>
/// <param name="FrameCount">The number of images in the file. Frames that look like the one before are not in it when the frames are optimized.</param>
/// <param name="TotalDuration">How long the file plays once: that of the show, rounded to a hundredth of a second.</param>
public sealed record GifExportResult(ExportSummary Summary, int FrameCount, TimeSpan TotalDuration);

/// <summary>The export of a show of slides as an animated GIF file with its transitions and times (spec 30 section 4.15).</summary>
/// <remarks>
/// The frames are those of <see cref="FrameGenerator"/>. A frame is written as soon as the time of the next one is known, so the export needs memory for two frames and not for the show. The same presentation and options give the same
/// bytes.
/// </remarks>
/// <example>
/// <code>
/// using FileStream file = File.Create("deck.gif");
/// presentation.SaveAsGif(file, new GifExportOptions { FrameSize = new PixelSize(640, 360) });
/// </code>
/// </example>
public static class GifExport
{
    // The default of ResourceLimits.MaxExportBytes of spec 30 section 8, which ResourceLimits does not have yet.
    internal const long MaxFileBytes = 256L * 1024 * 1024;

    /// <summary>Writes a show as an animated GIF file.</summary>
    /// <param name="presentation">The presentation. It is not changed.</param>
    /// <param name="output">Receives the file. It need not be seekable and is not closed. When the export fails after its start, it holds a part of the file.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="GifExportOptions"/>.</param>
    /// <param name="ct">The token that cancels the export between two frames and while one is drawn or written.</param>
    /// <returns>The summary, the number of frames and the duration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is not valid, or the stream cannot be written.</exception>
    /// <exception cref="PowerSharpException">The show has more than 100,000 frames (<c>PS3020</c>). Nothing was written.</exception>
    /// <exception cref="WebExportException">No slide is selected (<c>PS3021</c>), the presentation changed during the export (<c>PS3001</c>), or the file would be larger than 256 MiB (<c>PS3019</c>).</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static GifExportResult SaveAsGif(this Presentation presentation, Stream output, GifExportOptions? options = null, CancellationToken ct = default)
    {
        return Save(presentation, output, options, MaxFileBytes, ct);
    }

    /// <summary>The export with a limit of the caller; the seam of the tests.</summary>
    internal static GifExportResult Save(Presentation presentation, Stream output, GifExportOptions? options, long maxBytes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        GifExportOptions used = options ?? new GifExportOptions();
        used.Validate();
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written.", nameof(output));
        }

        var collected = new CollectingDiagnosticsSink();
        IDiagnosticsSink sink = CreateSink(collected, used);
        var reporter = new DiagnosticsReporter(sink);
        PixelSize size = GifFramePlanner.GetFrameSize(presentation, used);
        FrameGenerationOptions generation = GifFramePlanner.ToFrameOptions(used) with { FrameSize = size, Rendering = used.Rendering with { Diagnostics = sink } };
        string[] slides = [.. FrameGenerator.GetSlides(presentation, generation).Select(static slide => AgentInterface.ElementRef.Of(slide).ToString())];
        if (slides.Length == 0)
        {
            WebExportException.Throw(reporter, DiagnosticDescriptors.SelectionProducesNoPages4, "The presentation has no slide to export.");
        }

        long version = presentation.Version;
        var quantizer = new GifQuantizer(used.Palette, used.Dither);
        byte[]? table = null;
        if (used.Palette == GifPalette.Global)
        {
            using IEnumerator<RenderedFrame> first = FrameGenerator.Generate(presentation, generation, ct).GetEnumerator();
            while (FramesExport.MoveNext(first, reporter))
            {
                using RenderedFrame frame = first.Current;
                quantizer.Collect(frame.Image!, ct);
            }

            table = GifAnimationWriter.CreateTable(quantizer.Complete(), spare: 1);
            if (presentation.Version != version)
            {
                WebExportException.Throw(reporter, DiagnosticDescriptors.PresentationChangedDuringExport2, "The export was abandoned.");
            }

            // The second pass has nothing new to report.
            generation = generation with { Rendering = generation.Rendering with { Diagnostics = null } };
        }

        using var writer = new GifAnimationWriter(output, size, used.LoopCount, table);
        var planner = new GifFramePlanner();
        using GifFrameOptimizer? optimizer = used.OptimizeFrames ? new GifFrameOptimizer(size.Width, size.Height) : null;
        long pending = -1;
        int slide = 0;
        using (IEnumerator<RenderedFrame> frames = FrameGenerator.Generate(presentation, generation, ct).GetEnumerator())
        {
            while (FramesExport.MoveNext(frames, reporter))
            {
                using RenderedFrame frame = frames.Current;
                long start = planner.Next(frame.Time, frame.Duration);
                for (string reference = frame.Slide.ToString(); slides[slide] != reference; slide++)
                {
                    used.Runtime.Progress?.Report(new ExportProgress(slide + 1, slides.Length, ExportProgress.WritePhase));
                }

                if (optimizer is not null && pending >= 0 && frame.SameAsPrevious)
                {
                    continue;
                }

                using IndexedImage indexed = quantizer.Reduce(frame.Image!, ct);
                byte[] colors = table ?? GifAnimationWriter.CreateTable(indexed.Palette.Span, optimizer is null ? 0 : 1);
                if (optimizer is null)
                {
                    Commit(start);
                    writer.Add(indexed.Indices, default, colors, -1, GifDisposal.None, ct);
                }
                else if (optimizer.Reduce(indexed) is { } part)
                {
                    using RasterImage indices = part.Indices;
                    Commit(start);
                    writer.Add(indices, part.Offset, colors, part.HasUnchanged ? indexed.PaletteCount : -1, GifDisposal.Keep, ct);
                }
                else
                {
                    continue;
                }

                pending = start;
                if (writer.Length > maxBytes)
                {
                    WebExportException.Throw(reporter, DiagnosticDescriptors.GIFOutputExceedsMaxExportBytes, "Use a smaller frame, fewer frames per second or fewer slides.");
                }
            }
        }

        Commit(planner.End);
        writer.Complete();
        for (; slide < slides.Length; slide++)
        {
            used.Runtime.Progress?.Report(new ExportProgress(slide + 1, slides.Length, ExportProgress.WritePhase));
        }

        return new GifExportResult(new ExportSummary("gif", slides.Length, writer.Written, [.. collected.Diagnostics]), writer.FrameCount, TimeSpan.FromMilliseconds(planner.End * 10));

        void Commit(long next)
        {
            if (pending >= 0)
            {
                writer.Commit(next - pending, ct);
            }
        }
    }

    private static IDiagnosticsSink CreateSink(CollectingDiagnosticsSink collected, GifExportOptions options)
    {
        IDiagnosticsSink?[] sinks = [collected, options.Runtime.Diagnostics, ReferenceEquals(options.Rendering.Diagnostics, options.Runtime.Diagnostics) ? null : options.Rendering.Diagnostics];
        return DiagnosticsSinks.Composite([.. sinks.OfType<IDiagnosticsSink>()]);
    }
}
