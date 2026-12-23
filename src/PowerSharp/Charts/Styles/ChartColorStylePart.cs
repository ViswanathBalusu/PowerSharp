// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Charts;

/// <summary>The color style part of a chart (<c>cs:colorStyle</c>): the sequence of automatic colors and its variations.</summary>
public sealed class ChartColorStylePart : ChartElement
{
    private int _id;
    private ColorStyleMethod _method;

    internal ChartColorStylePart(int id, ColorStyleMethod method, string methodToken, IReadOnlyList<ColorSpec> colors, IReadOnlyList<ColorVariation> variations, byte[] content)
    {
        _id = id;
        _method = method;
        LoadedId = id;
        LoadedMethod = method;
        MethodToken = methodToken;
        Colors = colors;
        Variations = variations;
        Content = content;
    }

    /// <summary>Gets or sets the number of the color style (<c>@id</c>).</summary>
    public int Id
    {
        get => _id;
        set => ModelProperty.Set(this, ref _id, value);
    }

    /// <summary>Gets or sets how the colors are made (<c>@meth</c>).</summary>
    /// <exception cref="ArgumentException">The value set is <see cref="ColorStyleMethod.Unknown"/> and the file had a known method.</exception>
    public ColorStyleMethod Method
    {
        get => _method;
        set
        {
            if (value == ColorStyleMethod.Unknown && LoadedMethod != ColorStyleMethod.Unknown)
            {
                throw new ArgumentException("Unknown only stands for a method that a file has.", nameof(value));
            }

            ModelProperty.Set(this, ref _method, value);
        }
    }

    /// <summary>Gets the colors of the sequence.</summary>
    public IReadOnlyList<ColorSpec> Colors { get; }

    /// <summary>Gets the variations of the later cycles.</summary>
    public IReadOnlyList<ColorVariation> Variations { get; }

    internal int LoadedId { get; }

    internal ColorStyleMethod LoadedMethod { get; }

    internal string MethodToken { get; }

    internal byte[] Content { get; }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new ChartColorStylePart(LoadedId, LoadedMethod, MethodToken, Colors, Variations, Content) { _id = _id, _method = _method };
    }
}
