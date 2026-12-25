// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PowerSharp.Conversion.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Conversion;

/// <summary>
/// The text of a PPTX package read without building the model: the supplier of the fast path of <see cref="PresentationText"/>
/// (spec 34 FR-LOW-127). <see cref="FastTextExtractor.Connected"/> is the one that reads chapter 21's text scanner.
/// </summary>
/// <param name="stream">The PPTX stream, at its start.</param>
/// <param name="options">The options; the supplier is called only when <see cref="FastTextExtractor.GetModelNeeds(TextExtractionOptions)"/> is <see cref="ModelNeeds.None"/> for them.</param>
/// <param name="load">The load options (password, limits, diagnostics), or <see langword="null"/> for the defaults.</param>
/// <returns>
/// The text, built with <see cref="PresentationText.Create(System.Collections.Generic.List{SlideText}, string?, bool)"/> so that it is normalized as the
/// model path normalizes it, or <see langword="null"/> when the supplier does not answer this input (not a PPTX package, an encrypted one, or a shape
/// whose text it cannot join as the model does). A supplier that returns <see langword="null"/> leaves the stream where it found it, so that the model
/// path can read it.
/// </returns>
internal delegate PresentationText? FastTextSource(Stream stream, TextExtractionOptions options, LoadOptions? load);

/// <summary>What of a <see cref="TextExtractionOptions"/> cannot be answered without the model, one flag per reason (FR-LOW-127).</summary>
[Flags]
internal enum ModelNeeds
{
    /// <summary>Nothing: the scanner can answer the options.</summary>
    None = 0,

    /// <summary>Reading order (spec 34 section 6.6) needs the effective page bounds of the shapes (chapter 09).</summary>
    ReadingOrder = 1,

    /// <summary>Chart text lives in the chart parts, which the scanner does not read.</summary>
    ChartText = 1 << 1,

    /// <summary>Master text needs the drawing check of FR-LOW-124 (which shapes of the master are drawn on the slide).</summary>
    MasterText = 1 << 2,

    /// <summary>Layout text needs the drawing check of FR-LOW-124.</summary>
    LayoutText = 1 << 3,

    /// <summary>Alternative text is the <c>descr</c> of the shape properties, which the scanner does not report.</summary>
    AltText = 1 << 4,

    /// <summary>SmartArt text lives in the diagram data parts, which the scanner does not read.</summary>
    SmartArt = 1 << 5,

    /// <summary>Table text is joined by row and column, which the scanner's items do not carry.</summary>
    Tables = 1 << 6,

    /// <summary>
    /// Comment text names the author of each comment, and the scanner reports the author by its id only (the authors parts are not read); the
    /// order of replies and the merge of legacy and modern comments are the model's.
    /// </summary>
    CommentText = 1 << 7,
}

