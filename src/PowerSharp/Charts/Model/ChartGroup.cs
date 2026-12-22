// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace PowerSharp.Charts;

/// <summary>A group of series that are drawn the same way on the same axes: one chart element of the plot area, such as <c>c:barChart</c> (spec 16 section 3.4).</summary>
[ModelHierarchy]
public abstract class ChartGroup : ChartElement
{
    private bool? _varyColors;
    private DataLabelSettings? _dataLabels;
    private ImmutableArray<uint> _axisIds = [];

    private protected ChartGroup(ChartGroupKind kind)
    {
        Kind = kind;
        SeriesList = new ChartElementList<ChartSeries>(this);
    }

    /// <summary>Gets the kind, which names the element.</summary>
    public ChartGroupKind Kind { get; }

    /// <summary>Gets the axis pair that the group plots on (spec 16 section 6.5). A group without axes is <see cref="AxisGroup.Primary"/>.</summary>
    public AxisGroup AxisGroup
    {
        get
        {
            if (_axisIds.Length < 2 || Parent is not PlotArea plotArea || plotArea.FindPrimaryGroup() is not { } primary || ReferenceEquals(primary, this))
            {
                return AxisGroup.Primary;
            }

            return primary._axisIds.Contains(_axisIds[0]) || primary._axisIds.Contains(_axisIds[1]) ? AxisGroup.Primary : AxisGroup.Secondary;
        }
    }

    /// <summary>Gets the axes: none for the pie family and most extended charts, two for the other kinds, and three for a 3D group with a series axis.</summary>
    public IReadOnlyList<ChartAxis> Axes => Parent is PlotArea plotArea ? [.. _axisIds.Select(plotArea.FindAxis).OfType<ChartAxis>()] : [];

    /// <summary>Gets the plotted series in plot order: by <see cref="ChartSeries.Order"/>, then by their place in the file. The filtered ones are in <see cref="FilteredSeries"/>.</summary>
    public IReadOnlyList<ChartSeries> Series => [.. SeriesList.Where(static series => !series.IsFiltered).OrderBy(static series => series.Order)];

    /// <summary>Gets the series that a chart filter hides (FR-CHM-045).</summary>
    public IReadOnlyList<ChartSeries> FilteredSeries => [.. SeriesList.Where(static series => series.IsFiltered)];

    /// <summary>Gets or sets a value indicating whether the points of a single series have different colors (<c>c:varyColors</c>), or <see langword="null"/> when the group does not say, which counts as <see langword="true"/>.</summary>
    public bool? VaryColors
    {
        get => _varyColors;
        set => ModelProperty.Set(this, ref _varyColors, value);
    }

    /// <summary>Gets the data labels that the series of the group inherit, or <see langword="null"/>.</summary>
    public DataLabelSettings? DataLabels => _dataLabels;

    /// <summary>Gets kind, grouping, direction and shape as one value.</summary>
    public virtual ChartGroupDescriptor Descriptor => new(Kind, null, null, null, null);

    /// <summary>Gets all series in file order, the filtered ones included.</summary>
    internal ChartElementList<ChartSeries> SeriesList { get; }

    /// <summary>Gets or sets the IDs of the axes, in file order.</summary>
    internal ImmutableArray<uint> AxisIds
    {
        get => _axisIds;
        set
        {
            if (!_axisIds.AsSpan().SequenceEqual(value.AsSpan()))
            {
                ModelProperty.WillSet(this, ref _axisIds);
                _axisIds = value;
                OnChanged(ChangeKind.Property);
            }
        }
    }

    /// <summary>Gets the effective <see cref="VaryColors"/> (spec 16 table 5.14.1).</summary>
    internal bool VariesColors => _varyColors ?? true;

    /// <inheritdoc/>
    internal override string DiagnosticName => Kind + " group";

    /// <summary>Gets the data labels of the group, adding them when there are none.</summary>
    /// <returns>The data labels.</returns>
    public DataLabelSettings GetOrCreateDataLabels()
    {
        if (_dataLabels is null)
        {
            SetPart(ref _dataLabels, new DataLabelSettings());
        }

        return _dataLabels!;
    }

    /// <summary>Removes the data labels of the group. The labels of its series stay.</summary>
    public void RemoveDataLabels()
    {
        SetPart(ref _dataLabels, null);
    }

    internal void LoadDataLabels(DataLabelSettings? labels)
    {
        SetPart(ref _dataLabels, labels);
    }

    internal sealed override ChartElement Copy(ChartCloner cloner)
    {
        ChartGroup copy = CopyGroup(cloner);
        copy._varyColors = _varyColors;
        copy._axisIds = _axisIds;
        copy._dataLabels = cloner.Child(copy, _dataLabels);
        cloner.Copy(SeriesList, copy.SeriesList);
        return copy;
    }

    /// <summary>Copies what the derived class adds.</summary>
    private protected abstract ChartGroup CopyGroup(ChartCloner cloner);

    /// <summary>Refuses a member that the kind does not have.</summary>
    private protected void Require(bool isSupported, string member)
    {
        if (!isSupported)
        {
            throw new InvalidOperationException("A chart group of the kind " + Kind + " does not support " + member + ".");
        }
    }

    /// <summary>Adds lines to a slot, or gives the ones that are there.</summary>
    private protected ChartLines ShowLines(ref ChartLines? slot)
    {
        if (slot is null)
        {
            SetPart(ref slot, new ChartLines());
        }

        return slot!;
    }
}
