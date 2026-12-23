// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Charts;

/// <summary>The chart style part of a chart (<c>cs:chartStyle</c>): the formatting that an application gives elements when they are added or reset. It does not change how the chart looks (FR-CHM-201).</summary>
public sealed class ChartStylePart : ChartElement
{
    private int _id;

    internal ChartStylePart(int id, IReadOnlyList<ChartStyleEntry> entries, byte[] content)
    {
        _id = id;
        LoadedId = id;
        Entries = entries;
        Content = content;
    }

    /// <summary>Gets or sets the number of the style (<c>@id</c>).</summary>
    public int Id
    {
        get => _id;
        set => ModelProperty.Set(this, ref _id, value);
    }

    /// <summary>Gets the entries in the order of the part.</summary>
    public IReadOnlyList<ChartStyleEntry> Entries { get; }

    internal int LoadedId { get; }

    internal byte[] Content { get; }

    /// <summary>Gets the entry of an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The entry, or <see langword="null"/> when the part has none.</returns>
    public ChartStyleEntry? Get(ChartStyleElement element)
    {
        return Entries.FirstOrDefault(entry => entry.Element == element);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new ChartStylePart(LoadedId, Entries, Content) { _id = _id };
    }
}
