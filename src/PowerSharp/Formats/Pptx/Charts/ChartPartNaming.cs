// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// One chart part that <see cref="ChartPartNaming.Normalize"/> names: its family, the name it has now and the place of its first reference.
/// </summary>
/// <param name="Family">The family of the part: one that has a generated name.</param>
/// <param name="Current">The name the part has now.</param>
/// <param name="Position">
/// The zero-based ordinal of the first reference to the part in document order (spec 21 section 6.4). A chart's style, color style, drawing,
/// theme-override and workbook parts take their positions when the chart is first reached, so the caller gives them the position of the chart.
/// </param>
internal readonly record struct ChartPartNameEntry(ChartPartFamily Family, PartName Current, int Position);

/// <summary>
/// Names new chart parts (spec 16 section 5.1, SR-CHM-005): the two behaviours of the save option <c>PartNaming</c> for the families of table 5.1.
/// </summary>
/// <remarks>
/// <para>
/// <b>Preserve.</b> <see cref="Allocate"/> gives a new part the smallest free number in its family, and the names of loaded parts are kept: tell the
/// <see cref="PartNameAllocator"/> that the instance wraps about every loaded part with <see cref="PartNameAllocator.Reserve"/> first. The numbered
/// families (chart, chartEx, style, colors, drawing, theme override, image) are the ones of the allocator; the family of an embedded workbook takes
/// the unnumbered name first, then 1, 2, and so on (<c>Microsoft_Excel_Worksheet.xlsx</c>, <c>Microsoft_Excel_Worksheet1.xlsx</c>), which is also the
/// naming that PowerPoint writes for <c>xlsx</c> (observed). The name of the header and footer drawing is preserved, so it is never allocated.
/// </para>
/// <para>
/// <b>Normalize.</b> <see cref="Normalize"/> numbers every family from the first reference in document order. The generated families take the
/// numbers of <see cref="PartNameAllocator.Normalize"/>, and a workbook family takes the unnumbered name, then 1, 2, and so on.
/// </para>
/// <para>
/// <b>Workbook families.</b> A workbook family is one family for each extension, because the pattern of table 5.1 names a family by its extension:
/// <c>Microsoft_Excel_Worksheet.xlsx</c> and <c>Microsoft_Excel_Worksheet.xlsm</c> are different names, each the first of its family. A legacy
/// workbook is named <c>oleObject{n}.bin</c> from 1, in the same directory as the OLE objects of slides: the smallest number that no part of the
/// allocator uses.
/// </para>
/// </remarks>
internal sealed class ChartPartNaming
{
    private readonly PartNameAllocator _allocator;

    /// <summary>Initializes the naming of chart parts over the allocator of the package that is written.</summary>
    /// <param name="allocator">The allocator, which holds the names of the loaded parts.</param>
    /// <exception cref="ArgumentNullException"><paramref name="allocator"/> is <see langword="null"/>.</exception>
    public ChartPartNaming(PartNameAllocator allocator)
    {
        ArgumentNullException.ThrowIfNull(allocator);
        _allocator = allocator;
    }

    /// <summary>Gives a new part the smallest free number of its family and records the name as taken (<c>Preserve</c>).</summary>
    /// <param name="family">The family of the part.</param>
    /// <param name="extension">The extension of an image without the dot; <see langword="null"/> or empty gives <c>bin</c>. It is ignored for the other families.</param>
    /// <returns>The name of the new part.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="family"/> is not a family.</exception>
    /// <exception cref="ArgumentException"><paramref name="family"/> has no generated name (external target, header and footer drawing, hyperlink), or <paramref name="extension"/> is not valid for an image.</exception>
    public PartName Allocate(ChartPartFamily family, string? extension = null)
    {
        ChartPartFamilyRow row = ChartPartFamilies.Get(family);
        if (row.NamePattern is null)
        {
            throw new ArgumentException("The name of a " + row.DisplayName + " is kept as given, not generated.", nameof(family));
        }

        if (family == ChartPartFamily.Image)
        {
            return _allocator.Allocate(PartKind.Image, extension);
        }

        if (row.IsEmbeddedWorkbook)
        {
            return AllocateFirstUnnumbered(row.NamePattern);
        }

        if (family == ChartPartFamily.LegacyWorkbook)
        {
            return AllocateNumbered(row.NamePattern);
        }

        return _allocator.Allocate(row.Kind!.Value);
    }

