// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace PowerSharp.Rendering;

/// <summary>Selects the slides that <see cref="RenderSession.GetPages"/> makes pages of (spec 24 section 3.3). Positions are zero-based.</summary>
/// <remarks>The record is immutable. Two selections are equal when they name the same positions in the same order and treat hidden slides alike.</remarks>
public sealed record PageSelection
{
    // Inclusive ranges in the order they were given; null selects every slide.
    private readonly ImmutableArray<(int First, int Last)>? _ranges;

    private PageSelection(ImmutableArray<(int First, int Last)>? ranges)
    {
        _ranges = ranges;
    }

    /// <summary>Gets the selection of every slide.</summary>
    public static PageSelection AllSlides { get; } = new((ImmutableArray<(int, int)>?)null);

    /// <summary>
    /// Gets a value that tells whether selected slides that are hidden get a page although <see cref="RenderOptions.IncludeHiddenSlides"/>
    /// is <see langword="false"/> (FR-SCN-004). The default is <see langword="false"/>.
    /// </summary>
    public bool IncludeHidden { get; init; }

    /// <summary>Selects single slides.</summary>
    /// <param name="indices">The zero-based positions, in the order of the pages. A repeated position counts once; no position selects nothing.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="indices"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A position is negative.</exception>
    public static PageSelection Slides(params int[] indices)
    {
        ArgumentNullException.ThrowIfNull(indices);
        foreach (int index in indices)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(indices));
        }

        return new PageSelection([.. indices.Select(index => (index, index))]);
    }

    /// <summary>Selects neighboring slides.</summary>
    /// <param name="first">The zero-based position of the first slide.</param>
    /// <param name="lastInclusive">The zero-based position of the last slide.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="first"/> is negative, or <paramref name="lastInclusive"/> is before it.</exception>
    public static PageSelection SlideRange(int first, int lastInclusive)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        ArgumentOutOfRangeException.ThrowIfLessThan(lastInclusive, first);
        return new PageSelection([(first, lastInclusive)]);
    }

    /// <summary>Tells whether another selection names the same positions in the same order and treats hidden slides alike.</summary>
    /// <param name="other">The other selection.</param>
    /// <returns><see langword="true"/> when both are equal.</returns>
    public bool Equals(PageSelection? other)
    {
        return other is not null && IncludeHidden == other.IncludeHidden && _ranges.HasValue == other._ranges.HasValue
            && (_ranges is not { } ranges || ranges.SequenceEqual(other._ranges!.Value));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(IncludeHidden);
        foreach ((int first, int last) in _ranges ?? [])
        {
            hash.Add(first);
            hash.Add(last);
        }

        return hash.ToHashCode();
    }

    /// <summary>Lists the selected positions, hidden slides included, in the order of the selection and without repeats.</summary>
    /// <param name="slideCount">The number of slides of the presentation.</param>
    /// <param name="parameterName">The name of the parameter that the caller got the selection in.</param>
    /// <exception cref="ArgumentOutOfRangeException">A position is behind the last slide.</exception>
    internal List<int> Resolve(int slideCount, string parameterName)
    {
        if (_ranges is not { } ranges)
        {
            return [.. Enumerable.Range(0, slideCount)];
        }

        var positions = new List<int>();
        var seen = new HashSet<int>();
        foreach ((int first, int last) in ranges)
        {
            if (last >= slideCount)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName,
                    last,
                    FormattableString.Invariant($"The selection names the slide position {last} (zero-based), but the presentation has {slideCount} slides."));
            }

            for (int i = first; i <= last; i++)
            {
                if (seen.Add(i))
                {
                    positions.Add(i);
                }
            }
        }

        return positions;
    }
}
