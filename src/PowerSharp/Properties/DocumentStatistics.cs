// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp;

/// <summary>
/// The statistics of the extended properties computed from the model: the counts of slides, hidden slides, paragraphs, words and
/// media clips, and the heading pairs and titles of parts (spec 07 section 6.9, FR-DOM-182). A save computes them when
/// <see cref="SaveOptions.Statistics"/> asks and puts them into the copy of the properties it writes (<see cref="PropertyUpdatePolicy"/>);
/// the properties of the presentation are never changed by it.
/// </summary>
/// <remarks>
/// <para>
/// What the model does not hold yet is not counted, and the property it would fill keeps the value of the file: the notes count
/// waits for the notes slides of a slide (T07.11.01), the group "Theme" and the theme fonts of the group "Fonts Used" for the
/// themes of chapter 08, and the audio and video frames of chapter 15 are recognized by the kind of the shape. The characters, the
/// characters with spaces, the lines and the pages are never computed: the spec preserves them (section 6.9).
/// </para>
/// <para>
/// A group of the heading pairs that has no titles is left out, so a presentation without slides has no "Slide Titles".
/// </para>
/// </remarks>
internal sealed class DocumentStatistics
{
    /// <summary>The name of the heading pair that counts the typefaces of the runs.</summary>
    internal const string FontsUsed = "Fonts Used";

    /// <summary>The name of the heading pair that counts the slide titles.</summary>
    internal const string SlideTitles = "Slide Titles";

    private DocumentStatistics(
        int slides,
        int hiddenSlides,
        int? notes,
        int paragraphs,
        int words,
        int multimediaClips,
        IReadOnlyList<HeadingPair> headingPairs,
        IReadOnlyList<string> titlesOfParts)
    {
        Slides = slides;
        HiddenSlides = hiddenSlides;
        Notes = notes;
        Paragraphs = paragraphs;
        Words = words;
        MultimediaClips = multimediaClips;
        HeadingPairs = headingPairs;
        TitlesOfParts = titlesOfParts;
    }

    /// <summary>Gets the number of slides.</summary>
    internal int Slides { get; }

    /// <summary>Gets the number of hidden slides.</summary>
    internal int HiddenSlides { get; }

    /// <summary>
    /// Gets the number of notes slides with text, or <see langword="null"/> while the model has no notes slide of a slide to count;
    /// the notes count of the file then stays.
    /// </summary>
    internal int? Notes { get; }

    /// <summary>Gets the number of non-empty paragraphs of the shapes of the slides.</summary>
    internal int Paragraphs { get; }

    /// <summary>Gets the number of words in those paragraphs.</summary>
    internal int Words { get; }

    /// <summary>Gets the number of audio and video frames on the slides.</summary>
    internal int MultimediaClips { get; }

    /// <summary>Gets the groups of <see cref="TitlesOfParts"/>, in order.</summary>
    internal IReadOnlyList<HeadingPair> HeadingPairs { get; }

    /// <summary>Gets the titles of parts: the typefaces, then the slide titles, each group in the order of <see cref="HeadingPairs"/>.</summary>
    internal IReadOnlyList<string> TitlesOfParts { get; }

