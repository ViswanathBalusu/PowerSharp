// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Tables;

/// <summary>
/// Gives new rows or columns their <c>a16:rowId</c> or <c>a16:colId</c> (FR-TBL-005): a hash of the ID seed of the presentation, the largest identifier in the table
/// and an attempt number, so that the same edits of the same file give the same identifiers. Rows and columns are numbered apart.
/// </summary>
internal sealed class TableIdAllocator
{
    private readonly Guid _seed;
    private readonly string _kind;
    private readonly HashSet<uint> _used = [];
    private uint _maximum;

    /// <summary>Initializes the allocator of one kind of identifier.</summary>
    /// <param name="seed">The ID seed of the presentation, empty for a detached table.</param>
    /// <param name="kind">The kind, which separates the numbers of rows and columns.</param>
    /// <param name="existing">The identifiers that the table has.</param>
    internal TableIdAllocator(Guid seed, string kind, IEnumerable<uint?> existing)
    {
        _seed = seed;
        _kind = kind;
        foreach (uint? id in existing)
        {
            if (id is { } value)
            {
                _ = _used.Add(value);
                _maximum = Math.Max(_maximum, value);
            }
        }
    }

    internal static TableIdAllocator ForRows(Table table)
    {
        var ids = new List<uint?>(table.Rows.Count);
        foreach (TableRow row in table.Rows)
        {
            ids.Add(row.RowId);
        }

        return new TableIdAllocator(SeedOf(table), "rowId", ids);
    }

    internal static TableIdAllocator ForColumns(Table table)
    {
        var ids = new List<uint?>(table.Columns.Count);
        foreach (TableColumn column in table.Columns)
        {
            ids.Add(column.ColumnId);
        }

        return new TableIdAllocator(SeedOf(table), "colId", ids);
    }

    /// <summary>Returns a new identifier, not zero and not in use.</summary>
    internal uint Next()
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        for (int attempt = 1; ; attempt++)
        {
            string name = _kind + ":" + _maximum.ToString(CultureInfo.InvariantCulture) + ":" + attempt.ToString(CultureInfo.InvariantCulture);
            byte[] data = new byte[16 + Encoding.UTF8.GetByteCount(name)];
            _ = _seed.TryWriteBytes(data, bigEndian: true, out _);
            _ = Encoding.UTF8.GetBytes(name, data.AsSpan(16));
            _ = SHA256.HashData(data, hash);
            uint candidate = BinaryPrimitives.ReadUInt32BigEndian(hash);
            if (candidate != 0 && _used.Add(candidate))
            {
                _maximum = Math.Max(_maximum, candidate);
                return candidate;
            }
        }
    }

    private static Guid SeedOf(Table table)
    {
        return table.Presentation?.Ids.Seed ?? Guid.Empty;
    }
}
