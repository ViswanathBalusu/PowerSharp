// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>The table with the values below a chart (<c>c:dTable</c>).</summary>
public sealed class ChartDataTable : ChartElement
{
    private bool _showHorizontalBorder;
    private bool _showVerticalBorder;
    private bool _showOutline;
    private bool _showLegendKeys;
    private ChartElementFormat? _format;
    private ChartTextFormat? _textFormat;

    /// <summary>Initializes a detached table.</summary>
    /// <param name="isShown">Whether it has all borders and the legend keys; a file that declares none has none.</param>
    internal ChartDataTable(bool isShown = false)
    {
        _showHorizontalBorder = isShown;
        _showVerticalBorder = isShown;
        _showOutline = isShown;
        _showLegendKeys = isShown;
    }

    /// <summary>Gets or sets a value indicating whether lines separate the rows.</summary>
    public bool ShowHorizontalBorder
    {
        get => _showHorizontalBorder;
        set => ModelProperty.Set(this, ref _showHorizontalBorder, value);
    }

    /// <summary>Gets or sets a value indicating whether lines separate the columns.</summary>
    public bool ShowVerticalBorder
    {
        get => _showVerticalBorder;
        set => ModelProperty.Set(this, ref _showVerticalBorder, value);
    }

    /// <summary>Gets or sets a value indicating whether the table has an outline.</summary>
    public bool ShowOutline
    {
        get => _showOutline;
        set => ModelProperty.Set(this, ref _showOutline, value);
    }

    /// <summary>Gets or sets a value indicating whether the names of the series have the keys of the legend.</summary>
    public bool ShowLegendKeys
    {
        get => _showLegendKeys;
        set => ModelProperty.Set(this, ref _showLegendKeys, value);
    }

    /// <summary>Gets the format.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets the text format.</summary>
    public ChartTextFormat TextFormat => Part(ref _textFormat, static () => new ChartTextFormat());

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ChartDataTable
        {
            _showHorizontalBorder = _showHorizontalBorder,
            _showVerticalBorder = _showVerticalBorder,
            _showOutline = _showOutline,
            _showLegendKeys = _showLegendKeys,
        };
        copy._format = cloner.Child(copy, _format);
        copy._textFormat = cloner.Child(copy, _textFormat);
        return copy;
    }
}
