// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Measures the legend and places its entries (spec 17 section 6.4.2), as measured in PowerPoint
/// (T17.09.02).
/// </summary>
internal sealed class LegendLayouter
{

    // The rows of a legend with a declared size may be a little closer than its lines are high.
    private const double MinRowLineHeights = 0.92;

    private readonly ChartLegendInput _legend;
    private readonly ChartLayoutParameters _parameters;
    private readonly List<Entry> _entries = [];
    private readonly double _widest;
    private readonly double _sum;
    private readonly double _rowPitch;

    internal LegendLayouter(ChartLegendInput legend, ChartTextMeasurer text, ChartRect chart, ChartRect content, ChartLayoutParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(legend);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameters);
        _legend = legend;
        _parameters = parameters;
        // One line key makes the place of all keys as wide as its own.
        bool hasLine = legend.Entries.Any(static entry => entry.Key is ChartLegendKeyKind.Line or ChartLegendKeyKind.Gradient);
        double limit = legend.IsVertical ? (parameters.LegendMaxWidthFraction * chart.Width) - (parameters.LegendSidePadding / 2) : parameters.LegendMaxRowWidthFraction * chart.Width;
        foreach (ChartLegendEntryInput item in legend.Entries)
        {
            ChartTextBlock block = text.Measure(item.Text, rotationDegrees: 0);
            double key = block.LineHeight * parameters.LegendKeyLineHeights;
            double slot = hasLine ? parameters.LegendLineKeySlot : 2 * key;
            if (block.TextWidth + slot > limit)
            {
                block = text.Measure(item.Text, Math.Max(limit - slot, key), rotationDegrees: 0);
            }

            _entries.Add(new Entry(item, block, hasLine && item.Key != ChartLegendKeyKind.Circle ? parameters.LegendLineKeyLength : key, key, slot));
            _widest = Math.Max(_widest, block.TextWidth + slot);
            _sum += block.TextWidth + slot;
            _rowPitch = Math.Max(_rowPitch, block.TextHeight + parameters.LegendRowGap);
        }

