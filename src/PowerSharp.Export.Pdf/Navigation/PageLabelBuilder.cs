// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>A range of page labels.</summary>
/// <param name="FirstPage">The zero-based index of its first page.</param>
/// <param name="Start">The number of that page.</param>
/// <param name="Prefix">What stands before the number, or <see langword="null"/>.</param>
internal readonly record struct PageLabelRange(int FirstPage, int Start, string? Prefix);

/// <summary>The page labels (spec 27 FR-PDF-260 to FR-PDF-262): the numbers that the pages show, in decimal ranges.</summary>
internal static class PageLabelBuilder
{
    /// <summary>Gets the ranges of the labels of the pages.</summary>
    /// <param name="numbers">The number of each page.</param>
    /// <param name="prefix">What stands before every number, or <see langword="null"/>.</param>
    /// <returns>The ranges; none when every label is the position of its page.</returns>
    public static IReadOnlyList<PageLabelRange> Ranges(IReadOnlyList<int> numbers, string? prefix)
    {
        var ranges = new List<PageLabelRange>();
        bool isPosition = prefix is null;
        for (int page = 0; page < numbers.Count; page++)
        {
            isPosition &= numbers[page] == page + 1;
            if (page == 0 || numbers[page] != numbers[page - 1] + 1)
            {
                ranges.Add(new PageLabelRange(page, numbers[page], prefix));
            }
        }

        return isPosition ? [] : ranges;
    }

    /// <summary>Writes the number tree of the ranges.</summary>
    /// <returns>The object number of the root.</returns>
    public static int Write(PdfObjectWriter objects, IReadOnlyList<PageLabelRange> ranges)
    {
        var entries = new KeyValuePair<int, PageLabelRange>[ranges.Count];
        for (int i = 0; i < entries.Length; i++)
        {
            entries[i] = new(ranges[i].FirstPage, ranges[i]);
        }

        return NumberTreeWriter.WriteNumberTree<PageLabelRange>(objects, entries, static (values, range) =>
        {
            values.BeginDictionary();
            values.WriteName("S"u8);
            values.WriteName("D"u8);
            if (range.Prefix is { } before)
            {
                values.WriteName("P"u8);
                values.WriteTextString(before);
            }

            // ISO 32000-2 Table 161: /St is at least 1.
            values.WriteName("St"u8);
            values.WriteInteger(System.Math.Max(1, range.Start));
            values.EndDictionary();
        });
    }
}
