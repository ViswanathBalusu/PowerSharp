// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Odf.Formatting;

/// <summary>Maps shadows, glow and soft edges (FR-ODP-172, FR-ODP-173).</summary>
internal static class OdfEffectMapper
{
    /// <summary>Maps the effects.</summary>
    /// <param name="properties">The properties of the element.</param>
    /// <returns>The effects, or <see langword="null"/> when there are none.</returns>
    public static EffectList? Map(OdfPropertyReader properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        OuterShadow? shadow = ReadShadow(properties);
        Glow? glow = null;
        if (properties.GetDistance(OdfNamespace.Loext, "glow-radius") is { } radius && radius > Length.Zero)
        {
            var color = ColorSpec.FromSrgb(properties.GetColor(OdfNamespace.Loext, "glow-color") ?? default);
            if (properties.GetPercent(OdfNamespace.Loext, "glow-transparency") is { } transparency && OdfColor.TransparencyToAlpha(transparency) is var alpha && alpha != Ratio.One)
            {
                color = color.WithAlpha(alpha);
            }

            glow = new Glow(color, radius);
        }

        SoftEdge? edge = properties.GetDistance(OdfNamespace.Loext, "softedge-radius") is { } soft && soft > Length.Zero ? new SoftEdge(soft) : null;
        return shadow is null && glow is null && edge is null ? null : new EffectList(Glow: glow, OuterShadow: shadow, SoftEdge: edge);
    }

    private static OuterShadow? ReadShadow(OdfPropertyReader properties)
    {
        switch (properties.Get(OdfNamespace.Draw, "shadow"))
        {
            case "visible":
                break;
            case null or "hidden":
                return null;
            default:
                properties.ReportInvalid("draw:shadow");
                return null;
        }

        double x = (properties.GetLength(OdfNamespace.Draw, "shadow-offset-x") ?? Length.Zero).Emu;
        double y = (properties.GetLength(OdfNamespace.Draw, "shadow-offset-y") ?? Length.Zero).Emu;
        Length blur = properties.GetDistance(OdfNamespace.Draw, "shadow-blur") ?? properties.GetDistance(OdfNamespace.Loext, "shadow-blur") ?? Length.Zero;
        ColorSpec color = OdfPropertyReader.Color(
            properties.GetColor(OdfNamespace.Draw, "shadow-color") ?? default,
            properties.GetPercent(OdfNamespace.Draw, "shadow-opacity"));

        // Directions run clockwise from the positive x axis, as y runs down. The shadow of ODF keeps its side when the shape turns.
        return new OuterShadow(
            color,
            blur,
            new Length((long)Math.Round(Math.Sqrt((x * x) + (y * y)), MidpointRounding.AwayFromZero)),
            Angle.FromRadians(DeterministicMath.Atan2(y, x)).Normalize(),
            Ratio.One,
            Ratio.One,
            Angle.Zero,
            Angle.Zero,
            RectAlignment.TopLeft,
            false);
    }
}
