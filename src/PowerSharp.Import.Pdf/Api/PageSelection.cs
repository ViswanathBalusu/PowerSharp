// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using PowerSharp.Formats;

namespace PowerSharp.Import.Pdf;

/// <summary>The pages of a PDF file to import, in the order in which they become slides (spec 31 FR-IMP-271).</summary>
public sealed class PageSelection : IEquatable<PageSelection>
{
    private readonly ImmutableArray<(int First, int? Last)> _ranges;

    private PageSelection(ImmutableArray<(int First, int? Last)> ranges)
    {
        _ranges = ranges;
    }

    /// <summary>Gets the selection of every page.</summary>
    public static PageSelection All { get; } = new([(1, null)]);

    /// <summary>Compares two selections.</summary>
    /// <param name="left">The first.</param>
    /// <param name="right">The second.</param>
    /// <returns><see langword="true"/> when they are the same list of ranges.</returns>
    public static bool operator ==(PageSelection? left, PageSelection? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Compares two selections.</summary>
    /// <param name="left">The first.</param>
    /// <param name="right">The second.</param>
    /// <returns><see langword="true"/> when they are different lists of ranges.</returns>
    public static bool operator !=(PageSelection? left, PageSelection? right)
    {
        return !(left == right);
    }

    /// <summary>Reads a list of pages and ranges, for example <c>1-3,5,9-</c>. The order and repeated pages are kept, and spaces around numbers are ignored.</summary>
    /// <param name="text">The numbers from 1, separated by commas; a range without an end goes to the last page.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An item is empty, not a number, zero, negative or a range that goes backwards.</exception>
    public static PageSelection Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ImmutableArray<(int, int?)>.Builder ranges = ImmutableArray.CreateBuilder<(int, int?)>();
        foreach (Range part in text.AsSpan().Split(','))
        {
            ReadOnlySpan<char> item = text.AsSpan()[part].Trim();
            int dash = item.IndexOf('-');
            int first = ReadNumber(dash < 0 ? item : item[..dash], item);
            int? last = dash < 0 ? first : item[(dash + 1)..].IsWhiteSpace() ? null : ReadNumber(item[(dash + 1)..], item);
            if (last < first)
            {
                throw Malformed(item);
            }

            ranges.Add((first, last));
        }

        return new PageSelection(ranges.ToImmutable());
    }

    /// <inheritdoc/>
    public bool Equals(PageSelection? other)
    {
        return other is not null && _ranges.AsSpan().SequenceEqual(other._ranges.AsSpan());
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as PageSelection);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach ((int, int?) range in _ranges)
        {
            hash.Add(range);
        }

        return hash.ToHashCode();
    }

    /// <summary>Gets the text that <see cref="Parse"/> reads.</summary>
    /// <returns>The text without spaces.</returns>
    public override string ToString()
    {
        return string.Join(',', _ranges.Select(static range => range.First == range.Last
            ? range.First.ToString(CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{range.First}-{range.Last}")));
    }

    /// <summary>Finds the pages of a document.</summary>
    /// <param name="count">The number of its pages.</param>
    /// <param name="guard">Checks the limit.</param>
    /// <param name="limit">The most pages that may be selected, repeated ones included.</param>
    /// <returns>The indexes of the pages from 0.</returns>
    /// <exception cref="ArgumentException">A page does not exist.</exception>
    /// <exception cref="Primitives.Diagnostics.ResourceLimitExceededException">There are too many pages.</exception>
    internal IReadOnlyList<int> Resolve(int count, LimitGuard guard, ImportLimit limit)
    {
        // A document without pages has none to select, and that is no mistake of the caller.
        List<int> pages = [];
        if (count == 0 && Equals(All))
        {
            return pages;
        }

        foreach ((int first, int? last) in _ranges)
        {
            int end = last ?? count;
            if (first > count || end > count)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The selection '{this}' has the page {Math.Max(first, end)}, and the document has {count} pages."), nameof(count));
            }

            _ = guard.Check(limit, pages.Count + (long)(end - first + 1));
            pages.AddRange(Enumerable.Range(first - 1, end - first + 1));
        }

        return pages;
    }

    private static int ReadNumber(ReadOnlySpan<char> number, ReadOnlySpan<char> item)
    {
        return int.TryParse(number.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value > 0 ? value : throw Malformed(item);
    }

    private static ArgumentException Malformed(ReadOnlySpan<char> item)
    {
        return new ArgumentException($"'{item}' is not a page number from 1 or a range such as 2-5 or 9-.");
    }
}
