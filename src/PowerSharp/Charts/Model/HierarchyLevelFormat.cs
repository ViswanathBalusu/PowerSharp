// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>The format and the label of an ancestor of a point of a treemap or sunburst (FR-CHM-094).</summary>
public sealed class HierarchyLevelFormat : ChartElement, ISparseChartElement
{
    private ChartElementFormat? _format;
    private DataLabel? _label;

    internal HierarchyLevelFormat(int pointIndex, int level)
    {
        PointIndex = pointIndex;
        Level = level;
    }

    /// <summary>Gets the level of the ancestor; 1 is the parent of the point.</summary>
    public int Level { get; }

    /// <summary>Gets the format.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets the label, or <see langword="null"/>.</summary>
    public DataLabel? Label => _label;

    /// <summary>Gets the index of the first point below the ancestor.</summary>
    internal int PointIndex { get; }

    long ISparseChartElement.Key => ((long)PointIndex << 32) | (uint)Level;

    bool ISparseChartElement.IsDeclared => HasPreserved || _label is not null || _format is { IsDeclared: true };

    internal void LoadLabel(DataLabel? label)
    {
        SetPart(ref _label, label);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new HierarchyLevelFormat(PointIndex, Level);
        copy._format = cloner.Child(copy, _format);
        copy._label = cloner.Child(copy, _label);
        return copy;
    }
}