    /// <summary>
    /// Returns whether a save with <paramref name="policy"/> recomputes the statistics of <paramref name="presentation"/>:
    /// <see cref="StatisticsPolicy.Always"/> does, <see cref="StatisticsPolicy.Preserve"/> does not and
    /// <see cref="StatisticsPolicy.UpdateIfModified"/> does when the version of the presentation differs from the loaded one
    /// (section 6.9). A presentation that was not loaded counts as modified.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="policy">The policy of the save.</param>
    /// <returns><see langword="true"/> when the statistics are due.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal static bool IsDue(Presentation presentation, StatisticsPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return policy switch
        {
            StatisticsPolicy.Always => true,
            StatisticsPolicy.UpdateIfModified => presentation.LoadedVersion is not { } loaded || loaded != presentation.Version,
            _ => false,
        };
    }

    /// <summary>Computes the statistics of <paramref name="presentation"/> (section 6.9). Reads the model and changes nothing.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="slides">The slides that count, in their order, or <see langword="null"/> for every slide of the presentation.</param>
    /// <returns>The statistics.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal static DocumentStatistics Compute(Presentation presentation, IReadOnlyCollection<Slide>? slides = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        var scan = new Scan();
        IReadOnlyCollection<Slide> counted = slides ?? presentation.Slides;
        var titles = new List<string>(counted.Count);
        foreach (Slide slide in counted)
        {
            scan.Slides++;
            if (slide.Hidden)
            {
                scan.HiddenSlides++;
            }

            titles.Add(scan.ReadSlide(slide) ?? string.Empty);
        }

        var pairs = new List<HeadingPair>(2);
        var parts = new List<string>(scan.Fonts.Count + titles.Count);
        if (scan.Fonts.Count > 0)
        {
            pairs.Add(new HeadingPair(FontsUsed, scan.Fonts.Count));
            parts.AddRange(scan.Fonts);
        }

        if (titles.Count > 0)
        {
            pairs.Add(new HeadingPair(SlideTitles, titles.Count));
            parts.AddRange(titles);
        }

        return new DocumentStatistics(
            scan.Slides,
            scan.HiddenSlides,
            CountNotes(presentation),
            scan.Paragraphs,
            scan.Words,
            scan.MultimediaClips,
            pairs.ToArray(),
            parts.ToArray());
    }

    /// <summary>
    /// Computes the statistics and writes them into <paramref name="target"/> when <see cref="IsDue"/> says so; otherwise
    /// <paramref name="target"/> keeps what it holds.
    /// </summary>
    /// <param name="presentation">The presentation to count.</param>
    /// <param name="policy">The policy of the save.</param>
    /// <param name="target">The extended properties to write to: those of a copy, never those of the presentation.</param>
    /// <returns><see langword="true"/> when the statistics were computed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    internal static bool ApplyIfDue(Presentation presentation, StatisticsPolicy policy, ExtendedProperties target)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(target);
        if (!IsDue(presentation, policy))
        {
            return false;
        }

        Compute(presentation).ApplyTo(target);
        return true;
    }

    /// <summary>
    /// Writes the computed values into <paramref name="target"/>: the slide, hidden slide, paragraph, word and clip counts, the
    /// notes count when there is one, the heading pairs and the titles of parts. The other properties stay.
    /// </summary>
    /// <param name="target">The extended properties to write to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    internal void ApplyTo(ExtendedProperties target)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.Slides = Slides;
        target.HiddenSlides = HiddenSlides;
        if (Notes is { } notes)
        {
            target.Notes = notes;
        }

        target.Paragraphs = Paragraphs;
        target.Words = Words;
        target.MultimediaClips = MultimediaClips;
        target.SetHeadingPairs(HeadingPairs);
        target.SetTitlesOfParts(TitlesOfParts);
    }

    // A slide has no link to its notes slide yet (T07.11.01), so the notes cannot be counted and the notes count of the file stays.
    // Counting them then is this method: the notes slides with non-empty text (section 6.9).
    private static int? CountNotes(Presentation presentation)
    {
        _ = presentation;
        return null;
    }

    /// <summary>
    /// Returns whether <paramref name="c"/> has the Unicode property <c>White_Space</c>: the characters that separate words
    /// (section 6.9). It does not depend on the culture.
    /// </summary>
    /// <param name="c">The UTF-16 code unit; no surrogate is white space.</param>
    /// <returns><see langword="true"/> for U+0009 to U+000D, U+0020, U+0085, U+00A0, U+1680, U+2000 to U+200A, U+2028, U+2029, U+202F, U+205F and U+3000.</returns>
    internal static bool IsWhiteSpace(char c)
    {
        int code = c;
        return code is (>= 0x0009 and <= 0x000D)
            or 0x0020 or 0x0085 or 0x00A0 or 0x1680
            or (>= 0x2000 and <= 0x200A)
            or 0x2028 or 0x2029 or 0x202F or 0x205F or 0x3000;
    }

    // The counters of one pass over the slides and the state that the paragraph reader reuses.
    private sealed class Scan
    {
        private readonly HashSet<string> _fontNames = new(StringComparer.OrdinalIgnoreCase);
        private readonly StringBuilder _text = new();

        internal int Slides { get; set; }

        internal int HiddenSlides { get; set; }

        internal int Paragraphs { get; set; }

        internal int Words { get; set; }

        internal int MultimediaClips { get; set; }

        // The distinct typefaces of the runs in order of first use.
        internal List<string> Fonts { get; } = [];

        // Reads every shape of a slide in paint order and returns the title of the slide (FR-DOM-007).
        internal string? ReadSlide(Slide slide)
        {
            foreach (Shape shape in slide.Shapes.Descendants())
            {
                if (shape.Kind is ShapeKind.Audio or ShapeKind.Video)
                {
                    MultimediaClips++;
                }

                TextBody? body = (shape as ITextBodyOwner)?.TextBody;
                if (body is not null)
                {
                    ReadBody(body);
                }

                // The text of a table is in its cells; the continuation cells of a merged area show none (FR-TBL-029).
                if (shape is Table table)
                {
                    foreach (TableCell cell in TableText.CellsWithText(table, includeContinuations: false))
                    {
                        ReadBody(cell.TextBody!);
                    }
                }
            }

            return TextBodyOwner.GetSummary((slide.FindTitleShape() as ITextBodyOwner)?.TextBody);
        }

        private void ReadBody(TextBody body)
        {
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                _text.Clear();
                foreach (InlineItem item in paragraph.Items)
                {
                    // An equation is not counted as words: it stays one object, whatever its LaTeX is.
                    if (item is Equations.MathItem)
                    {
                        _text.Append(RichText.TextValidation.ObjectReplacement);
                    }
                    else
                    {
                        item.AppendAgentText(_text);
                    }

                    RecordFont(item);
                }

                if (_text.Length == 0)
                {
                    continue;
                }

                Paragraphs++;
                bool inWord = false;
                foreach (ReadOnlyMemory<char> chunk in _text.GetChunks())
                {
                    foreach (char c in chunk.Span)
                    {
                        if (IsWhiteSpace(c))
                        {
                            inWord = false;
                        }
                        else if (!inWord)
                        {
                            inWord = true;
                            Words++;
                        }
                    }
                }
            }
        }

        // A typeface that names a theme font (+mn-lt) is not a font of the file, and an empty one names nothing.
        private void RecordFont(InlineItem item)
        {
            RunProperties? properties = item switch
            {
                Run run => run.Properties,
                TextField field => field.Properties,
                _ => null,
            };
            if (properties?.Latin?.Typeface is { Length: > 0 } typeface && typeface[0] != '+' && _fontNames.Add(typeface))
            {
                Fonts.Add(typeface);
            }
        }
    }
}