/// <summary>
/// Decides whether <see cref="PresentationText"/> can read a PPTX stream or path with chapter 21's text scanner instead of the model, and
/// runs the scanner when it can (spec 34 FR-LOW-127); otherwise reports PS3406 and leaves the work to the model path.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rule.</b> The fast path is tried only when <see cref="TextExtractionOptions.AllowFastPath"/> is <see langword="true"/> and
/// <see cref="GetModelNeeds(TextExtractionOptions)"/> is <see cref="ModelNeeds.None"/>. The model needs are the options that the
/// specification names (reading order, chart text, the master and layout text with their drawing check) and the options whose text the
/// scanner cannot produce (alternative text, SmartArt, tables, comments), so that the fast path never returns anything that the model path
/// would not (TR-LOW-005). A table is left out, not read: <see cref="TextExtractionOptions.IncludeTables"/> set to <see langword="false"/> is
/// answered, set to <see langword="true"/> it needs the model. Leaving out hidden slides is answered, because the scanner reports the
/// <c>show</c> attribute of each slide. With the defaults of <see cref="TextExtractionOptions"/> the model is needed.
/// </para>
/// <para>
/// <b>Fallback.</b> Whenever <see cref="TextExtractionOptions.AllowFastPath"/> is <see langword="true"/> and the model path runs, for
/// whatever reason, PS3406 (info) is reported to the diagnostics of the load options, once, before the model is loaded. A caller that sets
/// <see cref="TextExtractionOptions.AllowFastPath"/> to <see langword="false"/> asked for the model and gets no diagnostic.
/// </para>
/// <para>
/// <b>The scanner.</b> <see cref="Connected"/> reads the package with <see cref="PptxTextScanner.ScanStream"/> and builds one <see cref="SlideText"/>
/// per slide with the rules of the model path: the items of a shape are its paragraphs, joined by LF with the empty ones kept, the shapes are
/// joined with <see cref="ShapeTextJoiner"/>, and the result is normalized by <see cref="PresentationText.Create"/>. The slide id of a slide whose
/// <c>p:sldId</c> has no usable id is the one the model gives it (<see cref="IdAllocator"/>: ids that are valid and first are kept, the others
/// receive one more than the largest, in list order). The scanner needs a stream that it can rewind, so that an input it declines reaches the model
/// path unread; a stream that cannot seek is declined.
/// </para>
/// </remarks>
internal static class FastTextExtractor
{
    /// <summary>Gets the supplier of the fast path: the one that reads chapter 21's text scanner.</summary>
    internal static FastTextSource? Connected { get; } = ScannerTextSource.Read;

    /// <summary>Tells what of the options the model must answer.</summary>
    /// <param name="options">The options.</param>
    /// <returns><see cref="ModelNeeds.None"/> when the scanner can answer the options; otherwise the reasons it cannot.</returns>
    internal static ModelNeeds GetModelNeeds(TextExtractionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ModelNeeds needs = ModelNeeds.None;
        needs |= options.Arrangement == TextArrangement.ReadingOrder ? ModelNeeds.ReadingOrder : ModelNeeds.None;
        needs |= options.IncludeChartText ? ModelNeeds.ChartText : ModelNeeds.None;
        needs |= options.IncludeMasterText ? ModelNeeds.MasterText : ModelNeeds.None;
        needs |= options.IncludeLayoutText ? ModelNeeds.LayoutText : ModelNeeds.None;
        needs |= options.IncludeAltText ? ModelNeeds.AltText : ModelNeeds.None;
        needs |= options.IncludeSmartArt ? ModelNeeds.SmartArt : ModelNeeds.None;
        needs |= options.IncludeTables ? ModelNeeds.Tables : ModelNeeds.None;
        needs |= options.IncludeComments ? ModelNeeds.CommentText : ModelNeeds.None;
        return needs;
    }

    /// <summary>Tries to extract the text of a stream with the fast path.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="options">The options.</param>
    /// <param name="load">The load options, or <see langword="null"/>.</param>
    /// <param name="source">The supplier to use, or <see langword="null"/> for <see cref="Connected"/>.</param>
    /// <returns>The text, or <see langword="null"/> when the fast path was not used; the model path must then run.</returns>
    internal static PresentationText? TryExtract(Stream stream, TextExtractionOptions options, LoadOptions? load, FastTextSource? source = null)
    {
        if (!options.AllowFastPath)
        {
            return null;
        }

        source ??= Connected;
        PresentationText? result = source is not null && GetModelNeeds(options) == ModelNeeds.None ? source(stream, options, load) : null;
        if (result is null)
        {
            ReportUnavailable(load);
        }

        return result;
    }

