// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Charts;

/// <summary>How a picture fills a shape of a chart (<c>c:pictureFormat</c>).</summary>
public enum PictureFormat
{
    /// <summary>One picture fills the shape.</summary>
    Stretch = 0,

    /// <summary>Pictures in their own proportions are stacked.</summary>
    Stack = 1,

    /// <summary>Pictures are stacked, each for <see cref="PictureOptions.StackUnit"/> units.</summary>
    StackScale = 2,
}

/// <summary>How a picture fill is applied to the shapes of a chart (<c>c:pictureOptions</c>).</summary>
public sealed record PictureOptions
{
    private readonly double _stackUnit = 1;

    /// <summary>Gets a value indicating whether the front has the picture.</summary>
    public bool ApplyToFront { get; init; } = true;

    /// <summary>Gets a value indicating whether the sides have the picture.</summary>
    public bool ApplyToSides { get; init; } = true;

    /// <summary>Gets a value indicating whether the ends have the picture.</summary>
    public bool ApplyToEnd { get; init; } = true;

    /// <summary>Gets how the picture fills the shape.</summary>
    public PictureFormat Format { get; init; } = PictureFormat.Stretch;

    /// <summary>Gets how many units of the value axis a picture stands for, for <see cref="PictureFormat.StackScale"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number greater than zero.</exception>
    public double StackUnit
    {
        get => _stackUnit;
        init
        {
            if (!(value > 0 && double.IsFinite(value)))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The stack unit must be a finite number greater than zero.");
            }

            _stackUnit = value;
        }
    }
}

/// <summary>The floor or a wall of a 3D chart (<c>c:floor</c>, <c>c:sideWall</c>, <c>c:backWall</c>).</summary>
public sealed class ChartSurface : ChartElement
{
    private int? _thickness;
    private ChartElementFormat? _format;
    private PictureOptions? _pictureOptions;

    internal ChartSurface()
    {
    }

    /// <summary>Gets or sets the thickness in percent of the largest dimension of the plot area, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int? Thickness
    {
        get => _thickness;
        set => SetInRange(ref _thickness, value, 0, int.MaxValue);
    }

    /// <summary>Gets the format.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets or sets how a picture fills the surface, or <see langword="null"/>.</summary>
    public PictureOptions? PictureOptions
    {
        get => _pictureOptions;
        set => ModelProperty.Set(this, ref _pictureOptions, value);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ChartSurface { _thickness = _thickness, _pictureOptions = _pictureOptions };
        copy._format = cloner.Child(copy, _format);
        return copy;
    }
}
