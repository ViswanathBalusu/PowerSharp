// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>
/// The object table of a metafile (FR-IMG-395). It holds pens, brushes, fonts, palettes and regions by index and never more than the
/// number of handles that the header states or <see cref="ImageLimits.MaxMetafileObjects"/>. Entries are stored sparsely, so a header
/// that states many handles costs nothing.
/// </summary>
internal sealed class ObjectTable
{
    private readonly Dictionary<int, object> _objects = [];
    private readonly SortedSet<int> _freed = [];
    private readonly int _capacity;
    private int _next;

    internal ObjectTable(int handles, int limit)
    {
        _capacity = Math.Min(handles, limit);
    }

    /// <summary>Sets the object of an index of an EMF table; index 0 is the metafile itself.</summary>
    internal bool TrySet(uint index, object value)
    {
        if (index == 0 || index >= (uint)_capacity)
        {
            return false;
        }

        _objects[(int)index] = value;
        return true;
    }

    /// <summary>Adds an object at the lowest free index, as GDI does for WMF (FR-IMG-482).</summary>
    internal bool TryAdd(object value)
    {
        int index;
        if (_freed.Count > 0)
        {
            index = _freed.Min;
            _ = _freed.Remove(index);
        }
        else if (_next < _capacity)
        {
            index = _next++;
        }
        else
        {
            return false;
        }

        _objects[index] = value;
        return true;
    }

    internal object? Get(uint index)
    {
        return index <= int.MaxValue && _objects.TryGetValue((int)index, out object? value) ? value : null;
    }

    internal object? Remove(uint index)
    {
        if (index <= int.MaxValue && _objects.Remove((int)index, out object? value))
        {
            _ = _freed.Add((int)index);
            return value;
        }

        return null;
    }
}
