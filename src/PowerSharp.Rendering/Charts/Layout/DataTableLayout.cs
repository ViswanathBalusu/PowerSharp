// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace PowerSharp.Rendering.Charts;

/// <summary>Measures and places the data table (T17.03.04, FR-CHR-017, SR-CHR-006, spec 17 section 6.2.4), as measured in PowerPoint.</summary>
internal sealed class DataTableLayout
{
    private readonly ChartDataTableInput _table;
    private readonly ChartTextMeasurer _text;
    private readonly ChartLayoutParameters _parameters;
    private readonly ChartTextBlock[] _names;
    private readonly double _keyWidth;
    private readonly double _keySlot;
    private readonly double _padding;

    internal DataTableLayout(ChartDataTableInput table, ChartTextMeasurer text, ChartRect chart, ChartLayoutParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameters);
        _table = table;
        _text = text;
        _parameters = parameters;
        bool hasLine = table.Rows.Any(static row => row.Key == ChartLegendKeyKind.Line);
        double key = text.Measure(new ChartTextInput("0", table.Text), rotationDegrees: 0).TextHeight * parameters.LegendKeyLineHeights;
        (_keyWidth, _keySlot) = !table.HasKeys ? (0, 0) : hasLine ? (parameters.LegendLineKeyLength, parameters.LegendLineKeySlot) : (key, 2 * key);
        _padding = table.HasKeys ? parameters.LegendSidePadding / 2 : parameters.DataTableNamePadding;
        double limit = (chart.Width * parameters.LegendMaxWidthFraction) - parameters.LegendSidePadding - _keySlot;
        _names = [.. table.Rows.Select(row => Fit(row.Name, limit))];
        NamesWidth = _names.Select(static name => name.TextWidth).DefaultIfEmpty(0).Max() + _padding + _keySlot;
    }

    /// <summary>Gets the width of the column of the names.</summary>
    internal double NamesWidth { get; }

    /// <summary>Gets the space that the table takes around the inner plot area: the names at the left and the rows below.</summary>
    internal ChartInsets Measure(double plotWidth)
    {
        return new ChartInsets(_parameters.DataTableLeftInset + NamesWidth, 0, 0, GetHeights(GetHeader(plotWidth)).Sum());
    }

    /// <summary>Places the table under the inner plot area, whose slots are its columns.</summary>
    internal ChartPlacedDataTable Place(ChartRect plot)
    {
        ChartTextBlock[] header = GetHeader(plot.Width);
        double left = plot.X - NamesWidth;
        double column = header.Length > 0 ? plot.Width / header.Length : plot.Width;
        ImmutableArray<double>.Builder rows = ImmutableArray.CreateBuilder<double>();
        ImmutableArray<ChartPlacedText>.Builder texts = ImmutableArray.CreateBuilder<ChartPlacedText>();
        ImmutableArray<ChartRect>.Builder keys = ImmutableArray.CreateBuilder<ChartRect>();
        double top = plot.Bottom;
        rows.Add(top);
        List<double> heights = GetHeights(header);
        for (int row = 0; row < heights.Count; row++)
        {
            double height = heights[row];
            if (row > 0)
            {
                ChartTextBlock name = _names[row - 1];
                Add(name, new ChartRect(left + _keySlot + (_padding / 2), top, name.TextWidth, height));
                if (_table.HasKeys)
                {
                    double side = name.LineHeight * _parameters.LegendKeyLineHeights;
                    keys.Add(new ChartRect(left + ((_keySlot - _keyWidth) / 2), top + ((height - name.TextHeight + name.LineHeight - side) / 2), _keyWidth, side));
                }
            }

            for (int i = 0; i < header.Length; i++)
            {
                Add(row == 0 ? header[i] : _text.Measure(_table.Rows[row - 1].Cells[i], rotationDegrees: 0), new ChartRect(plot.X + (i * column), top, column, height));
            }

            top += height;
            rows.Add(top);
        }

        return new ChartPlacedDataTable(_table, ChartRect.FromEdges(left, plot.Bottom, plot.Right, top), plot.X, rows.ToImmutable(), texts.ToImmutable(), keys.ToImmutable());

        void Add(ChartTextBlock text, ChartRect cell)
        {
            texts.Add(new ChartPlacedText(text, cell, ChartElementStyle.None));
        }
    }

    private ChartTextBlock[] GetHeader(double plotWidth)
    {
        double column = _table.Header.IsEmpty ? 0 : plotWidth / _table.Header.Length;
        return [.. _table.Header.Select(label => Fit(label, column))];
    }

    private List<double> GetHeights(ChartTextBlock[] header)
    {
        double line = _text.Measure(new ChartTextInput("0", _table.Text), rotationDegrees: 0).TextHeight;
        List<double> heights = [Math.Max(line, header.Select(static label => label.TextHeight).DefaultIfEmpty(0).Max()) + _parameters.DataTableRowPadding];
        heights.AddRange(_names.Select(name => Math.Max(line, name.TextHeight) + _parameters.DataTableRowPadding));
        return heights;
    }

    private ChartTextBlock Fit(ChartTextInput text, double width)
    {
        ChartTextBlock block = _text.Measure(text, rotationDegrees: 0);
        return block.TextWidth > width && width > 1 ? _text.Measure(text, width, rotationDegrees: 0) : block;
    }
}
