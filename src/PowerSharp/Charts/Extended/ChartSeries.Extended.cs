// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;

namespace PowerSharp.Charts;

public sealed partial class ChartSeries
{
    private ExtendedSeriesSettings? _extended;
    private ChartElementList<DataPointFormat>? _branchPoints;
    private ChartElementList<DataLabel>? _branchLabels;

    /// <summary>Gets the settings for the layout of the series of an extended chart, or <see langword="null"/> for a series of a classic one.</summary>
    public ExtendedSeriesSettings? Extended => GroupOrNull is ExtendedChartGroup group ? Part(ref _extended, () => ExtendedSeriesSettings.Create(group.Layout)) : _extended;

    /// <summary>Gets or sets the data block that the file names, or <see langword="null"/>.</summary>
    internal uint? DataBlockId { get; set; }

    /// <summary>Gets or sets the axes that the file names, or a default array for a new series, which has those of the group.</summary>
    internal ImmutableArray<uint>? ExtendedAxisIds { get; set; }

    /// <summary>Gets the formats of the branches of a treemap or sunburst, by indices whose numbering no standard tells.</summary>
    internal ChartElementList<DataPointFormat> BranchPoints => _branchPoints ??= new ChartElementList<DataPointFormat>(this);

    /// <summary>Gets the labels of the branches of a treemap or sunburst.</summary>
    internal ChartElementList<DataLabel> BranchLabels => _branchLabels ??= new ChartElementList<DataLabel>(this);

    /// <summary>Takes the settings that were read.</summary>
    /// <param name="settings">The detached settings.</param>
    internal void LoadExtended(ExtendedSeriesSettings settings)
    {
        SetPart(ref _extended, settings);
    }

    private void CopyExtended(ChartSeries copy, ChartCloner cloner)
    {
        copy.DataBlockId = DataBlockId;
        copy.ExtendedAxisIds = ExtendedAxisIds;
        copy._extended = cloner.Child(copy, _extended);
        if (_branchPoints is not null)
        {
            cloner.Copy(_branchPoints, copy.BranchPoints);
        }

        if (_branchLabels is not null)
        {
            cloner.Copy(_branchLabels, copy.BranchLabels);
        }
    }
}