        Measure(chart, content);
    }

    /// <summary>Gets the automatic width.</summary>
    internal double Width { get; private set; }

    /// <summary>Gets the automatic height.</summary>
    internal double Height { get; private set; }

    /// <summary>Gets the height that the legend would need for all entries in the columns in which they were placed.</summary>
    internal double NeededHeight { get; private set; }

    /// <summary>Places the entries in the automatic size.</summary>
    internal ChartPlacedLegend Place(ChartRect bounds)
    {
        double half = (_parameters.LegendRowGap / 2) + (_legend.IsVertical ? 0 : _parameters.LegendEndPadding);
        ImmutableArray<ChartPlacedLegendEntry>.Builder placed = ImmutableArray.CreateBuilder<ChartPlacedLegendEntry>();
        if (_legend.IsVertical)
        {
            NeededHeight = _entries.Count * _rowPitch;
            double y = bounds.Y + half;
            foreach (Entry entry in _entries)
            {
                if (y + entry.Text.TextHeight > bounds.Bottom)
                {
                    break;
                }

                placed.Add(entry.Place(bounds.X + _parameters.LegendSideInset, y));
                y += _rowPitch;
            }

            return Create(bounds, placed);
        }

        int columns = GetColumns(bounds.Width);
        if (columns >= _entries.Count)
        {
            PlaceRow(bounds, bounds.Y + half, placed);
            return Create(bounds, placed);
        }

        NeededHeight = (DivideUp(_entries.Count, columns) * _rowPitch) + (2 * _parameters.LegendEndPadding);
        int rows = (int)Math.Round((bounds.Height - (2 * _parameters.LegendEndPadding)) / _rowPitch, MidpointRounding.AwayFromZero);
        for (int i = 0; i < Math.Min(_entries.Count, (long)rows * columns); i++)
        {
            placed.Add(_entries[i].Place(bounds.X + (i % columns * _widest), bounds.Y + half + (i / columns * _rowPitch)));
        }

        return Create(bounds, placed);
    }

    /// <summary>Places the entries in a size that the file declares: in rows as wide as it allows, which share its height.</summary>
    internal ChartPlacedLegend PlaceIn(ChartRect bounds)
    {
        ImmutableArray<ChartPlacedLegendEntry>.Builder placed = ImmutableArray.CreateBuilder<ChartPlacedLegendEntry>();
        if (_entries.Count == 0)
        {
            return Create(bounds, placed);
        }

        double line = _rowPitch - _parameters.LegendRowGap;
        if (_entries.Count * _widest <= bounds.Width)
        {
            PlaceRow(bounds, bounds.CenterY - (line / 2), placed);
            return Create(bounds, placed);
        }

        int columns = Compact(Math.Max(1, (int)(bounds.Width / _widest)));
        int rows = DivideUp(_entries.Count, columns);
        NeededHeight = rows * MinRowLineHeights * line;
        rows = Math.Clamp((int)(bounds.Height / (MinRowLineHeights * line)), 1, rows);
        double width = bounds.Width / columns;
        double height = bounds.Height / rows;
        for (int i = 0; i < Math.Min(_entries.Count, (long)rows * columns); i++)
        {
            Entry entry = _entries[i];
            double x = Math.Max(0, (width - _widest) / 2);
            placed.Add(entry.Place(bounds.X + (i % columns * width) + x, bounds.Y + (i / columns * height) + ((height - entry.Text.TextHeight) / 2)));
        }

        return Create(bounds, placed);
    }

    private void Measure(ChartRect chart, ChartRect content)
    {
        if (_entries.Count == 0)
        {
            return;
        }

        if (_legend.IsVertical)
        {
            Width = _widest + _parameters.LegendSidePadding;

            // All rows are as high as the highest one. An entry that is higher than the chart is shown as far as there is space.
            int visible = Math.Min(_entries.Count, (int)(content.Height / _rowPitch));
            Height = visible > 0 ? visible * _rowPitch : content.Height;
            return;
        }

        double limit = _parameters.LegendMaxRowWidthFraction * chart.Width;
        if (_sum <= limit)
        {
            Width = Math.Min(_sum * (1 + _parameters.LegendRowSpaceFraction), limit);
            Height = _rowPitch + (2 * _parameters.LegendEndPadding);
            return;
        }

        int columns = Compact(Math.Max(1, (int)(limit / _widest)));
        int rows = DivideUp(_entries.Count, columns);
        int most = Math.Max(1, (int)(((_parameters.LegendMaxHeightFraction * chart.Height) + (_parameters.LegendRowGap / 4)) / _rowPitch));
        Width = columns * _widest;
        Height = (Math.Min(rows, most) * _rowPitch) - (rows > 1 ? _parameters.LegendRowGap / 4 : 0) + (2 * _parameters.LegendEndPadding);
    }

    private void PlaceRow(ChartRect bounds, double y, ImmutableArray<ChartPlacedLegendEntry>.Builder placed)
    {
        double gap = Math.Max(0, (bounds.Width - _sum) / (_entries.Count + 1));
        double x = bounds.X + gap;
        foreach (Entry entry in _entries)
        {
            placed.Add(entry.Place(x, y));
            x += entry.Width + gap;
        }
    }

    private ChartPlacedLegend Create(ChartRect bounds, ImmutableArray<ChartPlacedLegendEntry>.Builder placed)
    {
        return new ChartPlacedLegend(bounds, _legend.Style, placed.ToImmutable(), _entries.Count - placed.Count);
    }

    private int GetColumns(double width)
    {
        return _sum <= width * (1 + 1e-9) ? _entries.Count : Math.Max(1, (int)Math.Round(width / _widest, MidpointRounding.AwayFromZero));
    }

    // As few columns as the number of rows needs.
    private int Compact(int columns)
    {
        return DivideUp(_entries.Count, DivideUp(_entries.Count, columns));
    }

    private static int DivideUp(int count, int by)
    {
        return (count + by - 1) / by;
    }

    private sealed record Entry(ChartLegendEntryInput Input, ChartTextBlock Text, double KeyWidth, double Key, double Slot)
    {
        internal double Width => Text.TextWidth + Slot;

        internal ChartPlacedLegendEntry Place(double x, double y)
        {
            var key = new ChartRect(x + ((Slot - KeyWidth) / 2), y + (Key / 2), KeyWidth, Key);
            var text = new ChartRect(x + Slot, y, Text.TextWidth, Text.TextHeight);
            return new ChartPlacedLegendEntry(Input, new ChartRect(x, y, Width, Text.TextHeight), key, new ChartPlacedText(Text, text, ChartElementStyle.None));
        }
    }
}
