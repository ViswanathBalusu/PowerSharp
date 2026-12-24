// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Formats.Odf.Charts;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Xml;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// The local table of a chart that is written: the values of the chart, one column for each dimension of a series, after a column with the categories
/// (FR-ODP-383). The first row has the names of the series.
/// </summary>
internal sealed class OdfChartTable
{
    /// <summary>The most cells that a reader of ODF charts accepts (FR-ODP-450).</summary>
    public const long MaxCells = 1_000_000;

    private readonly List<(string? Name, Func<int, ChartValue> Get, int Count)> _columns = [];
    private ChartValues? _categories;
    private int _rows = 1;

    /// <summary>Gets the number of cells.</summary>
    public long CellCount => (_columns.Count + 1L) * (_rows + 1L);

    /// <summary>Gives the table its categories.</summary>
    /// <param name="categories">The categories. Several levels are in one cell, as LibreOffice has them.</param>
    /// <returns>The address of the cells.</returns>
    public string SetCategories(ChartValues categories)
    {
        ArgumentNullException.ThrowIfNull(categories);
        _categories = categories;
        _rows = Math.Max(_rows, categories.PointCount);
        return LocalRange.Format(1, 0, Math.Max(categories.PointCount, 1), 0);
    }

    /// <summary>Adds a column of values.</summary>
    /// <param name="values">The values.</param>
    /// <param name="name">The name of the series, or <see langword="null"/>.</param>
    /// <returns>The addresses of the values and of the name.</returns>
    public (string Values, string Name) Add(ChartValues values, string? name)
    {
        ArgumentNullException.ThrowIfNull(values);
        return Add(index => values[index], values.PointCount, name);
    }

    /// <summary>Adds a column of values.</summary>
    /// <param name="get">Gets a value.</param>
    /// <param name="count">The number of values.</param>
    /// <param name="name">The name of the series, or <see langword="null"/>.</param>
    /// <returns>The addresses of the values and of the name.</returns>
    public (string Values, string Name) Add(Func<int, ChartValue> get, int count, string? name)
    {
        _columns.Add((name, get, count));
        _rows = Math.Max(_rows, count);
        int column = _columns.Count;
        return (LocalRange.Format(1, column, Math.Max(count, 1), column), LocalRange.Format(0, column, 0, column));
    }

    /// <summary>Writes the table.</summary>
    /// <param name="xml">The writer, inside the <c>chart:chart</c>.</param>
    public void Write(XmlWriter xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        Start(xml, "table");
        MasterPageWriter.Attribute(xml, OdfNamespace.Table, "name", LocalTable.Name);
        Start(xml, "table-header-columns");
        Start(xml, "table-column");
        xml.WriteEndElement();
        xml.WriteEndElement();
        if (_columns.Count > 0)
        {
            Start(xml, "table-columns");
            Start(xml, "table-column");
            MasterPageWriter.Attribute(xml, OdfNamespace.Table, "number-columns-repeated", _columns.Count.ToString(CultureInfo.InvariantCulture));
            xml.WriteEndElement();
            xml.WriteEndElement();
        }

        Start(xml, "table-header-rows");
        Start(xml, "table-row");
        WriteText(xml, null);
        foreach ((string? name, _, _) in _columns)
        {
            WriteText(xml, name);
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
        Start(xml, "table-rows");
        for (int row = 0; row < _rows; row++)
        {
            Start(xml, "table-row");
            WriteCategory(xml, row);
            foreach ((_, Func<int, ChartValue> get, int count) in _columns)
            {
                WriteValue(xml, row < count ? get(row) : ChartValue.Blank);
            }

            xml.WriteEndElement();
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static void Start(XmlWriter xml, string localName)
    {
        MasterPageWriter.Start(xml, OdfNamespace.Table, localName);
    }

    private static void WriteText(XmlWriter xml, string? text)
    {
        Start(xml, "table-cell");
        if (!string.IsNullOrEmpty(text))
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Office, "value-type", "string");
        }

        WriteParagraph(xml, text);
        xml.WriteEndElement();
    }

    private static void WriteValue(XmlWriter xml, ChartValue value)
    {
        switch (value.Kind)
        {
            case ChartValueKind.Number:
                string number = value.Number.ToString("R", CultureInfo.InvariantCulture);
                Start(xml, "table-cell");
                MasterPageWriter.Attribute(xml, OdfNamespace.Office, "value-type", "float");
                MasterPageWriter.Attribute(xml, OdfNamespace.Office, "value", number);
                WriteParagraph(xml, number);
                xml.WriteEndElement();
                break;
            case ChartValueKind.Text or ChartValueKind.Error:
                WriteText(xml, value.Text);
                break;
            default:
                WriteText(xml, null);
                break;
        }
    }

    private static void WriteParagraph(XmlWriter xml, string? text)
    {
        MasterPageWriter.Start(xml, OdfNamespace.Text, "p");
        MasterPageWriter.WriteLine(xml, OdfPageText.Clean(text ?? string.Empty));
        xml.WriteEndElement();
    }

    private void WriteCategory(XmlWriter xml, int row)
    {
        if (_categories is not { LevelCount: > 1 } categories)
        {
            WriteValue(xml, _categories is { } single && row < single.PointCount ? single[row] : ChartValue.Blank);
            return;
        }

        // The outermost level is first; a level that goes on from the row before is empty.
        Start(xml, "table-cell");
        MasterPageWriter.Attribute(xml, OdfNamespace.Office, "value-type", "string");
        MasterPageWriter.Start(xml, OdfNamespace.Text, "list");
        for (int level = categories.LevelCount - 1; level >= 0; level--)
        {
            MasterPageWriter.Start(xml, OdfNamespace.Text, "list-item");
            WriteParagraph(xml, row < categories.PointCount ? categories.Content.GetText(row, level) : null);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
    }
}
