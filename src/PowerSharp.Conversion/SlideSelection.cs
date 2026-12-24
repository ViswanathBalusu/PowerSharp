// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PowerSharp.Conversion;

/// <summary>
/// The slides that a conversion takes (spec 34 section 3.2, FR-LOW-022): all of them, or those with given positions. The first slide is 1. The slides keep the order of the
/// presentation, whatever the order in which they are named, and none is taken twice.
/// </summary>
/// <remarks>The default value is <see cref="All"/>.</remarks>
public readonly record struct SlideSelection
{
    private const int MaxTextLength = 100_000;

    // The ranges as text, such as "1-3,5,8-", so that equal selections are equal values; null for all slides.
    private readonly string? _text;

    private SlideSelection(string text)
    {
        _text = text;
    }

    /// <summary>Gets the selection of every slide.</summary>
    public static SlideSelection All => default;

    /// <summary>Gets a value indicating whether every slide is selected.</summary>
    public bool IsAll => _text is null;

    /// <summary>Selects slides by their positions.</summary>
    /// <param name="numbers">The positions, at least one; the first slide is 1.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="numbers"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="numbers"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A position is less than 1.</exception>
    public static SlideSelection Numbers(params int[] numbers)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        if (numbers.Length == 0)
        {
            throw new ArgumentException("A selection has at least one slide.", nameof(numbers));
        }

        foreach (int number in numbers)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(number, 1, nameof(numbers));
        }

        return new SlideSelection(string.Join(',', numbers.Select(static number => number.ToString(CultureInfo.InvariantCulture))));
    }

    /// <summary>Selects a range of slides.</summary>
    /// <param name="first">The position of the first slide; the first slide of a presentation is 1.</param>
    /// <param name="last">The position of the last slide, or <see langword="null"/> for the last slide of the presentation.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="first"/> is less than 1, or <paramref name="last"/> is less than <paramref name="first"/>.</exception>
    public static SlideSelection Range(int first, int? last)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(first, 1);
        if (last is { } end)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(end, first, nameof(last));
        }

        return new SlideSelection(Format(first, last));
    }

    /// <summary>Reads positions and ranges separated by commas, such as <c>1-3,5,8-</c>. A range without an end goes to the last slide.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="text"/> is not a list of positions and ranges.</exception>
    public static SlideSelection Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaxTextLength)
        {
            throw new FormatException("The slide selection is too long.");
        }

        var canonical = new StringBuilder(text.Length);
        foreach ((int first, int? last) in Ranges(text))
        {
            _ = canonical.Append(canonical.Length == 0 ? string.Empty : ",").Append(Format(first, last));
        }

        return new SlideSelection(canonical.ToString());
    }

    /// <summary>Returns the selection as <see cref="Parse"/> reads it, or <c>all</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return _text ?? "all";
    }

    /// <summary>Finds the selected positions, in the order of the presentation.</summary>
    /// <param name="slideCount">The number of slides of the presentation.</param>
    /// <returns>The positions; the first slide is 1.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A position is greater than <paramref name="slideCount"/>.</exception>
    internal IReadOnlyList<int> Resolve(int slideCount)
    {
        if (_text is null)
        {
            return [.. Enumerable.Range(1, slideCount)];
        }

        bool[] selected = new bool[slideCount];
        foreach ((int first, int? last) in Ranges(_text))
        {
            int end = last ?? Math.Max(first, slideCount);
            if (end > slideCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(slideCount), first > slideCount ? first : end, FormattableString.Invariant($"The selection names a slide that the presentation does not have: it has {slideCount}."));
            }

            Array.Fill(selected, true, first - 1, end - first + 1);
        }

        return [.. Enumerable.Range(1, slideCount).Where(number => selected[number - 1])];
    }

    private static string Format(int first, int? last)
    {
        return last == first
            ? first.ToString(CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{first}-{last}");
    }

    private static IEnumerable<(int First, int? Last)> Ranges(string text)
    {
        foreach (string item in text.Split(','))
        {
            int dash = item.IndexOf('-', StringComparison.Ordinal);
            int first = Position(dash < 0 ? item : item[..dash]);
            int? last = dash < 0 ? first : string.IsNullOrWhiteSpace(item[(dash + 1)..]) ? null : Position(item[(dash + 1)..]);
            yield return last < first ? throw new FormatException("A range of slides ends before it starts.") : (first, last);
        }
    }

    // The text is not repeated in the message: it can be long and can come from anywhere.
    private static int Position(string text)
    {
        return int.TryParse(text, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int position) && position >= 1
            ? position
            : throw new FormatException("A slide selection has positions from 1 and ranges, separated by commas, such as 1-3,5,8-.");
    }
}
