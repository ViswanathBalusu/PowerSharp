// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Charts;

/// <summary>The unit that the labels of a value axis are divided by (<c>c:dispUnits</c>), with an optional label.</summary>
public sealed class DisplayUnits : ChartElement
{
    private ChartTitle? _label;

    /// <summary>Initializes a built-in unit.</summary>
    /// <param name="builtIn">The unit.</param>
    /// <param name="showLabel">Whether the axis names the unit.</param>
    public DisplayUnits(BuiltInDisplayUnit builtIn, bool showLabel)
        : this(Defined(builtIn), null, showLabel ? new ChartTitle() : null)
    {
    }

    /// <summary>Initializes a unit of its own.</summary>
    /// <param name="custom">The divisor.</param>
    /// <param name="showLabel">Whether the axis names the unit.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="custom"/> is not a finite number greater than zero.</exception>
    public DisplayUnits(double custom, bool showLabel)
        : this(null, Positive(custom), showLabel ? new ChartTitle() : null)
    {
    }

    /// <summary>Initializes the unit of a file, which can lack both the unit and the divisor.</summary>
    /// <param name="builtIn">The unit, or <see langword="null"/>.</param>
    /// <param name="custom">The divisor, or <see langword="null"/>.</param>
    /// <param name="label">The detached label, or <see langword="null"/>.</param>
    internal DisplayUnits(BuiltInDisplayUnit? builtIn, double? custom, ChartTitle? label)
    {
        BuiltIn = builtIn;
        Custom = custom;
        _label = label is null ? null : Adopt(label);
    }

    /// <summary>Gets the built-in unit, or <see langword="null"/> for one of its own.</summary>
    public BuiltInDisplayUnit? BuiltIn { get; private set; }

    /// <summary>Gets the divisor of a unit of its own, or <see langword="null"/>.</summary>
    public double? Custom { get; private set; }

    /// <summary>Gets the label, or <see langword="null"/> when the axis does not name the unit. A label without a text shows the name of the unit.</summary>
    public ChartTitle? Label => _label;

    /// <summary>Gets or sets a value indicating whether the axis names the unit.</summary>
    public bool ShowLabel
    {
        get => _label is not null;
        set
        {
            if (value != ShowLabel)
            {
                SetPart(ref _label, value ? new ChartTitle() : null);
            }
        }
    }

    /// <summary>Takes the content of the file.</summary>
    /// <param name="builtIn">The unit, or <see langword="null"/>.</param>
    /// <param name="custom">The divisor, or <see langword="null"/>.</param>
    /// <param name="label">The detached label, or <see langword="null"/>.</param>
    internal void Load(BuiltInDisplayUnit? builtIn, double? custom, ChartTitle? label)
    {
        BuiltIn = builtIn;
        Custom = custom;
        SetPart(ref _label, label);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new DisplayUnits(BuiltIn, Custom, _label is null ? null : cloner.Clone(_label));
    }

    private static BuiltInDisplayUnit? Defined(BuiltInDisplayUnit builtIn)
    {
        ModelProperty.ThrowIfUndefined(builtIn, nameof(builtIn));
        return builtIn;
    }

    private static double? Positive(double custom)
    {
        ThrowIfNotPositive(custom);
        return custom;
    }
}
