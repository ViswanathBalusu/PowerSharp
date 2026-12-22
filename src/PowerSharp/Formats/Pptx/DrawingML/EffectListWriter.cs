// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>
/// Writes an <see cref="EffectList"/> as <c>a:effectLst</c>, the inverse of <see cref="EffectListReader"/> (spec 10 section 5.7, SR-FMT-061 to SR-FMT-069, SR-FMT-113). One
/// writer serves every container that holds effect properties: the container's writer calls <see cref="Write"/> at the schema position of <c>EG_EffectProperties</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The effects are written in schema order, <c>a:blur</c>, <c>a:fillOverlay</c>, <c>a:glow</c>, <c>a:innerShdw</c>, <c>a:outerShdw</c>, <c>a:prstShdw</c>,
/// <c>a:reflection</c>, <c>a:softEdge</c>, whatever order the file had (SR-FMT-061, SR-FMT-113), and the attributes of each in the order of its complex type. A list that
/// declares no effect is written as <c>&lt;a:effectLst/&gt;</c>, the explicit "no effects"; a <see langword="null"/> list writes nothing.
/// </para>
/// <para>
/// <b>Defaults.</b> An optional attribute is left out when it holds its schema default, unless the reader recorded it in
/// <see cref="EffectListReadDetails.DeclaredAttributes"/>. The required attributes (<c>fillOverlay@blend</c>, <c>prstShdw@prst</c>, <c>softEdge@rad</c>) are always
/// written, except the <c>prst</c> of a <see cref="PresetShadowKind.Unknown"/> preset that has no raw token, which only a file without the attribute gives.
/// </para>
/// <para>
/// <b>What the records cannot hold.</b> The <see cref="EffectListReadDetails"/> that the reader returned beside the list is given back here: a token outside its simple type is
/// written while the record still holds the value that the reader read it as; a color that the file left out is left out while the record still holds
/// <see cref="EffectListReader.ImpliedColor"/>; the elements that the reader kept go back at the end of the effect that held them, a repeated effect right behind the first,
/// and an element of the list that is not an effect at the end of the list. Details whose effect the list no longer has are left out.
/// </para>
/// </remarks>
internal static class EffectListWriter
{
    private static readonly PptxAttributeOrder s_blurOrder = new("rad", "grow");
    private static readonly PptxAttributeOrder s_fillOverlayOrder = new("blend");
    private static readonly PptxAttributeOrder s_glowOrder = new("rad");
    private static readonly PptxAttributeOrder s_innerShadowOrder = new("blurRad", "dist", "dir");
    private static readonly PptxAttributeOrder s_outerShadowOrder = new("blurRad", "dist", "dir", "sx", "sy", "kx", "ky", "algn", "rotWithShape");
    private static readonly PptxAttributeOrder s_presetShadowOrder = new("prst", "dist", "dir");
    private static readonly PptxAttributeOrder s_reflectionOrder = new(
        "blurRad", "stA", "stPos", "endA", "endPos", "dist", "dir", "fadeDir", "sx", "sy", "kx", "ky", "algn", "rotWithShape");

    private static readonly PptxAttributeOrder s_softEdgeOrder = new("rad");

    /// <summary>Registers on the root of the part the namespaces that <see cref="Write"/> uses: <c>a</c>, and those of the fill of a fill overlay (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="list">The effect list, or <see langword="null"/> for a slot without one.</param>
    /// <param name="details">What the reader kept beside the list, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> is <see langword="null"/>.</exception>
    public static void RegisterNamespaces(NamespaceOrder namespaces, EffectList? list, EffectListReadDetails? details = null)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        if (list is null)
        {
            return;
        }

