// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>The symbol of a marker (<c>c:symbol</c>).</summary>
public enum MarkerSymbol
{
    /// <summary>The symbol of the series index.</summary>
    Auto = 0,

    /// <summary>A circle.</summary>
    Circle = 1,

    /// <summary>A long bar.</summary>
    Dash = 2,

    /// <summary>A diamond.</summary>
    Diamond = 3,

    /// <summary>A short bar.</summary>
    Dot = 4,

    /// <summary>No marker.</summary>
    None = 5,

    /// <summary>The picture of the fill.</summary>
    Picture = 6,

    /// <summary>A plus sign.</summary>
    Plus = 7,

    /// <summary>A square.</summary>
    Square = 8,

    /// <summary>A star.</summary>
    Star = 9,

    /// <summary>A triangle.</summary>
    Triangle = 10,

    /// <summary>An X.</summary>
    X = 11,
}

/// <summary>The marker of the points of a series (<c>c:marker</c>).</summary>
public sealed class Marker : ChartElement
{
    private MarkerSymbol _symbol;
    private int? _size;
    private ChartElementFormat? _format;

    internal Marker()
    {
    }

    /// <summary>Gets or sets the symbol.</summary>
    public MarkerSymbol Symbol
    {
        get => _symbol;
        set => SetEnum(ref _symbol, value);
    }

    /// <summary>Gets or sets the size in points, from 2 to 72, or <see langword="null"/> when it is automatic.</summary>
    public int? Size
    {
        get => _size;
        set => SetInRange(ref _size, value, 2, 72);
    }

    /// <summary>Gets the format.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new Marker { _symbol = _symbol, _size = _size };
        copy._format = cloner.Child(copy, _format);
        return copy;
    }
}
