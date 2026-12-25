// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>What is known of one row or column besides its cells.</summary>
/// <param name="Size">The height or width that it has when it is shown.</param>
/// <param name="Hidden">Whether it is hidden, for whatever reason.</param>
/// <param name="OutlineLevel">Its outline level; 0 when it is in no group.</param>
/// <param name="Collapsed">Whether the group next to it is collapsed.</param>
/// <param name="Filtered">Whether it is a hidden row of the range of a filter, which is how a workbook keeps the rows that the filter hides.</param>
internal readonly record struct AxisInfo(Length Size, bool Hidden, int OutlineLevel, bool Collapsed, bool Filtered);

/// <summary>
/// The sizes and the hidden state of the rows or the columns of a worksheet. Most of them have the default size, so only the others are kept, in order and with the sum of
/// their differences, which gives the place of any of a million rows without a walk over them.
/// </summary>
internal sealed class SheetAxis
{
    private readonly int _count;
    private readonly Length _defaultSize;
    private readonly bool _hidesOthers;
    private readonly Entry[] _entries;

    private SheetAxis(int count, Length defaultSize, bool hidesOthers, SortedDictionary<int, AxisInfo> special)
    {
        _count = count;
        _defaultSize = defaultSize;
        _hidesOthers = hidesOthers;
        _entries = new Entry[special.Count];
        long difference = 0;
        int i = 0;
        foreach ((int index, AxisInfo info) in special)
        {
            _entries[i++] = new Entry(index, info, difference);
            difference += (info.Hidden ? 0 : info.Size.Emu) - OtherEmu;
        }

        Difference = difference;
    }

    private long OtherEmu => _hidesOthers ? 0 : _defaultSize.Emu;

    private long Difference { get; }

    internal AxisInfo this[int index]
    {
        get
        {
            int found = Find(index);
            return found >= 0 ? _entries[found].Info : new AxisInfo(_defaultSize, _hidesOthers, 0, false, false);
        }
    }

    /// <summary>Gets the distance from the start of the worksheet to the start of a row or column, in which hidden ones have no size.</summary>
    internal Length OffsetOf(int index)
    {
        index = Math.Clamp(index, 0, _count);
        int found = Find(index);
        int next = found >= 0 ? found : ~found;
        return new Length((index * OtherEmu) + (next < _entries.Length ? _entries[next].DifferenceBefore : Difference));
    }

    internal static SheetAxis OfColumns(Worksheet? sheet, int digitWidth)
    {
        SheetLayout? layout = sheet?.Layout;
        Length size = ColumnWidths.DefaultOf(layout, digitWidth);
        var special = new SortedDictionary<int, AxisInfo>();
        foreach (ColumnLayout column in layout?.Columns ?? [])
        {
            Length own = column.Width is { } width ? ColumnWidths.ToLength(width, digitWidth) : size;
            for (int i = column.FirstColumn; i <= column.LastColumn; i++)
            {
                // Where the entries of a damaged worksheet overlap, the first one counts, as it does for the styles of columns.
                _ = special.TryAdd(i, new AxisInfo(own, false, column.OutlineLevel, column.Collapsed, false));
            }
        }

        foreach (int hidden in sheet?.HiddenColumns ?? [])
        {
            special[hidden] = (special.TryGetValue(hidden, out AxisInfo known) ? known : new AxisInfo(size, true, 0, false, false)) with { Hidden = true };
        }

        return new SheetAxis(SpreadsheetGrid.MaxColumns, size, false, special);
    }

    internal static SheetAxis OfRows(Worksheet? sheet)
    {
        SheetLayout? layout = sheet?.Layout;
        var size = Length.FromPoints(layout?.DefaultRowHeight ?? ColumnWidths.DefaultRowHeight);
        bool hidesOthers = layout?.HidesUnlistedRows ?? false;
        var special = new SortedDictionary<int, AxisInfo>();
        foreach (int listed in layout?.ListedRows ?? Enumerable.Empty<int>())
        {
            special[listed] = new AxisInfo(size, false, 0, false, false);
        }

        if (layout is not null)
        {
            foreach ((int row, RowLayout own) in layout.Rows)
            {
                special[row] = new AxisInfo(own.Height is { } height ? Length.FromPoints(height) : size, false, own.OutlineLevel, own.Collapsed, false);
            }
        }

        GridRange? filter = layout?.FilterRange;
        foreach (int hidden in sheet?.HiddenRows ?? [])
        {
            // The first row of the range of a filter has the buttons and is never filtered.
            bool filtered = filter is { } range && hidden > range.FirstRow && hidden <= range.LastRow;
            special[hidden] = (special.TryGetValue(hidden, out AxisInfo known) ? known : new AxisInfo(size, true, 0, false, false)) with { Hidden = true, Filtered = filtered };
        }

        return new SheetAxis(SpreadsheetGrid.MaxRows, size, hidesOthers, special);
    }

    private int Find(int index)
    {
        int low = 0;
        int high = _entries.Length - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            int found = _entries[middle].Index;
            if (found == index)
            {
                return middle;
            }

            if (found < index)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return ~low;
    }

    private readonly record struct Entry(int Index, AxisInfo Info, long DifferenceBefore);
}
