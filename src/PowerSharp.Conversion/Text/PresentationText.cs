// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;

namespace PowerSharp.Conversion;

/// <summary>
/// The text of a presentation, one <see cref="SlideText"/> per slide in slide order, for search, indexing and prompting (spec 34
/// section 4.7, FR-LOW-120).
/// </summary>
/// <remarks>
/// <para>
/// <b>Entry points.</b> <see cref="Extract(Presentation, TextExtractionOptions?)"/> reads a loaded presentation and never changes
/// it. <see cref="Extract(Stream, TextExtractionOptions?, LoadOptions?)"/> and
/// <see cref="Extract(string, TextExtractionOptions?, LoadOptions?)"/> load the input with
/// <see cref="Presentation.Load(Stream, LoadOptions?)"/> (or the path overload), extract from the model and dispose it before they
/// return. The input stream is handled as <see cref="Presentation.Load(Stream, LoadOptions?)"/> handles it. A format whose reader
/// is not registered yet fails there with <see cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException"/>, as every
/// other load does.
/// </para>
/// <para>
/// <b>Fast path.</b> With <see cref="TextExtractionOptions.AllowFastPath"/> set and options that need nothing the model alone can
/// answer, a seekable stream or a path of a PPTX package is read with the PPTX text scanner of chapter 21 without building the model
/// (FR-LOW-127), and the result is the one the model path gives; <c>FastTextExtractor</c> decides, and reports PS3406 to the
/// diagnostics of the load options whenever it does not use the fast path. The options of the model path's own answers are the master,
/// layout and comment text, tables, SmartArt, chart and alternative text and reading order, so with the defaults of
/// <see cref="TextExtractionOptions"/> the model is used. The overload over a loaded presentation always uses the model.
/// </para>
/// <para>
/// <b>Normalization.</b> Every text of every slide has LF as its only line break (a vertical tab inside a paragraph is one), no white
/// space at the end of a line and no LF at the end of the text, and, with <see cref="TextExtractionOptions.NormalizeToNfc"/>, is in
/// Unicode NFC (FR-LOW-129). The content hash is computed over the normalized texts.
/// </para>
/// <para>
/// <b>Output forms.</b> <see cref="ToPlainText"/>, <see cref="ToMarkdown"/> and <see cref="ToJson"/> (spec 34 section 6.7) are
/// deterministic functions of <see cref="Slides"/> (FR-LOW-128). <see cref="ToPromptText(PromptTextOptions?)"/> (spec 34 section 6.8,
/// FR-LOW-130) writes the slides as prefix-stable blocks for prompts. See <see cref="SlideText"/> for the parts of the record that are
/// filled today.
/// </para>
/// </remarks>
public sealed class PresentationText
{
    private readonly SlideText[] _slides;
    private readonly string _deckTitle;

    internal PresentationText(List<SlideText> slides, string? deckTitle = null)
    {
        _slides = slides.ToArray();
        _deckTitle = deckTitle ?? string.Empty;
    }

    /// <summary>Gets the text of each slide in slide order. Hidden slides are included unless the options excluded them.</summary>
    public IReadOnlyList<SlideText> Slides => _slides;

    // Spec 34 section 3.2 fixes the three Extract overloads with optional parameters. Their first parameters are unrelated types,
    // so no call is ambiguous; RS0026 guards against adding optional parameters to an existing API, which does not apply.
#pragma warning disable RS0026

    /// <summary>Extracts the text of the slides of a loaded presentation.</summary>
    /// <param name="presentation">The presentation. It is not changed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="TextExtractionOptions"/>.</param>
    /// <returns>The text of each slide in slide order (FR-LOW-120).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static PresentationText Extract(Presentation presentation, TextExtractionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return ExtractWith(presentation, options ?? new TextExtractionOptions(), TraversalSources.Default);
    }

    /// <summary>Loads a presentation from a stream and extracts the text of its slides.</summary>
    /// <param name="stream">The stream that holds the presentation.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="TextExtractionOptions"/>.</param>
    /// <param name="load">The load options (password, limits, repair policy), or <see langword="null"/> for the defaults.</param>
    /// <returns>The text of each slide in slide order (FR-LOW-120).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    public static PresentationText Extract(Stream stream, TextExtractionOptions? options = null, LoadOptions? load = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        options ??= new TextExtractionOptions();
        if (FastTextExtractor.TryExtract(stream, options, load) is { } fast)
        {
            return fast;
        }

        using var presentation = Presentation.Load(stream, load);
        return ExtractWith(presentation, options, TraversalSources.Default);
    }

    /// <summary>Loads a presentation from a file and extracts the text of its slides.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="TextExtractionOptions"/>.</param>
    /// <param name="load">The load options (password, limits, repair policy), or <see langword="null"/> for the defaults.</param>
    /// <returns>The text of each slide in slide order (FR-LOW-120).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public static PresentationText Extract(string path, TextExtractionOptions? options = null, LoadOptions? load = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        options ??= new TextExtractionOptions();
        if (FastTextExtractor.TryExtract(path, options, load) is { } fast)
        {
            return fast;
        }

        using var presentation = Presentation.Load(path, load);
        return ExtractWith(presentation, options, TraversalSources.Default);
    }