    /// <summary>Tries to extract the text of a file with the fast path.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The options.</param>
    /// <param name="load">The load options, or <see langword="null"/>.</param>
    /// <param name="source">The supplier to use, or <see langword="null"/> for <see cref="Connected"/>.</param>
    /// <returns>The text, or <see langword="null"/> when the fast path was not used; the model path must then run.</returns>
    internal static PresentationText? TryExtract(string path, TextExtractionOptions options, LoadOptions? load, FastTextSource? source = null)
    {
        if (!options.AllowFastPath)
        {
            return null;
        }

        source ??= Connected;
        if (source is null || GetModelNeeds(options) != ModelNeeds.None)
        {
            ReportUnavailable(load);
            return null;
        }

        // The file is opened here, and only when the scanner will read it; the model path opens it again when the supplier declines.
        PresentationText? result;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, FileOptions.SequentialScan))
        {
            result = source(stream, options, load);
        }

        if (result is null)
        {
            ReportUnavailable(load);
        }

        return result;
    }

    // PS3406: the fast path was not used. The reporter belongs to this call, as the one of Presentation.Load belongs to the load.
    private static void ReportUnavailable(LoadOptions? load)
    {
        DiagnosticsReporter reporter = (load?.Diagnostics ?? DiagnosticsOptions.Default).CreateReporter();
        if (reporter.IsEnabled(DiagnosticDescriptors.TextFastPathUnavailable))
        {
            reporter.Report(DiagnosticDescriptors.TextFastPathUnavailable);
        }

        _ = reporter.Complete();
        reporter.ThrowIfAborted();
    }
}

