// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Export.Pdf.Transparency;

/// <summary>Writes a glyph run inside a raster island as text that is not painted (FR-PDF-097).</summary>
/// <param name="content">The content stream, outside any text object and in the space of the run.</param>
/// <param name="run">The glyph run.</param>
/// <param name="toPage">The matrix from the space of the run to the page.</param>
/// <param name="resources">The resources of the content stream.</param>
/// <returns>Whether text was written.</returns>
internal delegate bool IslandTextWriter(PdfContentWriter content, GlyphRun run, Matrix3x2 toPage, PdfResourceScope resources);

/// <summary>The settings of a <see cref="RasterIslandWriter"/>.</summary>
internal sealed record RasterIslandWriterSettings
{
    /// <summary>The lowest resolution that <see cref="Dpi"/> accepts (IR-PDF-002).</summary>
    public const float MinimumDpi = 72f;

    /// <summary>The highest resolution that <see cref="Dpi"/> accepts (IR-PDF-002).</summary>
    public const float MaximumDpi = 1200f;

    /// <summary>Gets the settings that use every default.</summary>
    public static RasterIslandWriterSettings Default { get; } = new();

    /// <summary>
    /// Gets <c>RasterIslandDpi</c>: the resolution of the islands in dots per inch of page space, 72 to 1,200, or <see langword="null"/> to render
    /// each island at the resolution that the planner asked for (<see cref="IslandImageResource.RequestedDpi"/>).
    /// </summary>
    public float? Dpi { get; init; }

    /// <summary>Gets the most pixels that one island may have, the raster-island limit of spec 05; at least <see cref="IslandResolution.MinimumPixelLimit"/>.</summary>
    public long PixelLimit { get; init; } = ResourceLimits.Server.MaxRasterIslandPixels;

    /// <summary>Gets a value that tells whether islands must be opaque and have no soft mask, as in PDF/A-1 (spec 27 section 6.17 step 5).</summary>
    public bool Opaque { get; init; }

    /// <summary>Gets <c>InvisibleTextOverIslands</c>: whether glyph runs inside an island are written over it with text rendering mode 3 (FR-PDF-097).</summary>
    public bool InvisibleText { get; init; } = true;

    /// <summary>Gets the reporter of <c>PS2710</c>, or <see langword="null"/> to report nothing.</summary>
    public DiagnosticsReporter? Diagnostics { get; init; }
}

/// <summary>
/// Draws raster islands (spec 27 section 6.17, FR-PDF-096, FR-PDF-097, FR-PDF-100, FR-PDF-103, RR-PDF-009): the <c>DrawImage</c> commands that
/// the shared planner made of the constructs PDF cannot express (effects, composite operators, shape and sweep gradients, and the
/// transparency of PDF/A-1) name an <see cref="IslandImageResource"/>; the writer renders it with an <see cref="IRasterIslandRenderer"/>,
/// writes the pixels as an image XObject with a soft mask and draws it where the construct was.
/// </summary>
/// <remarks>
/// <para>
/// <b>Bounds and resolution.</b> The planner confines the island to the layer bounds within the clip and the page, effect extents included,
/// and snaps them to the pixel grid (<see cref="IslandBounds"/>, FR-DLS-071). The writer renders the island at <c>RasterIslandDpi</c>
/// (<see cref="RasterIslandWriterSettings.Dpi"/>, or the resolution that the planner asked for when it is not set), lowered proportionally
/// so that the island has no more pixels than the raster-island limit (<see cref="IslandResolution.Choose"/>); an island whose resolution is
/// below the wanted one, lowered here or by the planner, is reported as <c>PS2710</c> (info, FR-PDF-103).
/// </para>
/// <para>
/// <b>Pixels.</b> The renderer returns premultiplied RGBA; PDF images are not premultiplied, so each color is divided by its alpha (rounded,
/// and 0 where the alpha is 0) and written as an 8-bit DeviceRGB image, and the alpha as an 8-bit DeviceGray <c>/SMask</c> image, both
/// Flate compressed (FR-PDF-096). An island whose alpha is 255 everywhere gets no soft mask; an island with no visible pixel draws nothing.
/// Under PDF/A-1 (<see cref="RasterIslandWriterSettings.Opaque"/>) an island must be opaque: the flattening of section 6.7, which renders
/// the backdrop into the island, is T27.15.03, and an island with transparency throws <see cref="NotSupportedException"/> until then.
/// </para>
/// <para>
/// <b>Sharing (FR-PDF-100).</b> Images are keyed by the SHA-256 hash of their size and pixels: an island with the same pixels as an earlier
/// one, on this page or any other (a shadow of a layout shape on every slide), draws the image object written for the first one. An image
/// with a soft mask is marked as transparency in the <see cref="PageTransparencyTracker"/>, so pages that draw it get their page group
/// (FR-PDF-098).
/// </para>
/// <para>
/// <b>Placement.</b> The command maps the unit square to the bounds of the request in the space of the content; the writer maps it to the
/// placement that the renderer returned instead (the same rectangle unless the resolution changed) and applies the image-space flip of
/// section 6.4: <c>q</c> <c>F × unit-to-placement × page-to-local</c> <c>cm /Imn Do Q</c>.
/// </para>
/// <para>
/// <b>Invisible text (FR-PDF-097).</b> When <see cref="RasterIslandWriterSettings.InvisibleText"/> is set, every glyph run among the commands of the
/// island (sub-lists included) goes to <see cref="TextWriter"/>, which writes it with rendering mode 3 where it is, so the text can be found and copied.
/// </para>
/// <para>An instance writes top-level objects, so no other object may be open when it draws. It is not thread-safe.</para>
/// </remarks>
internal sealed class RasterIslandWriter
{
    private const int HeaderLength = 9;

