// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// Says which slides an export covers and in which order (spec 27 section 3.3, FR-PDF-009, FR-PDF-017, FR-PDF-018). A selection is
/// made from 1-based slide positions, a range string such as <c>1-3,5,8-</c> or refs of slides, and is turned into positions of one
/// presentation by <see cref="Resolve(Presentation)"/>.
/// </summary>
/// <remarks>
/// <para>
/// The selection is immutable; <see cref="IncludeHidden"/> is changed on a copy with a <c>with</c> expression. It is not tied to a
/// presentation until it is resolved, so one selection can be used for several presentations. Every exporter resolves the selection
/// the same way, which is the reason it lives with the shared export pipeline types.
/// </para>
/// <para>
/// Positions are counted over all slides of the presentation, hidden ones included, so <c>3</c> means the third slide whether or not
/// the slides before it are hidden. Hidden slides are then left out unless <see cref="IncludeHidden"/> is <see langword="true"/>
/// (FR-PDF-011); this applies to every kind of selection, an explicitly named hidden slide included. A position that is not a slide
/// of the presentation is an error and is not skipped: a request for page 12 of a 10-slide deck is a mistake the caller should hear
/// about. An open-ended range runs to the last slide.
/// </para>
/// </remarks>
public sealed record ExportPageSelection
{
    // An open-ended range ends here. Positions are always below it, so it cannot be mistaken for a real position.
    private const int OpenEnd = int.MaxValue;

    private readonly Segment[] _segments;

    private ExportPageSelection(Segment[] segments)
    {
        _segments = segments;
    }

    /// <summary>Gets the selection of every slide in deck order.</summary>
    public static ExportPageSelection All { get; } = new([new Segment(SegmentKind.All, 0, 0, null)]);

    /// <summary>
    /// Gets a value indicating whether hidden slides are exported. The default is <see langword="false"/>: a hidden slide produces no
    /// page, however the selection names it (FR-PDF-011).
    /// </summary>
    public bool IncludeHidden { get; init; }

    /// <summary>Creates a selection of single slides in the order given.</summary>
    /// <param name="positions">The 1-based positions of the slides. A position that is listed again is used once, at its first place.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="positions"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A position is below 1.</exception>
    public static ExportPageSelection FromPositions(params int[] positions)
    {
        ArgumentNullException.ThrowIfNull(positions);
        var segments = new Segment[positions.Length];
        for (int i = 0; i < positions.Length; i++)
        {
            int position = positions[i];
            if (position < 1 || position == OpenEnd)
            {
                throw new ArgumentOutOfRangeException(nameof(positions), position, "A slide position is at least 1; the slide positions of a presentation are 1-based.");
            }

            segments[i] = new Segment(SegmentKind.Range, position, position, null);
        }

        return new ExportPageSelection(segments);
    }

    /// <summary>Creates a selection of the slides that refs address, in the order given.</summary>
    /// <param name="slides">The refs of the slides, for example <c>slide:257</c>. A ref that is listed again is used once, at its first place.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slides"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// An entry is <see langword="null"/> or is not the ref of a slide, which is a ref of another scope, such as <c>layout:3</c>, or a ref
    /// that continues into a slide, such as <c>slide:257/shape:4</c>; the message names the ref (FR-PDF-017). Whether the slide exists is
    /// known only when the selection is resolved.
    /// </exception>
    public static ExportPageSelection FromRefs(IReadOnlyList<ElementRef> slides)
    {
        ArgumentNullException.ThrowIfNull(slides);
        var segments = new Segment[slides.Count];
        for (int i = 0; i < segments.Length; i++)
        {
            ElementRef? slide = slides[i];
            if (slide is null)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The ref at index {i} is null; a slide selection takes refs of slides, such as slide:257."), nameof(slides));
            }

            if (slide.Scope.Kind != RefScopeKind.Slide || slide.Steps.Count != 0 || slide.Range is not null)
            {
                throw new ArgumentException("The ref '" + slide + "' is not the ref of a slide; a slide selection takes refs such as slide:257.", nameof(slides));
            }

            segments[i] = new Segment(SegmentKind.Ref, 0, 0, slide);
        }

