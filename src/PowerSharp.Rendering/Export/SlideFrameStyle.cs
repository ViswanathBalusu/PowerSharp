// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// The color and width of the frame that fixed-layout exporters draw around slide pages (spec 27 section 6.12, FR-PDF-015).
/// </summary>
/// <remarks>
/// <para>
/// The default style, <c>new SlideFrameStyle()</c>, is black and 1 point wide. The style is immutable; <c>with</c> expressions copy
/// it and validate the new value like the constructor does. <see cref="SlideFrameDecorator.AddFrame(PowerSharp.Graphics.DisplayList, SlideFrameStyle)"/>
/// draws the frame.
/// </para>
/// <para>
/// A style is an exporter option: a <see langword="null"/> option means no frame, so a style always describes a frame that is drawn, and
/// the width must be greater than zero.
/// </para>
/// </remarks>
[SuppressMessage(
    "PowerSharp.Analyzers",
    "PSR003",
    Justification = "The frame width is a float length in points, like the lengths of the display list it is stroked into (spec 03 section 3, IR-DLS-008, spec 27 section 3.3); Length is the model unit type, not the drawing contract's.")]
public sealed record SlideFrameStyle
{
    private ColorF _color = new(0f, 0f, 0f, 1f);
    private float _widthPoints = 1f;

    /// <summary>Creates the default style: black, 1 point wide.</summary>
    public SlideFrameStyle()
    {
    }

    /// <summary>Creates a style.</summary>
    /// <param name="color">The color of the frame, in non-linear sRGB with straight alpha.</param>
    /// <param name="widthPoints">The width of the frame in points, greater than zero; 1 by default.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A component of <paramref name="color"/> is NaN or infinite, or <paramref name="widthPoints"/> is not finite or not greater than zero.
    /// </exception>
    public SlideFrameStyle(ColorF color, float widthPoints = 1f)
    {
        Color = color;
        WidthPoints = widthPoints;
    }

    /// <summary>Gets the color of the frame, in non-linear sRGB with straight alpha; black by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A component of the value is NaN or infinite.</exception>
    public ColorF Color
    {
        get => _color;
        init
        {
            if (!float.IsFinite(value.R) || !float.IsFinite(value.G) || !float.IsFinite(value.B) || !float.IsFinite(value.A))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The frame color has a NaN or infinite component.");
            }

            _color = value;
        }
    }

    /// <summary>Gets the width of the frame in points; 1 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite or not greater than zero.</exception>
    public float WidthPoints
    {
        get => _widthPoints;
        init
        {
            if (!float.IsFinite(value) || value <= 0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value.ToString("R", CultureInfo.InvariantCulture),
                    "The frame width must be a finite number of points greater than zero.");
            }

            _widthPoints = value;
        }
    }

    /// <summary>Splits the style into its color and width, so that it can be used like the positional record of the specification.</summary>
    /// <param name="color">Receives <see cref="Color"/>.</param>
    /// <param name="widthPoints">Receives <see cref="WidthPoints"/>.</param>
    public void Deconstruct(out ColorF color, out float widthPoints)
    {
        color = _color;
        widthPoints = _widthPoints;
    }
}