    // The bytes of color samples that are in memory at once.
    private const int BlockLength = 65536;

    // The most pixels of a side of an island that is not cut at the page; the placement, in single precision, still finds its pixels.
    private const float MaxSide = 32_768f;

    private static readonly Matrix3x2 s_imageFlip = new(1f, 0f, 0f, -1f, 0f, 1f);

    private readonly PdfObjectWriter _objects;
    private readonly PdfStreamWriter _streams;
    private readonly IRasterIslandRenderer _renderer;
    private readonly RasterIslandWriterSettings _settings;
    private readonly PageTransparencyTracker? _transparency;
    private readonly Dictionary<string, int> _images = new(StringComparer.Ordinal);

    /// <summary>Creates a writer.</summary>
    /// <param name="objects">The object layer that numbers the images.</param>
    /// <param name="streams">The stream writer that writes them.</param>
    /// <param name="renderer">The renderer of the islands.</param>
    /// <param name="settings">The settings, or <see langword="null"/> for <see cref="RasterIslandWriterSettings.Default"/>.</param>
    /// <param name="transparency">The tracker that learns which images have a soft mask, or <see langword="null"/> when no page group is wanted.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/>, <paramref name="streams"/> or <paramref name="renderer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The resolution is outside 72 to 1,200, or the pixel limit is below <see cref="IslandResolution.MinimumPixelLimit"/>.</exception>
    public RasterIslandWriter(
        PdfObjectWriter objects,
        PdfStreamWriter streams,
        IRasterIslandRenderer renderer,
        RasterIslandWriterSettings? settings = null,
        PageTransparencyTracker? transparency = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(renderer);
        settings ??= RasterIslandWriterSettings.Default;
        if (settings.Dpi is { } dpi && !(dpi >= RasterIslandWriterSettings.MinimumDpi && dpi <= RasterIslandWriterSettings.MaximumDpi))
        {
            throw new ArgumentOutOfRangeException(nameof(settings), dpi, "RasterIslandDpi must be 72 to 1200.");
        }

        if (settings.PixelLimit < IslandResolution.MinimumPixelLimit)
        {
            throw new ArgumentOutOfRangeException(
                nameof(settings),
                settings.PixelLimit,
                string.Create(CultureInfo.InvariantCulture, $"The raster-island pixel limit must be at least {IslandResolution.MinimumPixelLimit}."));
        }

        _objects = objects;
        _streams = streams;
        _renderer = renderer;
        _settings = settings;
        _transparency = transparency;
    }

