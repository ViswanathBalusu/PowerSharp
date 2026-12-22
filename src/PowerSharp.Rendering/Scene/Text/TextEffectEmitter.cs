// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Numerics;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Scene;

/// <summary>Opens the layers of the effects of text (FR-SCN-180, FR-FMT-132).</summary>
/// <remarks>
/// Measured in PowerPoint: glyphs have their effects around the fill and the outline, bullets those of the text. An underline and a strikethrough
/// have layers of their own above the glyphs, so their shadows fall on the text. Effects always turn with the text. They are anchored to the
/// box of the line, but a reflection to the part of it above the baseline.
/// <para>
/// Their lengths grow with the text, also measured: with A and D for the ascent and the descent of the box of the line in points, those of an outer
/// shadow and a glow are multiplied by 0.05 A^0.7, those of an inner shadow by A/108, the distance of a reflection by D/4 and its
/// blur by A/72. A blur is two thirds as wide as that of a shape with the same radius.
/// </para>
/// </remarks>
internal static class TextEffectEmitter
{
    /// <summary>Gets the effects that are drawn, or <see langword="null"/>. The fill overlay of text was not measured and is left out.</summary>
    internal static EffectProperties? Get(EffectiveRunProperties run)
    {
        return run.Effects switch
        {
            null or EffectList { IsEmpty: true } => null,
            EffectList list => list with
            {
                FillOverlay = null,
                OuterShadow = list.OuterShadow is { } shadow ? shadow with { RotateWithShape = true } : null,
                Reflection = list.Reflection is { } reflection ? reflection with { RotateWithShape = true } : null,
            },
            { } graph => graph,
        };
    }

    /// <summary>
    /// Opens the layer of effects around what is drawn until the scope is closed. The layer is measured on the page, so the scope leaves the space
    /// of the text and enters it again.
    /// </summary>
    /// <param name="effects">The effects from <see cref="Get"/>.</param>
    /// <param name="outline">The outline of the text, which reaches beyond the glyphs.</param>
    /// <param name="line">The line.</param>
    internal static EmissionScope Open(EffectProperties? effects, LineProperties? outline, in TextLineFrame line)
    {
        DisplayListBuilder builder = line.Element.Builder;
        var scope = EmissionScope.Open(builder);
        if (effects is null || !Matrix3x2.Invert(line.ToPage, out Matrix3x2 toText))
        {
            return scope;
        }

        RectangleF box = line.Box;
        if (effects is EffectList declared)
        {
            effects = line.KeepsEffectLengths ? Scale(declared, 1, 1, 1, 1) : Scale(declared, line.Baseline - box.Y, box.Bottom - line.Baseline);
        }

        var size = new SizeF(box.Width, box.Height);
        float baseline = Math.Clamp(line.Baseline - box.Y, 0, box.Height);

        // Glyphs and decorations can reach out of the box of their line, and what is outside of the area of a layer is lost.
        float width = outline?.Width is { } thickness ? Math.Max(thickness.ToPagePoints(), 0) : 1;
        float margin = box.Height + width;
        var content = new RectangleF(-margin, -margin, box.Width + (2 * margin), box.Height + (2 * margin));
        bool isAnchored = effects is EffectList list && IsAnchored(list);
        var placement = new EffectPlacement(line.BoxToPage, size, 0) { Content = isAnchored ? content : null };
        TextLineFrame frame = line;
        var layer = new EffectScope(line.Element.Page, placement, () => ShapeOutline.OfBox(new SizeF(frame.Box.Width, frame.Box.Height)).Boundary, line.Element.Ref)
        {
            ReflectionPlacement = placement with { Size = new SizeF(box.Width, baseline) },
        };
        builder.PushTransform(toText);
        if (layer.Open(effects, isAnchored))
        {
            builder.PushTransform(line.ToPage);
        }
        else
        {
            builder.PopTransform();
        }

        return scope;
    }

    /// <summary>Gets the effects with the lengths that PowerPoint gives them for a line of text.</summary>
    /// <param name="list">The effects.</param>
    /// <param name="ascent">The ascent of the line in points.</param>
    /// <param name="descent">Its descent.</param>
    internal static EffectList Scale(EffectList list, double ascent, double descent)
    {
        return Scale(
            list,
            ascent > 0 ? 0.05 * DeterministicMath.Pow(ascent, 0.7) : 0,
            Math.Max(ascent, 0) / 108,
            Math.Max(descent, 0) / 4,
            Math.Max(ascent, 0) / 72);
    }

    private static EffectList Scale(EffectList list, double outer, double inner, double reflectionDistance, double reflectionBlur)
    {
        const double BlurOfText = 2.0 / 3;
        return list with
        {
            OuterShadow = list.OuterShadow is { } shadow
                ? shadow with { Distance = Multiply(shadow.Distance, outer), BlurRadius = Multiply(shadow.BlurRadius, outer * BlurOfText) }
                : null,
            Glow = list.Glow is { } glow ? glow with { Radius = Multiply(glow.Radius, outer) } : null,
            InnerShadow = list.InnerShadow is { } within
                ? within with { Distance = Multiply(within.Distance, inner), BlurRadius = Multiply(within.BlurRadius, inner * BlurOfText) }
                : null,
            Reflection = list.Reflection is { } reflection
                ? reflection with
                {
                    Distance = Multiply(reflection.Distance, reflectionDistance),
                    BlurRadius = Multiply(reflection.BlurRadius, reflectionBlur * BlurOfText),
                }
                : null,

            // Not measured: taken to grow as an outer shadow does.
            PresetShadow = list.PresetShadow is { } preset ? preset with { Distance = Multiply(preset.Distance, outer) } : null,
            SoftEdge = list.SoftEdge is { } edge ? edge with { Radius = Multiply(edge.Radius, outer) } : null,
            Blur = list.Blur is { } blur ? blur with { Radius = Multiply(blur.Radius, outer * BlurOfText) } : null,
        };
    }

    private static Length Multiply(Length length, double factor)
    {
        return new Length((long)Math.Round(length.Emu * factor));
    }

    /// <summary>Tells whether the result depends on the box: when a copy is scaled, skewed or mirrored.</summary>
    private static bool IsAnchored(EffectList list)
    {
        return list.Reflection is not null
            || list.PresetShadow is not null
            || list.OuterShadow is { } shadow && !(shadow.ScaleX == Ratio.One && shadow.ScaleY == Ratio.One && shadow.SkewX == default && shadow.SkewY == default);
    }
}