/// <summary>
/// The supplier of the fast path that reads chapter 21's text scanner (<see cref="PptxTextScanner"/>) and rebuilds the <see cref="SlideText"/> of
/// the model path from its items (spec 34 FR-LOW-127, spec 21 section 6.12).
/// </summary>
/// <remarks>
/// It answers only options for which <see cref="FastTextExtractor.GetModelNeeds(TextExtractionOptions)"/> is <see cref="ModelNeeds.None"/>, so the
/// master, layout and comment texts of every slide are empty, tables are not read and the arrangement is document order.
/// </remarks>
internal static class ScannerTextSource
{
    /// <summary>Reads the text of a PPTX stream with the scanner.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="options">The options.</param>
    /// <param name="load">The load options, or <see langword="null"/>.</param>
    /// <returns>The text; <see langword="null"/> (with the stream where it was) when the input is not one that the scanner answers.</returns>
    internal static PresentationText? Read(Stream stream, TextExtractionOptions options, LoadOptions? load)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);

        // A stream that cannot be rewound would be consumed by a scan that is then declined, and the model path could not read it.
        if (!stream.CanSeek)
        {
            return null;
        }

        long start = stream.Position;
        var scanOptions = new PptxTextScanOptions(IncludeNotes: options.IncludeNotes, IncludeComments: options.IncludeComments);
        PptxTextScan? scan = PptxTextScanner.ScanStream(stream, load, scanOptions);
        List<SlideText>? slides = scan is null ? null : Assemble(scan, options);
        if (scan is null || slides is null)
        {
            stream.Position = start;
            return null;
        }

        return PresentationText.Create(slides, scan.Title, options.NormalizeToNfc);
    }

    // One SlideText per slide of the scan, hidden slides left out when the options say so; null when a shape cannot be joined as the model does.
    private static List<SlideText>? Assemble(PptxTextScan scan, TextExtractionOptions options)
    {
        IReadOnlyList<ScannedSlide> facts = scan.Slides;
        IReadOnlyList<ScannedText> items = scan.Items;
        uint[] ids = ResolveSlideIds(facts);
        var slides = new List<SlideText>(facts.Count);
        var shape = new StringBuilder();
        int cursor = 0;
        for (int k = 0; k < facts.Count; k++)
        {
            ScannedSlide fact = facts[k];
            int slideStart = cursor;
            cursor = SkipPart(items, cursor, k, PartKind.Slide);
            int notesStart = cursor;
            cursor = SkipPart(items, cursor, k, PartKind.NotesSlide);
            int end = cursor;
            if (end < items.Count && items[end].SlideIndex == k)
            {
                // Comments are scanned only when the options ask for them, which they cannot here.
                return null;
            }

            if (fact.Hidden && !options.IncludeHidden)
            {
                continue;
            }

            string? text = TextOf(items, slideStart, notesStart, shape);
            string? notes = TextOf(items, notesStart, end, shape);
            if (text is null || notes is null)
            {
                return null;
            }

            slides.Add(new SlideText(
                fact.Index,
                fact.Number,
                ids[k],
                fact.Hidden,
                text,
                string.Empty,
                string.Empty,
                notes,
                string.Empty,
                SlideText.ComputeContentHash(fact.Number, ids[k], text, notes, string.Empty)));
        }

        return slides;
    }

    // The position after the items of the slide at index that the part of kind holds, from position (the items of a slide are together, slide first).
    private static int SkipPart(IReadOnlyList<ScannedText> items, int position, int slideIndex, PartKind kind)
    {
        while (position < items.Count && items[position].SlideIndex == slideIndex && items[position].PartKind == kind)
        {
            position++;
        }

        return position;
    }

    // The ids that the model gives the slides (FR-DOM-021): a valid id that no earlier slide has is kept, and every other slide, in list order and after
    // all kept ids are reserved, receives one more than the largest id used.
    private static uint[] ResolveSlideIds(IReadOnlyList<ScannedSlide> facts)
    {
        var allocator = IdAllocator.ForSlides();
        uint[] ids = new uint[facts.Count];
        List<int>? repaired = null;
        for (int k = 0; k < facts.Count; k++)
        {
            if (facts[k].SlideId is { } id && allocator.TryReserve(id))
            {
                ids[k] = id;
            }
            else
            {
                (repaired ??= []).Add(k);
            }
        }

        if (repaired is not null)
        {
            foreach (int k in repaired)
            {
                ids[k] = allocator.Allocate();
            }
        }

        return ids;
    }

    // The text of the shapes in items[start..end), as DocumentOrderExtractor.ExtractShapeText joins it; null when a shape cannot be joined. The builder is
    // for the text of one shape after the other.
    private static string? TextOf(IReadOnlyList<ScannedText> items, int start, int end, StringBuilder shape)
    {
        if (start == end)
        {
            return string.Empty;
        }

        var joiner = new ShapeTextJoiner();
        int first = start;
        while (first < end)
        {
            int ordinal = items[first].ShapeOrdinal;
            int next = first + 1;
            while (next < end && items[next].ShapeOrdinal == ordinal)
            {
                next++;
            }

            // The text of a table is not the text of a shape (IncludeTables is off, or the model would have been asked for it).
            if (!items[first].InTable)
            {
                if (ordinal < 0 || !TryReadShape(items, first, next, shape))
                {
                    return null;
                }

                if (shape.Length > 0)
                {
                    joiner.Add(shape);
                }
            }

            first = next;
        }

        return joiner.Build();
    }

    // Gives the paragraphs of the text body that items[start..end) belong to, joined by LF with the empty ones kept, or nothing when no paragraph
    // has a character (the model skips such a shape); false when the items do not describe one text body in order.
    private static bool TryReadShape(IReadOnlyList<ScannedText> items, int start, int end, StringBuilder builder)
    {
        int body = items[start].TextBodyIndex;
        int paragraphCount = items[start].ParagraphCount;
        _ = builder.Clear();
        bool any = false;
        int paragraph = 0;
        for (int i = start; i < end; i++)
        {
            ScannedText item = items[i];
            if (item.TextBodyIndex != body || item.ParagraphIndex < paragraph || item.ParagraphCount != paragraphCount)
            {
                return false;
            }

            _ = builder.Append('\n', item.ParagraphIndex - paragraph);
            paragraph = item.ParagraphIndex;
            _ = builder.Append(item.Text);
            any |= item.Text.Length > 0;
        }

        _ = builder.Append('\n', Math.Max(paragraphCount, paragraph + 1) - 1 - paragraph);
        if (!any)
        {
            _ = builder.Clear();
        }

        return true;
    }
}