    /// <summary>Gets or sets the writer of invisible text (FR-PDF-097), or <see langword="null"/> to write none.</summary>
    public IslandTextWriter? TextWriter { get; set; }

    /// <summary>Gets or sets the index of the page being written, for the location of <c>PS2710</c>.</summary>
    public int PageIndex { get; set; }

    /// <summary>Gets or sets the writer of the pictures of the document, which every emitter that is given this writer uses.</summary>
    public Images.PdfPictureWriter? Images { get; set; }

    /// <summary>Gets the pixels of the islands drawn so far.</summary>
    public long PixelCount { get; private set; }

    /// <summary>Gets the number of islands drawn so far.</summary>
    public int IslandCount { get; private set; }

    /// <summary>Gets the number of distinct image XObjects written for islands so far (soft masks not counted).</summary>
    public int ImageCount { get; private set; }

    /// <summary>Gets the number of islands whose resolution is below the wanted one (<c>PS2710</c>).</summary>
    public int ReducedCount { get; private set; }

    /// <summary>Gets the number of glyph runs written as invisible text so far.</summary>
    public int InvisibleRunCount { get; private set; }

    /// <summary>Gets the resolution in dots per inch at which an island is rendered: <c>RasterIslandDpi</c> or the planner's, lowered to the pixel limit.</summary>
    /// <param name="island">The island.</param>
    /// <returns>The resolution, and the one that was wanted before the pixel limit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="island"/> is <see langword="null"/>.</exception>
    public IslandResolution ResolutionOf(IslandImageResource island)
    {
        ArgumentNullException.ThrowIfNull(island);
        float wanted = _settings.Dpi ?? island.RequestedDpi;
        if (wanted == island.RequestedDpi && island.PixelSize.PixelCount <= _settings.PixelLimit)
        {
            // The planner chose this resolution for the same wish under its own limit, which this one does not undercut.
            return new IslandResolution(island.Dpi, wanted, island.PixelSize);
        }

        return IslandResolution.Choose(island.Bounds, wanted, _settings.PixelLimit);
    }

    /// <summary>
    /// Draws one island: renders it, writes or reuses its image, and writes <c>q cm /Imn Do Q</c> in the content, followed by the invisible text
    /// of its glyph runs.
    /// </summary>
    /// <param name="content">The content stream, outside any text object.</param>
    /// <param name="island">The image resource of the <c>DrawImage</c> command.</param>
    /// <param name="transform">The matrix of the command, which maps the unit square to the bounds of the island in the current space.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="ct">Passed to the renderer.</param>
    /// <returns><see langword="false"/>, with nothing written to the content, when the <c>q</c> would exceed the nesting limit of the profile.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/>, <paramref name="island"/> or <paramref name="resources"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The renderer returned pixels that do not fit their size.</exception>
    /// <exception cref="NotSupportedException">The island has transparency and the profile is PDF/A-1, whose flattening is T27.15.03.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    /// <exception cref="DiagnosticAbortedException">The <c>PS2710</c> diagnostic aborted the export.</exception>
    public bool TryDraw(PdfContentWriter content, IslandImageResource island, Matrix3x2 transform, PdfResourceScope resources, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(island);
        ArgumentNullException.ThrowIfNull(resources);
        ct.ThrowIfCancellationRequested();

        IslandResolution resolution = ResolutionOf(island);
        if (resolution.PixelSize.IsEmpty)
        {
            return true;
        }

        IslandRequest request = island.Request;
        if (resolution.Dpi != request.Dpi)
        {
            request = request.SubListId is { } subList
                ? IslandRequest.ForSubList(request.Page, subList, request.Bounds, resolution.Dpi, request.Background)
                : IslandRequest.ForCommandRange(request.Page, request.FirstCommand, request.CommandCount, request.Bounds, resolution.Dpi, request.Background);
        }

        if (resolution.IsReduced)
        {
            ReducedCount++;
            ReportReduced(resolution);
        }

        // The command maps the unit square to the bounds of the island in page space, seen from the current space: m = unit-to-bounds × page-to-local.
        RectangleF bounds = island.Bounds;
        Matrix3x2 boundsToUnit = new(1f / bounds.Width, 0f, 0f, 1f / bounds.Height, -bounds.X / bounds.Width, -bounds.Y / bounds.Height);
        Matrix3x2 pageToLocal = boundsToUnit * transform;
        if (!TryDrawPixels(content, request, pageToLocal, resources, ct, out bool drawn))
        {
            return false;
        }

        if (!drawn)
        {
            return true;
        }

        IslandCount++;
        PixelCount += resolution.PixelSize.PixelCount;

        // An island without capabilities comes from a profile, which writes its text itself (T27.15.03).
        return !_settings.InvisibleText || TextWriter is null || island.Capabilities == BackendCapabilities.None || TryWriteInvisibleText(content, island.Request, pageToLocal, resources);
    }

