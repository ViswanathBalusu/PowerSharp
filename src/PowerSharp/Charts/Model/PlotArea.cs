// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>The plot area (<c>c:plotArea</c>): the chart groups, the axes and the data table (spec 16 section 3.4).</summary>
public sealed class PlotArea : ChartElement
{
    private ManualLayout? _layout;
    private ChartElementFormat? _format;
    private ChartElementFormat? _surfaceFormat;
    private ChartDataTable? _dataTable;

    internal PlotArea()
    {
        GroupList = new ChartElementList<ChartGroup>(this);
        AxisList = new ChartElementList<ChartAxis>(this);
    }

    /// <summary>Gets or sets the position and size, or <see langword="null"/> for an automatic layout.</summary>
    /// <exception cref="ArgumentException">A mode is no member of its enumeration, or a number is not finite.</exception>
    public ManualLayout? Layout
    {
        get => _layout;
        set
        {
            ManualLayout.Validate(value, isPlotArea: true);
            _ = ModelProperty.Set(this, ref _layout, value);
        }
    }

    /// <summary>Gets the format of the plot area.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets the chart groups in file order. A chart that mixes types, or has a secondary axis, has several.</summary>
    public IReadOnlyList<ChartGroup> Groups => GroupList;

    /// <summary>Gets the axes in file order, the deleted ones included.</summary>
    public IReadOnlyList<ChartAxis> Axes => AxisList;

    /// <summary>Gets the data table below the chart, or <see langword="null"/>.</summary>
    public ChartDataTable? DataTable => _dataTable;

    /// <summary>Gets the format of the plot surface of an extended chart (<c>cx:plotSurface</c>), or <see langword="null"/>.</summary>
    public ChartElementFormat? SurfaceFormat => _surfaceFormat;

    internal ChartElementList<ChartGroup> GroupList { get; }

    internal ChartElementList<ChartAxis> AxisList { get; }

    /// <inheritdoc/>
    internal override string DiagnosticName => "PlotArea";

    /// <summary>Gets the axis of a role (spec 16 section 6.5).</summary>
    /// <param name="role">The role.</param>
    /// <returns>The axis, or <see langword="null"/>.</returns>
    public ChartAxis? GetAxis(AxisRole role)
    {
        ModelProperty.ThrowIfUndefined(role, nameof(role));
        foreach (ChartAxis axis in AxisList)
        {
            if (axis.Role == role)
            {
                return axis;
            }
        }

        return null;
    }

    /// <summary>Shows the data table.</summary>
    /// <returns>The data table: the one that the chart has, or a new one with all borders and legend keys.</returns>
    /// <exception cref="InvalidOperationException">A group of the chart has no data table, such as a pie.</exception>
    public ChartDataTable ShowDataTable()
    {
        if (_dataTable is null)
        {
            foreach (ChartGroup group in GroupList)
            {
                ChartKindCapabilities.Require(group, ChartSeriesFeatures.DataTable, "a data table");
            }

            SetPart(ref _dataTable, new ChartDataTable(isShown: true));
        }

        return _dataTable!;
    }

    /// <summary>Removes the data table.</summary>
    public void HideDataTable()
    {
        SetPart(ref _dataTable, null);
    }

    internal void LoadDataTable(ChartDataTable? table)
    {
        SetPart(ref _dataTable, table);
    }

    internal void LoadSurfaceFormat(ChartElementFormat? format)
    {
        SetPart(ref _surfaceFormat, format);
    }

    internal ChartAxis? FindAxis(uint id)
    {
        foreach (ChartAxis axis in AxisList)
        {
            if (axis.Id == id)
            {
                return axis;
            }
        }

        return null;
    }

    /// <summary>Gets the first group with axes, whose pair is the primary one.</summary>
    /// <returns>The group, or <see langword="null"/>.</returns>
    internal ChartGroup? FindPrimaryGroup()
    {
        foreach (ChartGroup group in GroupList)
        {
            if (group.AxisIds.Length >= 2)
            {
                return group;
            }
        }

        return null;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new PlotArea { _layout = _layout };
        copy._format = cloner.Child(copy, _format);
        copy._surfaceFormat = cloner.Child(copy, _surfaceFormat);
        copy._dataTable = cloner.Child(copy, _dataTable);
        cloner.Copy(GroupList, copy.GroupList);
        cloner.Copy(AxisList, copy.AxisList);
        return copy;
    }
}