        return new ExportPageSelection(segments);
    }

    /// <summary>
    /// Creates a selection from a range string: comma-separated 1-based positions and ranges, where a range <c>3-5</c> covers
    /// the slides 3, 4 and 5 and <c>8-</c> covers slide 8 to the last. Whitespace between the items, the numbers and the dash is
    /// ignored; the order of the items is kept (<c>5,1</c> selects slide 5 first), and a position that is covered again is used once, at
    /// its first place (FR-PDF-009).
    /// </summary>
    /// <param name="ranges">The range string, for example <c>1-3,5,8-</c>.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ranges"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">
    /// The text is empty, has an empty item, or has a position that is zero, negative, not a decimal number, or above the largest
    /// supported position, or a range whose end is before its start; the message gives the offset of the problem.
    /// </exception>
    public static ExportPageSelection Parse(string ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        var segments = new List<Segment>();
        int index = 0;
        while (true)
        {
            SkipWhitespace(ranges, ref index);
            int first = ReadPosition(ranges, ref index);
            SkipWhitespace(ranges, ref index);
            int last = first;
            if (index < ranges.Length && ranges[index] == '-')
            {
                index++;
                SkipWhitespace(ranges, ref index);
                if (index < ranges.Length && IsDigit(ranges[index]))
                {
                    int endOffset = index;
                    last = ReadPosition(ranges, ref index);
                    if (last < first)
                    {
                        throw Error(ranges, endOffset, "the range ends before it starts");
                    }
                }
                else
                {
                    last = OpenEnd;
                }

                SkipWhitespace(ranges, ref index);
            }

            segments.Add(new Segment(SegmentKind.Range, first, last, null));
            if (index == ranges.Length)
            {
                break;
            }

            if (ranges[index] != ',')
            {
                throw Error(ranges, index, "expected ',' or '-' or the end of the text");
            }

            index++;
        }

        return new ExportPageSelection([.. segments]);
    }

    /// <summary>
    /// Returns the 1-based positions of the slides that <paramref name="presentation"/> exports for this selection, in selection
    /// order and without duplicates; hidden slides are left out unless <see cref="IncludeHidden"/> is <see langword="true"/>.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>
    /// The positions. The list is empty when nothing is left, for example when the selection names only hidden slides or the
    /// presentation has no slides; the exporter reports that case (FR-PDF-019).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A position or the end of a range is beyond the last slide, or an open-ended range starts beyond it; the message names the
    /// position and the number of slides.
    /// </exception>
    /// <exception cref="ArgumentException">A ref names a slide that is not in the presentation; the message names the ref (FR-PDF-017).</exception>
    public IReadOnlyList<int> Resolve(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        SlideCollection slides = presentation.Slides;
        int count = slides.Count;
        var positions = new List<int>();
        var seen = new HashSet<int>();
        Dictionary<uint, int>? positionById = null;
        foreach (Segment segment in _segments)
        {
            switch (segment.Kind)
            {
                case SegmentKind.All:
                    AddRange(slides, 1, count, positions, seen);
                    break;
                case SegmentKind.Range:
                    CheckInside(segment.Start, count, nameof(presentation));
                    if (segment.End != OpenEnd)
                    {
                        CheckInside(segment.End, count, nameof(presentation));
                    }

                    AddRange(slides, segment.Start, segment.End == OpenEnd ? count : segment.End, positions, seen);
                    break;
                default:
                    positionById ??= MapPositionsById(slides);
                    ElementRef reference = segment.Ref!;
                    if (!positionById.TryGetValue(reference.Scope.Id, out int position))
                    {
                        throw new ArgumentException("The ref '" + reference + "' does not address a slide of the presentation.", nameof(presentation));
                    }

                    AddRange(slides, position, position, positions, seen);
                    break;
            }
        }

        return positions;
    }
    /// <summary>Tells whether another selection has the same items in the same order and the same <see cref="IncludeHidden"/>.</summary>
    /// <param name="other">The other selection, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both select the same slides in the same way.</returns>
    public bool Equals(ExportPageSelection? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return IncludeHidden == other.IncludeHidden && _segments.AsSpan().SequenceEqual(other._segments);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(IncludeHidden);
        foreach (Segment segment in _segments)
        {
            hash.Add(segment);
        }

        return hash.ToHashCode();
    }

    /// <summary>
    /// Returns the selection as text: <c>all</c> for <see cref="All"/>, otherwise the items in the notation of
    /// <see cref="Parse(string)"/> with refs in their canonical form, followed by <c> (hidden included)</c> when
    /// <see cref="IncludeHidden"/> is set.
    /// </summary>
    /// <returns>The text; it is for messages and logs.</returns>
    public override string ToString()
    {
        var text = new StringBuilder();
        for (int i = 0; i < _segments.Length; i++)
        {
            if (i > 0)
            {
                text.Append(',');
            }

            Segment segment = _segments[i];
            switch (segment.Kind)
            {
                case SegmentKind.All:
                    text.Append("all");
                    break;
                case SegmentKind.Ref:
                    text.Append(segment.Ref);
                    break;
                default:
                    text.Append(segment.Start.ToString(CultureInfo.InvariantCulture));
                    if (segment.End == OpenEnd)
                    {
                        text.Append('-');
                    }
                    else if (segment.End != segment.Start)
                    {
                        text.Append('-').Append(segment.End.ToString(CultureInfo.InvariantCulture));
                    }

                    break;
            }
        }

        if (IncludeHidden)
        {
            text.Append(" (hidden included)");
        }

        return text.ToString();
    }

    // The positions are 1-based and the collection is 0-based. A hidden slide is skipped only here, so that every kind of item applies
    // the same rule.
    private void AddRange(SlideCollection slides, int from, int to, List<int> positions, HashSet<int> seen)
    {
        for (int position = from; position <= to; position++)
        {
            if (!IncludeHidden && slides[position - 1].Hidden)
            {
                continue;
            }

            if (seen.Add(position))
            {
                positions.Add(position);
            }
        }
    }

    private static void CheckInside(int position, int count, string paramName)
    {
        if (position > count)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                position,
                string.Create(CultureInfo.InvariantCulture, $"The selection names slide {position}, but the presentation has {count} slides."));
        }
    }

    private static Dictionary<uint, int> MapPositionsById(SlideCollection slides)
    {
        var map = new Dictionary<uint, int>(slides.Count);
        for (int i = 0; i < slides.Count; i++)
        {
            map[slides[i].Id] = i + 1;
        }

        return map;
    }

    private static bool IsDigit(char c)
    {
        return c is >= '0' and <= '9';
    }

    private static void SkipWhitespace(string text, ref int index)
    {
        while (index < text.Length && char.IsWhiteSpace(text[index]))
        {
            index++;
        }
    }

    // Reads one position: ASCII digits only, at least 1 and below OpenEnd. A sign, a letter or a digit of another script is not a position.
    private static int ReadPosition(string text, ref int index)
    {
        int start = index;
        if (start >= text.Length)
        {
            throw Error(text, start, start == 0 ? "the text is empty; expected a slide position" : "expected a slide position after the ','");
        }

        if (text[start] == '-')
        {
            throw Error(text, start, "a slide position cannot be negative; positions start at 1");
        }

        if (!IsDigit(text[start]))
        {
            throw Error(text, start, "expected a slide position");
        }

        long value = 0;
        while (index < text.Length && IsDigit(text[index]))
        {
            value = (value * 10) + (text[index] - '0');
            if (value >= OpenEnd)
            {
                throw Error(text, start, "the slide position is too large");
            }

            index++;
        }

        if (value == 0)
        {
            throw Error(text, start, "a slide position cannot be zero; positions start at 1");
        }

        return (int)value;
    }

    private static FormatException Error(string text, int offset, string reason)
    {
        // The text is the caller's own input and may be long or contain control characters, so only the offset is quoted.
        return new FormatException(string.Create(CultureInfo.InvariantCulture, $"The page range of {text.Length} characters is not valid at offset {offset}: {reason}."));
    }

    private enum SegmentKind
    {
        All,
        Range,
        Ref,
    }

    // One item of a selection: every slide, the positions Start..End (End is OpenEnd for "to the last slide"), or the slide of Ref.
    private readonly record struct Segment(SegmentKind Kind, int Start, int End, ElementRef? Ref);
}