    /// <summary>Draws the commands of a request as pixels, without text over them.</summary>
    /// <param name="content">The content stream, outside any text object.</param>
    /// <param name="request">The commands, at the wanted resolution.</param>
    /// <param name="pageToLocal">The matrix from the page of the request to the current space.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="ct">Passed to the renderer.</param>
    /// <returns><see langword="false"/>, with nothing written to the content, when the <c>q</c> would exceed the nesting limit of the profile.</returns>
    public bool TryDrawRequest(PdfContentWriter content, IslandRequest request, Matrix3x2 pageToLocal, PdfResourceScope resources, CancellationToken ct)
    {
        // The island of a fill or stroke in shared content is not cut at the page, so it can be long and thin and still within the pixel limit.
        float wanted = _settings.Dpi ?? request.Dpi;
        float fitting = MathF.Min(wanted, MaxSide * 72f / MathF.Max(request.Bounds.Width, request.Bounds.Height));
        IslandResolution resolution = IslandResolution.Choose(request.Bounds, fitting, _settings.PixelLimit) with { RequestedDpi = wanted };
        if (resolution.PixelSize.IsEmpty)
        {
            return true;
        }

        if (resolution.IsReduced)
        {
            ReducedCount++;
            ReportReduced(resolution);
        }

        var sized = IslandRequest.ForCommandRange(request.Page, request.FirstCommand, request.CommandCount, request.Bounds, resolution.Dpi, request.Background);
        if (!TryDrawPixels(content, sized, pageToLocal, resources, ct, out bool drawn))
        {
            return false;
        }

        if (drawn)
        {
            IslandCount++;
            PixelCount += resolution.PixelSize.PixelCount;
        }

        return true;
    }

    // Renders a request, writes or reuses its image and draws it; an island without a visible pixel draws nothing.
    private bool TryDrawPixels(PdfContentWriter content, IslandRequest request, Matrix3x2 pageToLocal, PdfResourceScope resources, CancellationToken ct, out bool drawn)
    {
        drawn = false;
        int number;
        RectangleF placement;
        using (RasterIsland raster = _renderer.Render(request, ct))
        {
            placement = raster.Placement;
            if (!TryWriteImage(raster.Image.Pixels, raster.PixelSize, raster.Image.Stride, out number, out bool isNew))
            {
                return true;
            }

            ImageCount += isNew ? 1 : 0;
        }

        Matrix3x2 unitToPlacement = new(placement.Width, 0f, 0f, placement.Height, placement.X, placement.Y);
        if (!content.TryPushTransform(s_imageFlip * unitToPlacement * pageToLocal))
        {
            return false;
        }

        WriteName(content, resources.Use(PdfResourceKind.Image, number));
        content.WriteOperator("Do"u8);
        content.PopTransform();
        drawn = true;
        return true;
    }

