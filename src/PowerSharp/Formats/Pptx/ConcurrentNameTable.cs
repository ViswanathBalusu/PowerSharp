// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Xml;

namespace PowerSharp.Formats.Pptx;

/// <summary>A name table for readers on several threads (FR-PPTX-034). Which strings it holds does not depend on the order in which they come; the one that comes first is the instance that all readers give.</summary>
internal sealed class ConcurrentNameTable : XmlNameTable
{
    private readonly ConcurrentDictionary<string, string> _names = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> _spans;

    /// <summary>Initializes an empty table.</summary>
    public ConcurrentNameTable()
    {
        _spans = _names.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    /// <inheritdoc/>
    public override string Add(char[] array, int offset, int length)
    {
        return Get(array, offset, length) ?? Add(new string(array, offset, length));
    }

    /// <inheritdoc/>
    public override string Add(string array)
    {
        ArgumentNullException.ThrowIfNull(array);
        return array.Length == 0 ? string.Empty : _names.GetOrAdd(array, array);
    }

    /// <inheritdoc/>
    public override string? Get(char[] array, int offset, int length)
    {
        ArgumentNullException.ThrowIfNull(array);
        return length == 0 ? string.Empty : _spans.TryGetValue(array.AsSpan(offset, length), out string? name) ? name : null;
    }

    /// <inheritdoc/>
    public override string? Get(string array)
    {
        ArgumentNullException.ThrowIfNull(array);
        return array.Length == 0 ? string.Empty : _names.TryGetValue(array, out string? name) ? name : null;
    }
}
