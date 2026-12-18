// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Conversion.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Conversion;

/// <summary>
/// The text of a PPTX package read without building the model: the supplier of the fast path of <see cref="PresentationText"/>
/// (spec 34 FR-LOW-127). It is the seam that connects chapter 21's text scanner.
/// </summary>
/// <param name="stream">The PPTX stream, at its start.</param>
/// <param name="options">The options; the supplier is called only when <see cref="FastTextExtractor.GetModelNeeds(TextExtractionOptions)"/> is <see cref="ModelNeeds.None"/> for them.</param>
/// <param name="load">The load options (password, limits, diagnostics), or <see langword="null"/> for the defaults.</param>
/// <returns>
/// The text, built with <see cref="PresentationText.Create(System.Collections.Generic.List{SlideText}, string?, bool)"/> so that it is normalized as the
/// model path normalizes it, or <see langword="null"/> when the input is not one that the supplier reads (not a PPTX package). A supplier that
/// returns <see langword="null"/> has not read the stream.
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

    /// <summary>Leaving out hidden slides needs the <c>show</c> attribute of the slide, which the scanner does not report.</summary>
    HiddenSlideFilter = 1 << 7,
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
/// scanner cannot produce today (alternative text, SmartArt, tables, leaving out hidden slides), so that the fast path never returns
/// anything that the model path would not (TR-LOW-005). With the defaults of <see cref="TextExtractionOptions"/> the model is needed.
/// </para>
/// <para>
/// <b>Fallback.</b> Whenever <see cref="TextExtractionOptions.AllowFastPath"/> is <see langword="true"/> and the model path runs, for
/// whatever reason, PS3406 (info) is reported to the diagnostics of the load options, once, before the model is loaded. A caller that sets
/// <see cref="TextExtractionOptions.AllowFastPath"/> to <see langword="false"/> asked for the model and gets no diagnostic.
/// </para>
/// <para>
/// <b>Not connected yet.</b> The scanner (<c>PptxTextScanner</c>) is internal to the <c>PowerSharp</c> assembly and has no entry that opens a
/// package from a stream, so <see cref="Connected"/> is <see langword="null"/> and every input takes the fallback. Connecting it is
/// assigning <see cref="Connected"/>; the decision, the diagnostic and the model path do not change.
/// </para>
/// </remarks>
internal static class FastTextExtractor
{
    /// <summary>
    /// Gets the supplier of the fast path: <see langword="null"/> until the scanner of chapter 21 is reachable from this assembly (it is
    /// internal to <c>PowerSharp</c> and has no entry that opens a package from a stream).
    /// </summary>
    internal static FastTextSource? Connected => null;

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
        needs |= !options.IncludeHidden ? ModelNeeds.HiddenSlideFilter : ModelNeeds.None;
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