    /// <summary>Finds the glyph runs among the commands of an island request, with the matrix that maps the space of each run to page space.</summary>
    /// <param name="request">The request of an island.</param>
    /// <returns>The runs in drawing order; sub-lists are entered up to <see cref="PdfPageEmitter.MaxSubListDepth"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    public static List<(GlyphRun Run, Matrix3x2 ToPage)> FindGlyphRuns(IslandRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        List<(GlyphRun, Matrix3x2)> runs = [];
        Matrix3x2 start = request.SubListId is null ? TransformAt(request.Page, request.FirstCommand) : Matrix3x2.Identity;
        Collect(request.Page, request.Commands, request.Payloads, start, 0, runs);
        return runs;
    }

    // The transform in effect at a command of the page: the PushTransform scopes that are open there.
    private static Matrix3x2 TransformAt(DisplayList page, int index)
    {
        ReadOnlySpan<Command> commands = page.Commands;
        CommandPayloads payloads = page.Payloads;
        Stack<Matrix3x2> saved = new();
        Matrix3x2 current = Matrix3x2.Identity;
        for (int i = 0; i < index; i++)
        {
            switch (commands[i].Opcode)
            {
                case Opcode.PushTransform:
                    saved.Push(current);
                    current = commands[i].AsPushTransform(payloads).Transform * current;
                    break;
                case Opcode.PopTransform:
                    if (saved.Count > 0)
                    {
                        current = saved.Pop();
                    }

                    break;
                default:
                    break;
            }
        }

        return current;
    }

    private static void Collect(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads, Matrix3x2 start, int depth, List<(GlyphRun, Matrix3x2)> runs)
    {
        Stack<Matrix3x2> saved = new();
        Matrix3x2 current = start;
        foreach (Command command in commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    saved.Push(current);
                    current = command.AsPushTransform(payloads).Transform * current;
                    break;
                case Opcode.PopTransform:
                    if (saved.Count > 0)
                    {
                        current = saved.Pop();
                    }

                    break;
                case Opcode.DrawGlyphRun:
                    if (page.Resources[command.AsDrawGlyphRun(payloads).GlyphRun] is GlyphRun run && run.GlyphCount > 0)
                    {
                        runs.Add((run, current));
                    }

                    break;
                case Opcode.DrawList:
                    if (depth < PdfPageEmitter.MaxSubListDepth)
                    {
                        DrawListView view = command.AsDrawList(payloads);
                        SubList subList = page.Resources.SubLists[view.SubList];
                        Collect(page, subList.Commands, subList.Payloads, view.Transform * current, depth + 1, runs);
                    }

                    break;
                default:
                    break;
            }
        }
    }

    private static void WriteName(PdfContentWriter content, string name)
    {
        // Resource names are a few ASCII letters and digits (FR-PDF-031).
        Span<byte> bytes = stackalloc byte[32];
        content.WriteNameOperand(bytes[..Encoding.ASCII.GetBytes(name, bytes)]);
    }

    private void ReportReduced(IslandResolution resolution)
    {
        DiagnosticsReporter? reporter = _settings.Diagnostics;
        if (reporter is null)
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.RasterIslandResolutionReducedToPixel;
        if (reporter.IsEnabled(descriptor))
        {
            string page = PageIndex.ToString(CultureInfo.InvariantCulture);
            ReadOnlySpan<KeyValuePair<string, string>> arguments =
            [
                new KeyValuePair<string, string>("page", page),
                new KeyValuePair<string, string>("requestedDpi", resolution.RequestedDpi.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("dpi", resolution.Dpi.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("width", resolution.PixelSize.Width.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("height", resolution.PixelSize.Height.ToString(CultureInfo.InvariantCulture)),
            ];
            reporter.Report(descriptor, new DiagnosticLocation(PageIndex: PageIndex), arguments);
        }

        reporter.ThrowIfAborted();
    }

    /// <summary>Un-premultiplies pixels and finds or writes their image XObject.</summary>
    /// <param name="pixels">Premultiplied RGBA8 pixels.</param>
    /// <param name="size">The size in pixels.</param>
    /// <param name="stride">The bytes from one row to the next.</param>
    /// <param name="number">The object number of the image.</param>
    /// <param name="isNew">Whether the image was written now; an image with the same pixels is written once.</param>
    /// <returns><see langword="false"/> when no pixel is visible, and nothing was written.</returns>
    internal bool TryWriteImage(ReadOnlySpan<byte> pixels, Size2I size, int stride, out int number, out bool isNew)
    {
        number = 0;
        isNew = false;
        int width = size.Width;
        int height = size.Height;
        if (width <= 0 || height <= 0)
        {
            return false;
        }

        long count = (long)width * height;
        if (count * 3 > Array.MaxLength || stride < 4L * width || pixels.Length < ((long)stride * (height - 1)) + (4L * width))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The image of {width} x {height} pixels with a stride of {stride} bytes does not fit its {pixels.Length} bytes or a PDF image."),
                nameof(pixels));
        }

        (byte minimum, byte maximum) = AlphaRange(pixels, width, height, stride);
        if (maximum == 0)
        {
            return false;
        }

        // An island of PDF/A-1 shows the whole page there (FR-PDF-102); a page without a background is white.
        bool masked = minimum < byte.MaxValue && !_settings.Opaque;
        int blockRows = Math.Clamp(BlockLength / (3 * width), 1, height);
        byte[] color = ArrayPool<byte>.Shared.Rent(3 * width * blockRows);
        byte[] alpha = ArrayPool<byte>.Shared.Rent(width * blockRows);
        try
        {
            IslandSamples samples = new(pixels, width, height, stride, blockRows, !masked && minimum < byte.MaxValue, color, alpha);
            string key = Hash(samples, masked);
            if (_images.TryGetValue(key, out number))
            {
                return true;
            }

            // FR-PDF-022: numbered at first reference, the image before the soft mask it names.
            number = _objects.AllocateObjectNumber();
            int mask = masked ? _objects.AllocateObjectNumber() : 0;
            _ = _streams.WriteFlate(number, samples, static (stream, state) => state.WriteColor(stream), new ImageEntries(width, height, false, mask), WriteImageEntries);
            if (masked)
            {
                _ = _streams.WriteFlate(mask, samples, static (stream, state) => state.WriteAlpha(stream), new ImageEntries(width, height, true, 0), WriteImageEntries);

                // FR-PDF-098: an image with a soft mask is transparency.
                _transparency?.MarkTransparent(number);
            }

            _images.Add(key, number);
            isNew = true;
            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(color);
            ArrayPool<byte>.Shared.Return(alpha);
        }
    }

    // The smallest and the largest alpha.
    private static (byte Minimum, byte Maximum) AlphaRange(ReadOnlySpan<byte> pixels, int width, int height, int stride)
    {
        byte minimum = byte.MaxValue;
        byte maximum = 0;
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = pixels.Slice(y * stride, 4 * width);
            for (int i = 3; i < row.Length; i += 4)
            {
                minimum = Math.Min(minimum, row[i]);
                maximum = Math.Max(maximum, row[i]);
            }
        }

        return (minimum, maximum);
    }

    private static void CompositeOnWhite(Span<byte> color, ReadOnlySpan<byte> alpha)
    {
        for (int i = 0; i < color.Length; i++)
        {
            int a = alpha[i / 3];
            color[i] = (byte)(((color[i] * a) + (255 * (255 - a)) + 127) / 255);
        }
    }

    // Premultiplied RGBA to straight RGB and alpha: c' = round(c × 255 / a), 0 where a is 0. Returns the smallest and largest alpha.
    internal static (byte Minimum, byte Maximum) Unpremultiply(ReadOnlySpan<byte> pixels, int width, int height, int stride, Span<byte> color, Span<byte> alpha)
    {
        byte minimum = byte.MaxValue;
        byte maximum = 0;
        int target = 0;
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = pixels.Slice(y * stride, 4 * width);
            for (int x = 0; x < width; x++)
            {
                int a = row[(4 * x) + 3];
                alpha[(y * width) + x] = (byte)a;
                minimum = Math.Min(minimum, (byte)a);
                maximum = Math.Max(maximum, (byte)a);
                for (int channel = 0; channel < 3; channel++)
                {
                    int c = row[(4 * x) + channel];
                    color[target++] = a switch
                    {
                        0 => 0,
                        255 => (byte)c,
                        _ => (byte)Math.Min(255, ((c * 255) + (a / 2)) / a),
                    };
                }
            }
        }

        return (minimum, maximum);
    }

    // The key of an image: SHA-256 of its size, whether it has a mask, its color samples and (with a mask) its alpha samples.
    private static string Hash(in IslandSamples samples, bool masked)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> header = stackalloc byte[HeaderLength];
        BinaryPrimitives.WriteInt32BigEndian(header, samples.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], samples.Height);
        header[8] = masked ? (byte)1 : (byte)0;
        hash.AppendData(header);
        for (int y = 0; y < samples.Height; y += samples.BlockRows)
        {
            samples.Read(y, out ReadOnlySpan<byte> color, out ReadOnlySpan<byte> alpha);
            hash.AppendData(color);
            if (masked)
            {
                hash.AppendData(alpha);
            }
        }

        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        _ = hash.GetHashAndReset(digest);
        return Convert.ToHexString(digest);
    }

    // ISO 32000-2 Tables 87 and 145: an 8-bit DeviceRGB image with its soft mask, or the 8-bit DeviceGray soft mask itself.
    private static void WriteImageEntries(PdfValueWriter values, ImageEntries image)
    {
        values.WriteName("Type"u8);
        values.WriteName("XObject"u8);
        values.WriteName("Subtype"u8);
        values.WriteName("Image"u8);
        values.WriteName("Width"u8);
        values.WriteInteger(image.Width);
        values.WriteName("Height"u8);
        values.WriteInteger(image.Height);
        values.WriteName("ColorSpace"u8);
        values.WriteName(image.IsMask ? "DeviceGray"u8 : "DeviceRGB"u8);
        values.WriteName("BitsPerComponent"u8);
        values.WriteInteger(8);
        if (image.Mask != 0)
        {
            values.WriteName("SMask"u8);
            values.WriteReference(image.Mask);
        }
    }

    // FR-PDF-097: each run in its own space, which the content writer opens only when text is written.
    private bool TryWriteInvisibleText(PdfContentWriter content, IslandRequest request, Matrix3x2 pageToLocal, PdfResourceScope resources)
    {
        foreach ((GlyphRun run, Matrix3x2 toPage) in FindGlyphRuns(request))
        {
            if (!content.TryPushTransform(toPage * pageToLocal))
            {
                return false;
            }

            InvisibleRunCount += TextWriter!(content, run, toPage, resources) ? 1 : 0;
            content.PopTransform();
        }

        return true;
    }

    private readonly record struct ImageEntries(int Width, int Height, bool IsMask, int Mask);

    // The samples of an island, some rows at a time: a page of 300 DPI has 25 MB of them, which are never in memory together (NFR-PDF-006).
    private readonly ref struct IslandSamples(ReadOnlySpan<byte> pixels, int width, int height, int stride, int blockRows, bool onWhite, Span<byte> color, Span<byte> alpha)
    {
        private readonly ReadOnlySpan<byte> _pixels = pixels;
        private readonly Span<byte> _color = color;
        private readonly Span<byte> _alpha = alpha;
        private readonly int _stride = stride;
        private readonly bool _onWhite = onWhite;

        public int Width { get; } = width;

        public int Height { get; } = height;

        public int BlockRows { get; } = blockRows;

        // Gives the color and alpha samples of the rows from y on; the next call overwrites them.
        public void Read(int y, out ReadOnlySpan<byte> color, out ReadOnlySpan<byte> alpha)
        {
            int rows = Math.Min(BlockRows, Height - y);
            Span<byte> straight = _color[..(3 * Width * rows)];
            Span<byte> opacity = _alpha[..(Width * rows)];
            _ = Unpremultiply(_pixels[(y * _stride)..], Width, rows, _stride, straight, opacity);
            if (_onWhite)
            {
                CompositeOnWhite(straight, opacity);
            }

            color = straight;
            alpha = opacity;
        }

        public void WriteColor(Stream stream)
        {
            for (int y = 0; y < Height; y += BlockRows)
            {
                Read(y, out ReadOnlySpan<byte> color, out _);
                stream.Write(color);
            }
        }

        public void WriteAlpha(Stream stream)
        {
            for (int y = 0; y < Height; y += BlockRows)
            {
                Read(y, out _, out ReadOnlySpan<byte> alpha);
                stream.Write(alpha);
            }
        }
    }
}