        _ = namespaces.UseKnown(DrawingColorWriter.DefaultPrefix);
        if (list.FillOverlay is { } overlay)
        {
            FillWriter.RegisterNamespaces(namespaces, overlay.Fill, details?.OverlayFill);
        }
    }

    /// <summary>Writes an effect list as <c>a:effectLst</c> (SR-FMT-061).</summary>
    /// <param name="writer">The part writer, with the container element open and the children that precede the effect properties written.</param>
    /// <param name="list">The effect list, or <see langword="null"/> to write nothing.</param>
    /// <param name="blipHost">The part that is written, where the image relationships of a picture fill of a fill overlay are created.</param>
    /// <param name="details">What the reader kept beside the list (<see cref="EffectListReadResult.Details"/>), or <see langword="null"/> for a list that was not read.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <returns><see langword="true"/> when an element was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="blipHost"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    public static bool Write(PptxXmlWriter writer, EffectList? list, IBlipWriteHost blipHost, EffectListReadDetails? details = null, string prefix = DrawingColorWriter.DefaultPrefix)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(blipHost);
        ArgumentNullException.ThrowIfNull(prefix);
        if (list is null)
        {
            return false;
        }

        EffectListReadDetails read = (details ?? EffectListReadDetails.Empty).Bind(blipHost);
        writer.StartElement(prefix, EffectListReader.EffectListName);
        WriteEffects(writer, list, blipHost, read, prefix);
        WritePreserved(writer, read, EffectListReader.EffectListName);
        writer.EndElement();
        return true;
    }

    /// <summary>Writes the effects that a list declares, in schema order, without the <c>a:effectLst</c> around them: the children of a list, or a child of an effect container.</summary>
    /// <param name="writer">The part writer.</param>
    /// <param name="list">The effect list.</param>
    /// <param name="blipHost">The part that is written.</param>
    /// <param name="read">What the reader kept beside the list, <see cref="EffectListReadDetails.Empty"/> for a list that was not read.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    internal static void WriteEffects(PptxXmlWriter writer, EffectList list, IBlipWriteHost blipHost, EffectListReadDetails read, string prefix)
    {
        if (list.Blur is { } blur)
        {
            WriteBlur(writer, blur, read, prefix);
        }

        if (list.FillOverlay is { } overlay)
        {
            WriteFillOverlay(writer, overlay, blipHost, read, prefix);
        }

        if (list.Glow is { } glow)
        {
            WriteGlow(writer, glow, read, prefix);
        }

        if (list.InnerShadow is { } inner)
        {
            WriteInnerShadow(writer, inner, read, prefix);
        }

        if (list.OuterShadow is { } outer)
        {
            WriteOuterShadow(writer, outer, read, prefix);
        }

        if (list.PresetShadow is { } preset)
        {
            WritePresetShadow(writer, preset, read, prefix);
        }

        if (list.Reflection is { } reflection)
        {
            WriteReflection(writer, reflection, read, prefix);
        }

        if (list.SoftEdge is { } softEdge)
        {
            WriteSoftEdge(writer, softEdge, read, prefix);
        }
    }

    /// <summary>Gets the <c>ST_BlendMode</c> token of a blend mode of the fill overlay.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The token; <c>over</c> for a value that is not a member.</returns>
    internal static string GetBlendModeToken(BlendMode mode)
    {
        return mode switch
        {
            BlendMode.Multiply => "mult",
            BlendMode.Screen => "screen",
            BlendMode.Darken => "darken",
            BlendMode.Lighten => "lighten",
            _ => "over",
        };
    }

    /// <summary>Gets the <c>ST_RectAlignment</c> token of an alignment.</summary>
    /// <param name="alignment">The alignment.</param>
    /// <returns>The token; <c>b</c> for a value that is not a member.</returns>
    internal static string GetRectAlignmentToken(RectAlignment alignment)
    {
        return alignment switch
        {
            RectAlignment.TopLeft => "tl",
            RectAlignment.Top => "t",
            RectAlignment.TopRight => "tr",
            RectAlignment.Left => "l",
            RectAlignment.Center => "ctr",
            RectAlignment.Right => "r",
            RectAlignment.BottomLeft => "bl",
            RectAlignment.BottomRight => "br",
            _ => "b",
        };
    }

    // ---- the effects -------------------------------------------------------------------------------------------------------------------

    private static void WriteBlur(PptxXmlWriter writer, Blur blur, EffectListReadDetails details, string prefix)
    {
        const string Name = EffectListReader.BlurName;
        writer.StartElement(prefix, Name, s_blurOrder);
        WriteCoordinate(writer, details, Name, "rad", blur.Radius);
        writer.WriteBoolean("grow", blur.Grow, details.IsDeclared(Name + "@grow") ? null : true);
        End(writer, details, Name);
    }

    private static void WriteFillOverlay(PptxXmlWriter writer, FillOverlay overlay, IBlipWriteHost blipHost, EffectListReadDetails details, string prefix)
    {
        const string Name = EffectListReader.FillOverlayName;
        writer.StartElement(prefix, Name, s_fillOverlayOrder);
        string? unknown = overlay.Blend == BlendMode.Over ? details.GetUnknownToken(Name + "@blend") : null;
        writer.WriteAttribute("blend", unknown ?? GetBlendModeToken(overlay.Blend));
        _ = FillWriter.Write(writer, overlay.Fill, blipHost, details.OverlayFill, prefix);
        End(writer, details, Name);
    }

    private static void WriteGlow(PptxXmlWriter writer, Glow glow, EffectListReadDetails details, string prefix)
    {
        const string Name = EffectListReader.GlowName;
        writer.StartElement(prefix, Name, s_glowOrder);
        WriteCoordinate(writer, details, Name, "rad", glow.Radius);
        WriteColor(writer, details, Name, glow.Color, prefix);
        End(writer, details, Name);
    }

    private static void WriteInnerShadow(PptxXmlWriter writer, InnerShadow shadow, EffectListReadDetails details, string prefix)
    {
        const string Name = EffectListReader.InnerShadowName;
        writer.StartElement(prefix, Name, s_innerShadowOrder);
        WriteCoordinate(writer, details, Name, "blurRad", shadow.BlurRadius);
        WriteCoordinate(writer, details, Name, "dist", shadow.Distance);
        WriteAngle(writer, details, Name, "dir", shadow.Direction, AngleType.PositiveFixedAngle, Angle.Zero);
        WriteColor(writer, details, Name, shadow.Color, prefix);
        End(writer, details, Name);
    }

    private static void WriteOuterShadow(PptxXmlWriter writer, OuterShadow shadow, EffectListReadDetails details, string prefix)
    {
        const string Name = EffectListReader.OuterShadowName;
        writer.StartElement(prefix, Name, s_outerShadowOrder);
        WriteCoordinate(writer, details, Name, "blurRad", shadow.BlurRadius);
        WriteCoordinate(writer, details, Name, "dist", shadow.Distance);
        WriteAngle(writer, details, Name, "dir", shadow.Direction, AngleType.PositiveFixedAngle, Angle.Zero);
        WritePercentage(writer, details, Name, "sx", shadow.ScaleX, PercentageType.Percentage, Ratio.One);
        WritePercentage(writer, details, Name, "sy", shadow.ScaleY, PercentageType.Percentage, Ratio.One);
        WriteAngle(writer, details, Name, "kx", shadow.SkewX, AngleType.FixedAngle, Angle.Zero);
        WriteAngle(writer, details, Name, "ky", shadow.SkewY, AngleType.FixedAngle, Angle.Zero);
        WriteAlignment(writer, details, Name, shadow.Alignment);
        writer.WriteBoolean("rotWithShape", shadow.RotateWithShape, details.IsDeclared(Name + "@rotWithShape") ? null : true);
        WriteColor(writer, details, Name, shadow.Color, prefix);
        End(writer, details, Name);
    }

    private static void WritePresetShadow(PptxXmlWriter writer, PresetShadow shadow, EffectListReadDetails details, string prefix)
    {
        const string Name = EffectListReader.PresetShadowName;
        writer.StartElement(prefix, Name, s_presetShadowOrder);
        string? token = (uint)shadow.Preset < (uint)PresetShadowKindTokens.Count ? PresetShadowKindTokens.GetToken(shadow.Preset) : shadow.RawToken;
        if (token is not null)
        {
            writer.WriteAttribute("prst", token);
        }

        WriteCoordinate(writer, details, Name, "dist", shadow.Distance);
        WriteAngle(writer, details, Name, "dir", shadow.Direction, AngleType.PositiveFixedAngle, Angle.Zero);
        WriteColor(writer, details, Name, shadow.Color, prefix);
        End(writer, details, Name);
    }

    private static void WriteReflection(PptxXmlWriter writer, Reflection reflection, EffectListReadDetails details, string prefix)
    {
        const string Name = EffectListReader.ReflectionName;
        writer.StartElement(prefix, Name, s_reflectionOrder);
        WriteCoordinate(writer, details, Name, "blurRad", reflection.BlurRadius);
        WritePercentage(writer, details, Name, "stA", reflection.StartOpacity, PercentageType.PositiveFixedPercentage, Ratio.One);
        WritePercentage(writer, details, Name, "stPos", reflection.StartPosition, PercentageType.PositiveFixedPercentage, Ratio.Zero);
        WritePercentage(writer, details, Name, "endA", reflection.EndOpacity, PercentageType.PositiveFixedPercentage, Ratio.Zero);
        WritePercentage(writer, details, Name, "endPos", reflection.EndPosition, PercentageType.PositiveFixedPercentage, Ratio.One);
        WriteCoordinate(writer, details, Name, "dist", reflection.Distance);
        WriteAngle(writer, details, Name, "dir", reflection.Direction, AngleType.PositiveFixedAngle, Angle.Zero);
        WriteAngle(writer, details, Name, "fadeDir", reflection.FadeDirection, AngleType.PositiveFixedAngle, Angle.Quarter);
        WritePercentage(writer, details, Name, "sx", reflection.ScaleX, PercentageType.Percentage, Ratio.One);
        WritePercentage(writer, details, Name, "sy", reflection.ScaleY, PercentageType.Percentage, Ratio.One);
        WriteAngle(writer, details, Name, "kx", reflection.SkewX, AngleType.FixedAngle, Angle.Zero);
        WriteAngle(writer, details, Name, "ky", reflection.SkewY, AngleType.FixedAngle, Angle.Zero);
        WriteAlignment(writer, details, Name, reflection.Alignment);
        writer.WriteBoolean("rotWithShape", reflection.RotateWithShape, details.IsDeclared(Name + "@rotWithShape") ? null : true);
        End(writer, details, Name);
    }

    private static void WriteSoftEdge(PptxXmlWriter writer, SoftEdge softEdge, EffectListReadDetails details, string prefix)
    {
        const string Name = EffectListReader.SoftEdgeName;
        writer.StartElement(prefix, Name, s_softEdgeOrder);
        writer.WriteCoordinate("rad", softEdge.Radius, CoordinateType.PositiveCoordinate);
        End(writer, details, Name);
    }

    // ---- attributes and children ------------------------------------------------------------------------------------------------------

    private static void WriteCoordinate(PptxXmlWriter writer, EffectListReadDetails details, string element, string attribute, Length value)
    {
        bool declared = details.IsDeclared(string.Concat(element, "@", attribute));
        writer.WriteCoordinate(attribute, value, CoordinateType.PositiveCoordinate, declared ? null : Length.Zero);
    }

    private static void WriteAngle(PptxXmlWriter writer, EffectListReadDetails details, string element, string attribute, Angle value, AngleType type, Angle defaultValue)
    {
        bool declared = details.IsDeclared(string.Concat(element, "@", attribute));
        writer.WriteAngle(attribute, value, type, declared ? null : defaultValue);
    }

    private static void WritePercentage(
        PptxXmlWriter writer,
        EffectListReadDetails details,
        string element,
        string attribute,
        Ratio value,
        PercentageType type,
        Ratio defaultValue)
    {
        bool declared = details.IsDeclared(string.Concat(element, "@", attribute));
        writer.WritePercentage(attribute, value, type, declared ? null : defaultValue);
    }

    // ST_RectAlignment, default b; the token that the reader kept is written while the record still holds b, which it read the token as.
    private static void WriteAlignment(PptxXmlWriter writer, EffectListReadDetails details, string element, RectAlignment alignment)
    {
        string key = string.Concat(element, "@algn");
        if (alignment == RectAlignment.Bottom && details.GetUnknownToken(key) is { } token)
        {
            writer.WriteAttribute("algn", token);
            return;
        }

        writer.WriteAttribute("algn", GetRectAlignmentToken(alignment), details.IsDeclared(key) ? null : "b");
    }

    // The color of a glow or shadow; one that the file left out stays out while the record holds the color it was read as.
    private static void WriteColor(PptxXmlWriter writer, EffectListReadDetails details, string element, ColorSpec color, string prefix)
    {
        if (details.IsColorAbsent(element) && color.Equals(EffectListReader.ImpliedColor))
        {
            return;
        }

        DrawingColorWriter.WriteChoice(writer, color, prefix);
    }

    // Writes what the reader kept inside the effect, ends it, and writes a repeated occurrence of the effect right behind it.
    private static void End(PptxXmlWriter writer, EffectListReadDetails details, string element)
    {
        WritePreserved(writer, details, element);
        writer.EndElement();
        WritePreserved(writer, details, EffectListReadDetails.AfterPrefix + element);
    }

    private static void WritePreserved(PptxXmlWriter writer, EffectListReadDetails details, string parent)
    {
        foreach (FillPreservedElement element in details.PreservedElements)
        {
            if (string.Equals(element.Parent, parent, StringComparison.Ordinal))
            {
                element.Write(writer);
            }
        }
    }
}
