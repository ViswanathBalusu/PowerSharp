// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Export.Pdf.Content;

/// <summary>
/// Writes the solid colors of a content stream: DeviceRGB with <c>rg</c> and <c>RG</c> (ISO 32000-2 section 8.6.4.3), components rounded
/// to 1/10,000 and clamped to [0, 1], and the alpha of the color as the constant opacities <c>/ca</c> (fills) and <c>/CA</c> (strokes) of an
/// interned ExtGState (spec 27 FR-PDF-080, FR-PDF-087, FR-PDF-090, SR-PDF-040).
/// </summary>
/// <remarks>
/// <para>
/// <b>Colors.</b> A component is clamped to [0, 1] without any report, NaN becomes 0, and the result is rounded the way
/// <see cref="PdfContentWriter"/> rounds every real, so equal text means equal color and <c>rg</c> or <c>RG</c> is left out when the
/// color in effect is the same (FR-PDF-057).
/// </para>
/// <para>
/// <b>Alpha.</b> The alpha is clamped to [0, 1] (NaN is opaque) and rounded to 1/10,000 like a component. An opacity is a graphics-state
/// parameter, so it stays in effect until it is changed: when the rounded alpha differs from the opacity in effect (1 on a new page,
/// unknown after a <c>gs</c> that this class did not write and in a stream that inherits its state), the writer asks the
/// <see cref="OpacityStateBinding"/> for the ExtGState with only that one key (<c>/ca</c> for a fill color, <c>/CA</c> for a stroke
/// color) and writes <c>/GSn gs</c> after the color operator. An opaque color after a transparent one therefore writes an ExtGState with
/// <c>/ca 1</c>, and nothing is written for opaque colors on an opaque page. <c>Q</c> restores the knowledge of the opacities with the
/// rest of the state. Without a binding the alpha is ignored, which <see cref="AppliesAlpha"/> tells the caller.
/// </para>
/// </remarks>
internal sealed class ColorWriter
{
    private readonly PdfContentWriter _owner;
    private readonly GraphicsStateTracker _tracker;
    private readonly OpacityStateBinding? _opacityStates;

    /// <summary>Creates the color writer of a content writer.</summary>
    /// <param name="owner">The content writer whose stream receives the operators.</param>
    /// <param name="tracker">The graphics-state tracker of the content writer.</param>
    /// <param name="opacityStates">The source of the opacity ExtGStates, or <see langword="null"/> to ignore alpha.</param>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="tracker"/> is <see langword="null"/>.</exception>
    public ColorWriter(PdfContentWriter owner, GraphicsStateTracker tracker, OpacityStateBinding? opacityStates)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(tracker);
        _owner = owner;
        _tracker = tracker;
        _opacityStates = opacityStates;
    }

    /// <summary>Gets a value that tells whether an alpha below 1 is applied; <see langword="false"/> when it is ignored.</summary>
    public bool AppliesAlpha => _opacityStates is not null;

    /// <summary>Sets the DeviceRGB fill color with <c>r g b rg</c> unless it is in effect, then the fill opacity if it changes.</summary>
    /// <param name="color">The color.</param>
    public void SetFillColor(ColorF color)
    {
        long red = Units(color.R);
        long green = Units(color.G);
        long blue = Units(color.B);
        if (_tracker.SetFillColor(red, green, blue))
        {
            _owner.EmitUnits(red);
            _owner.EmitUnits(green);
            _owner.EmitUnits(blue);
            _owner.EmitOperator("rg"u8);
        }

        if (_opacityStates is not null)
        {
            long alpha = AlphaUnits(color.A);
            if (_tracker.NeedsFillAlpha(alpha))
            {
                ApplyOpacityState(null, alpha);
            }
        }
    }

    /// <summary>Sets the DeviceRGB stroke color with <c>r g b RG</c> unless it is in effect, then the stroke opacity if it changes.</summary>
    /// <param name="color">The color.</param>
    public void SetStrokeColor(ColorF color)
    {
        long red = Units(color.R);
        long green = Units(color.G);
        long blue = Units(color.B);
        if (_tracker.SetStrokeColor(red, green, blue))
        {
            _owner.EmitUnits(red);
            _owner.EmitUnits(green);
            _owner.EmitUnits(blue);
            _owner.EmitOperator("RG"u8);
        }

        if (_opacityStates is not null)
        {
            long alpha = AlphaUnits(color.A);
            if (_tracker.NeedsStrokeAlpha(alpha))
            {
                ApplyOpacityState(alpha, null);
            }
        }
    }

    // An alpha that is not a number is treated as opaque, so that a broken value never hides content.
    private long AlphaUnits(float alpha)
    {
        return float.IsNaN(alpha) ? GraphicsStateTracker.OpaqueAlphaUnits : Units(alpha);
    }

    // Clamps to [0, 1] (NaN is 0) and rounds the way every real of the content stream is rounded, so equal text means equal value.
    private long Units(float component)
    {
        return _owner.Quantize(float.IsNaN(component) ? 0.0 : Math.Clamp((double)component, 0.0, 1.0));
    }

    private void ApplyOpacityState(long? strokeUnits, long? fillUnits)
    {
        string name = _opacityStates!.GetName(strokeUnits, fillUnits);
        Span<byte> utf8 = stackalloc byte[Writer.PdfName.MaxLength];
        int length = Writer.PdfName.Encode(name, utf8);
        _owner.EmitName(utf8[..length]);
        _owner.EmitOperator("gs"u8);
        _tracker.SetOpacityState(name, strokeUnits, fillUnits);
    }
}
