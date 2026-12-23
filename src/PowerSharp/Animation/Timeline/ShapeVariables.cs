// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Animation.Formulas;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

/// <summary>The place and size of a target as parts of the slide, which the variables of formulas stand for (FR-ANI-415).</summary>
/// <param name="X">The horizontal position of the center.</param>
/// <param name="Y">The vertical position of the center.</param>
/// <param name="W">The width.</param>
/// <param name="H">The height.</param>
internal readonly record struct ShapeVariables(double X, double Y, double W, double H)
{
    /// <summary>Gets the declared place of a shape. The parts of a shape, such as its paragraphs, have the place of the shape, because the engine knows no layout.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="slide">The size of the slide.</param>
    /// <returns>The place.</returns>
    public static ShapeVariables Of(Shape shape, SlideSize slide)
    {
        Rect2D bounds = shape.GetSlideBounds(BoundsKind.Frame);
        double width = Math.Max(1, slide.Width.Emu);
        double height = Math.Max(1, slide.Height.Emu);
        return new ShapeVariables(
            (bounds.X.Emu + (bounds.Width.Emu / 2.0)) / width,
            (bounds.Y.Emu + (bounds.Height.Emu / 2.0)) / height,
            bounds.Width.Emu / width,
            bounds.Height.Emu / height);
    }

    /// <summary>Makes the bindings of a formula.</summary>
    /// <param name="declared">The declared place.</param>
    /// <param name="value">The value of <c>$</c>.</param>
    /// <returns>The bindings, with this place as the animated one.</returns>
    public FormulaBindings Bind(in ShapeVariables declared, double value)
    {
        return new FormulaBindings { Value = value, X = X, Y = Y, W = W, H = H, DeclaredX = declared.X, DeclaredY = declared.Y, DeclaredW = declared.W, DeclaredH = declared.H };
    }
}