#pragma warning restore RS0026

    /// <summary>Formats the slides as plain text: slides separated by a form feed, each with its notes, comments, master and layout text under headings.</summary>
    /// <returns>The text, with LF line breaks and no trailing LF (spec 34 section 6.7, FR-LOW-128).</returns>
    public string ToPlainText()
    {
        return TextFormatters.ToPlainText(_slides);
    }

    /// <summary>Formats the slides as Markdown: a <c>## Slide {number}</c> heading, the text as paragraphs, the notes as a block quote and the comments as a bullet list.</summary>
    /// <returns>The Markdown, with LF line breaks and no trailing LF; text that Markdown would read as markup is escaped (spec 34 section 6.7, FR-LOW-128).</returns>
    public string ToMarkdown()
    {
        return TextFormatters.ToMarkdown(_slides);
    }

    /// <summary>Formats the slides as JSON: an array with one <see cref="SlideText"/> object per slide, in slide order.</summary>
    /// <returns>Compact JSON that validates against <c>schemas/agent/presentation-text.schema.json</c> (spec 34 section 6.7, FR-LOW-128).</returns>
    public string ToJson()
    {
        return TextFormatters.ToJson(_slides);
    }

    /// <summary>
    /// Formats the slides as prompt text: one block per slide, in slide order, that holds only that slide's text, notes and comments, and
    /// a last block with the number of slides and the title of the presentation.
    /// </summary>
    /// <param name="options">The parts to write, or <see langword="null"/> for the defaults of <see cref="PromptTextOptions"/>.</param>
    /// <returns>
    /// The text, with LF line breaks and no trailing LF. A slide block starts with <c>[slide {number} {ref}]</c>; document text is inside
    /// <c>&lt;document_content&gt;</c> blocks and escaped as spec 38 section 5.4 requires. Editing slide k changes the output from block
    /// k onwards only, and appending slides changes only what follows the old slide blocks (spec 34 section 6.8, FR-LOW-130).
    /// </returns>
    public string ToPromptText(PromptTextOptions? options = null)
    {
        return PromptTextWriter.Write(_slides, _deckTitle, options ?? new PromptTextOptions());
    }

    /// <summary>Builds the result of an extraction: normalizes the text of every slide as FR-LOW-129 says and keeps the deck title.</summary>
    /// <param name="slides">The slides as extracted; the list is changed.</param>
    /// <param name="deckTitle">The title of the presentation, or <see langword="null"/> when it has none.</param>
    /// <param name="nfc">Whether to apply Unicode NFC.</param>
    /// <returns>The result.</returns>
    internal static PresentationText Create(List<SlideText> slides, string? deckTitle, bool nfc)
    {
        for (int i = 0; i < slides.Count; i++)
        {
            slides[i] = TextFormatters.Normalize(slides[i], nfc);
        }

        return new PresentationText(slides, deckTitle is null ? null : TextFormatters.NormalizeText(deckTitle, nfc));
    }

    // The seam that tests use to supply the text bodies of shapes before the model exposes them.
    internal static PresentationText ExtractWith(Presentation presentation, TextExtractionOptions options, TraversalSources sources)
    {
        // Both arrangements go through the document-order extractor until the reading-order extractor exists (T34.07.02).
        List<SlideText> slides = DocumentOrderExtractor.Extract(presentation, options, sources);
        return Create(slides, presentation.Properties.Core.Title, options.NormalizeToNfc);
    }
}
