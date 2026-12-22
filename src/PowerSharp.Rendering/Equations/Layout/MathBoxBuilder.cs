// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>Collects placed boxes and measures the box that holds them.</summary>
internal sealed class MathBoxBuilder
{
    private readonly List<MathPositionedBox> _children = [];

    /// <summary>Gets the top of the content above the baseline; negative infinity before the first box.</summary>
    public float Ascent { get; private set; } = float.NegativeInfinity;

    /// <summary>Gets the bottom of the content below the baseline; negative infinity before the first box.</summary>
    public float Descent { get; private set; } = float.NegativeInfinity;

    /// <summary>Adds a box. An empty box without extent does not change the metrics.</summary>
    /// <param name="box">The box.</param>
    /// <param name="x">The left edge.</param>
    /// <param name="y">How far the baseline of the box lies below the baseline of the parent.</param>
    public void Add(MathLayoutBox box, float x, float y = 0)
    {
        _children.Add(new MathPositionedBox(x, y, box));
        if (box.Width > 0 || box.Height != 0)
        {
            Ascent = Math.Max(Ascent, box.Ascent - y);
            Descent = Math.Max(Descent, box.Descent + y);
        }
    }

    /// <summary>Makes the box.</summary>
    /// <param name="width">The width.</param>
    /// <param name="italicCorrection">The italic correction.</param>
    /// <returns>The box, as high as its content.</returns>
    public MathLayoutBox Build(float width, float italicCorrection = 0)
    {
        return Build(width, Ascent, Descent, italicCorrection);
    }

    /// <summary>Makes the box with an extent of its own.</summary>
    /// <param name="width">The width.</param>
    /// <param name="ascent">The ascent.</param>
    /// <param name="descent">The descent.</param>
    /// <param name="italicCorrection">The italic correction.</param>
    /// <returns>The box.</returns>
    public MathLayoutBox Build(float width, float ascent, float descent, float italicCorrection = 0)
    {
        return new MathLayoutBox(Math.Max(0, width), Known(ascent), Known(descent), italicCorrection, _children);
    }

    private static float Known(float extent)
    {
        return float.IsNegativeInfinity(extent) ? 0 : extent;
    }
}
