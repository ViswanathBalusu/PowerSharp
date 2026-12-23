// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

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
    internal int PointIndex { get; private set; }

    /// <summary>Gets a value indicating whether the file needs a <c>cx:dataPt</c> for the node.</summary>
    internal bool IsPointDeclared => HasPreserved || _format is { IsDeclared: true };

    long ISparseChartElement.Key => GetKey(PointIndex, Level);

    bool ISparseChartElement.IsDeclared => HasPreserved || _label is not null || _format is { IsDeclared: true };

    /// <summary>Gets the key of a node: its first point, then its level.</summary>
    internal static long GetKey(int pointIndex, int level)
    {
        return ((long)pointIndex << 32) | (uint)level;
    }

    internal void LoadIndex(int pointIndex)
    {
        PointIndex = pointIndex;
    }

    /// <summary>Takes the content of the <c>cx:dataPt</c> of the node.</summary>
    /// <param name="point">What was read, before the number of the node was known.</param>
    internal void LoadPoint(DataPointFormat point)
    {
        var cloner = new ChartCloner();
        _format = cloner.Child(this, point.Format);
        ReadChildren = point.ReadChildren;
        ReadExtensions = point.ReadExtensions;
        ReadAttributes = point.ReadAttributes;
        CopyKeptChildren(point, cloner);
        TextCloning.CopyPreserved(point, this, null);
    }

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
