// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Tables;

// Distributing sizes (spec 13 section 3.3, FR-TBL-107). Sizes never move the frame offset (FR-TBL-112); the frame follows on save.
public sealed partial class Table
{
    /// <summary>Makes <paramref name="count"/> columns from <paramref name="first"/> equally wide, keeping the sum of their widths; the last one takes the remainder.</summary>
    /// <param name="first">The first column.</param>
    /// <param name="count">The number of columns, at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The range is not in the table.</exception>
    public void DistributeColumns(int first, int count)
    {
        CheckRange(first, count, Columns.Count);
        long sum = 0;
        for (int i = first; i < first + count; i++)
        {
            sum += Columns[i].Width.Emu;
        }

        using var batch = ChangeBatch.Begin(this);
        for (int i = 0; i < count; i++)
        {
            Columns[first + i].Width = new Length((sum / count) + (i == count - 1 ? sum % count : 0));
        }
    }

    /// <summary>Makes the minimum heights of <paramref name="count"/> rows from <paramref name="first"/> equal, keeping their sum; the last one takes the remainder.</summary>
    /// <param name="first">The first row.</param>
    /// <param name="count">The number of rows, at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The range is not in the table.</exception>
    public void DistributeRows(int first, int count)
    {
        CheckRange(first, count, Rows.Count);
        long sum = 0;
        for (int i = first; i < first + count; i++)
        {
            sum += Rows[i].Height.Emu;
        }

        using var batch = ChangeBatch.Begin(this);
        for (int i = 0; i < count; i++)
        {
            Rows[first + i].Height = new Length((sum / count) + (i == count - 1 ? sum % count : 0));
        }
    }
}