    /// <summary>
    /// Names the parts of the chart families afresh (<c>Normalize</c>): each family is numbered from the first reference in document order
    /// (<see cref="ChartPartNameEntry.Position"/>), ties broken by the order of <paramref name="entries"/>.
    /// </summary>
    /// <param name="entries">The chart parts of the package.</param>
    /// <returns>The new name of each entry, at the index of the entry; the name of a part whose family has no generated name (the header and footer drawing) is its current name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An entry has a family that is not one.</exception>
    /// <exception cref="ArgumentException">An entry holds no part name.</exception>
    public static ImmutableArray<PartName> Normalize(IReadOnlyList<ChartPartNameEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var result = new PartName[entries.Count];

        // The generated families of the part table take the numbers of the allocator; the others are numbered here.
        var allocatorEntries = new List<PartNamingEntry>();
        var allocatorIndexes = new List<int>();
        var workbooks = new List<int>();
        for (int i = 0; i < entries.Count; i++)
        {
            ChartPartNameEntry entry = entries[i];
            ChartPartFamilyRow row = ChartPartFamilies.Get(entry.Family);
            if (entry.Current == default)
            {
                throw new ArgumentException("An entry holds no part name.", nameof(entries));
            }

            if (row.NamePattern is null)
            {
                // The header and footer drawing keeps its name (table 5.1).
                result[i] = entry.Current;
                continue;
            }

            if (row.IsEmbeddedWorkbook || entry.Family == ChartPartFamily.LegacyWorkbook)
            {
                workbooks.Add(i);
            }
            else
            {
                allocatorEntries.Add(new PartNamingEntry(row.Kind!.Value, entry.Current, entry.Position));
                allocatorIndexes.Add(i);
            }
        }

        ImmutableArray<PartName> allocated = PartNameAllocator.Normalize(allocatorEntries);
        for (int i = 0; i < allocatorIndexes.Count; i++)
        {
            result[allocatorIndexes[i]] = allocated[i];
        }

        NormalizeWorkbooks(entries, workbooks, result);
        return [.. result];
    }

    private static void NormalizeWorkbooks(IReadOnlyList<ChartPartNameEntry> entries, List<int> workbooks, PartName[] result)
    {
        workbooks.Sort((left, right) => CompareWorkbooks(entries, left, right));
        var counts = new Dictionary<ChartPartFamily, int>();
        foreach (int index in workbooks)
        {
            ChartPartFamily family = entries[index].Family;
            ChartPartFamilyRow row = ChartPartFamilies.Get(family);
            counts.TryGetValue(family, out int ordinal);
            counts[family] = ordinal + 1;

            // The first workbook of an embedded family has no number; a legacy workbook counts from one.
            result[index] = PartName.Parse(row.FirstUnnumbered ? FillWorkbook(row.NamePattern!, ordinal) : FillNumber(row.NamePattern!, ordinal + 1));
        }
    }

    private static int CompareWorkbooks(IReadOnlyList<ChartPartNameEntry> entries, int left, int right)
    {
        int result = entries[left].Family.CompareTo(entries[right].Family);
        if (result == 0)
        {
            result = entries[left].Position.CompareTo(entries[right].Position);
        }

        return result != 0 ? result : left.CompareTo(right);
    }

    private PartName AllocateFirstUnnumbered(string pattern)
    {
        for (int ordinal = 0; ; ordinal++)
        {
            var name = PartName.Parse(FillWorkbook(pattern, ordinal));
            if (_allocator.Reserve(name))
            {
                return name;
            }
        }
    }

    private PartName AllocateNumbered(string pattern)
    {
        for (int number = 1; ; number++)
        {
            var name = PartName.Parse(FillNumber(pattern, number));
            if (_allocator.Reserve(name))
            {
                return name;
            }
        }
    }

    // The ordinal is zero-based: zero is the unnumbered name, which the pattern writes with an empty number.
    private static string FillWorkbook(string pattern, int ordinal)
    {
        return pattern.Replace("{n}", ordinal == 0 ? string.Empty : ordinal.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static string FillNumber(string pattern, int number)
    {
        return pattern.Replace("{n}", number.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}
