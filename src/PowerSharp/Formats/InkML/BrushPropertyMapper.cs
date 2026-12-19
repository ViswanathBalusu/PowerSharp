// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.InkML;

/// <summary>
/// The texture placement of an Office ink effect (the brush properties <c>anchorX</c>, <c>anchorY</c> and <c>scaleFactor</c> that
/// [MS-ODRAWXML] section 2.5 ST_ExtendedBrushPropertyName adds to InkML): where the texture starts and how large it is drawn. The public
/// <see cref="InkBrush"/> does not carry it; a renderer of the effect and the writer (FR-MED-185, RR-MED-012) read it from here.
/// </summary>
/// <param name="AnchorX">The horizontal offset from the left edge of the texture (<c>anchorX</c>, High Metric Units, 0.01 mm each); 0 by default.</param>
/// <param name="AnchorY">The vertical offset from the top edge of the texture (<c>anchorY</c>, High Metric Units); 0 by default.</param>
/// <param name="ScaleFactor">The zoom of the texture (<c>scaleFactor</c>, 1.0 is 100 percent); 0.5 by default.</param>
internal sealed record InkEffectTexture(Length AnchorX, Length AnchorY, double ScaleFactor)
{
    /// <summary>Gets the texture placement of a brush that does not state one: no offset, scale 0.5.</summary>
    public static InkEffectTexture Default { get; } = new(Length.Zero, Length.Zero, BrushPropertyMapper.DefaultScaleFactor);
}

/// <summary>The result of mapping the properties of a brush (<see cref="BrushPropertyMapper"/>).</summary>
/// <param name="Brush">The public brush.</param>
/// <param name="Texture">The texture placement of its ink effect.</param>
/// <param name="DefaultedProperties">The names of the properties that were present but did not conform to their definition, so that the default was used, in document order, without repeats.</param>
/// <param name="UnmappedProperties">The names of the properties that the mapper does not know; the brush definition keeps them as read. In document order, without repeats.</param>
internal sealed record InkBrushMapping(
    InkBrush Brush,
    InkEffectTexture Texture,
    IReadOnlyList<string> DefaultedProperties,
    IReadOnlyList<string> UnmappedProperties);

/// <summary>
/// Maps the <c>brushProperty</c> entries of an InkML brush to the public <see cref="InkBrush"/> (spec 15 FR-MED-184, FR-MED-185, SR-MED-072; W3C InkML
/// section 4.3.2 and [MS-ODRAWXML] section 2.1.4 "Ink Content Part").
/// </summary>
/// <remarks>
/// <para>
/// Standard properties: <c>width</c> and <c>height</c> (xsd:decimal, not negative, with a length unit of InkML section 6.4: <c>m</c>, <c>cm</c>,
/// <c>mm</c>, <c>in</c>, <c>pt</c>, <c>pc</c>, <c>himetric</c>; a property without <c>units</c> is in <c>defaultLengthUnits</c>), <c>color</c> (<c>#RRGGBB</c>),
/// <c>transparency</c> (an integer of 0 to 255, 0 is opaque; the public ratio is the value divided by 255), <c>tip</c> (<c>ellipse</c> or
/// <c>rectangle</c>), <c>rasterOp</c> (<c>maskPen</c> is the highlighter; the other values of [MS-ODRAWXML] are not), <c>ignorePressure</c>,
/// <c>antiAliased</c> and <c>fitToCurve</c> (xsd:boolean). Names are case sensitive. As [MS-ODRAWXML] prescribes, a value or a unit that does not
/// conform to its property uses the default of the property (width 0.053 cm, height 0.001 cm, color <c>#000000</c>, transparency 0, ellipse,
/// <c>copyPen</c>, anti-aliased, no curve fitting, pressure used), and a property of another name is ignored; both are reported in the result.
/// </para>
/// <para>
/// Office ink effects (the Office 2016 ink extension of [MS-ODRAWXML] section 2.5): the property <c>inkEffects</c> holds the effect and
/// <c>anchorX</c>, <c>anchorY</c> and <c>scaleFactor</c> place its texture (<see cref="InkEffectTexture"/>). The effect tokens <c>none</c>,
/// <c>bronze</c>, <c>galaxy</c>, <c>gold</c>, <c>lava</c>, <c>ocean</c>, <c>rainbow</c> (<see cref="InkEffect.RainbowGlitter"/>), <c>rosegold</c>
/// and <c>silver</c> map to the members of <see cref="InkEffect"/>; case, spaces, hyphens and underscores are not significant. Any other token,
/// <c>pencil</c> included, gives <see cref="InkEffect.Unknown"/> with the token as written in <see cref="InkBrush.RawEffect"/>.
/// </para>
/// <para>When a property occurs twice in one list, the last one counts, as it does when a brush refines another.</para>
/// </remarks>
internal static class BrushPropertyMapper
{
    /// <summary>The unit of a <c>width</c> or <c>height</c> that states none: centimetres, the unit Office writes.</summary>
    internal const string DefaultLengthUnits = "cm";

    /// <summary>The default <c>scaleFactor</c> of an ink-effect texture.</summary>
    internal const double DefaultScaleFactor = 0.5;

    // A length above 1,000 m is not a brush; it is damaged input and uses the default (the check also keeps the EMU conversion inside 64 bits).
    private const double MaxLengthEmu = 36_000_000_000.0;
    private const double MaxScaleFactor = 10_000.0;
    private const int MaxNumberLength = 64;

    private static readonly Length s_defaultWidth = Length.FromCentimeters(0.053);
    private static readonly Length s_defaultHeight = Length.FromCentimeters(0.001);

    private static readonly string[] s_knownNames =
    [
        "width", "height", "color", "transparency", "tip", "rasterOp", "ignorePressure", "antiAliased", "fitToCurve",
        "inkEffects", "anchorX", "anchorY", "scaleFactor",
    ];

    // The raster operations [MS-ODRAWXML] lists; maskPen alone is the highlighter (section 6.11 step 5 of spec 15).
    private static readonly string[] s_rasterOps =
    [
        "black", "copyPen", "maskNotPen", "maskPenNot", "maskPen", "mergeNotPen", "mergePen", "mergePenNot", "noOperation", "not",
        "notCopyPen", "notMaskPen", "notMergePen", "notXOrPen", "white", "xOrPen",
    ];

    /// <summary>Maps the effective properties of a brush of a document.</summary>
    /// <param name="brush">The brush as <see cref="InkMLReader"/> read and resolved it.</param>
    /// <param name="defaultLengthUnits">The unit of a <c>width</c> or <c>height</c> without <c>units</c>; centimetres by default.</param>
    /// <returns>The mapping.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="brush"/> is <see langword="null"/>.</exception>
    internal static InkBrushMapping Map(InkBrushDefinition brush, string defaultLengthUnits = DefaultLengthUnits)
    {
        ArgumentNullException.ThrowIfNull(brush);

        // A brush that was not resolved (built by hand) has no effective properties yet: its own are then all there is.
        IReadOnlyList<InkBrushProperty> properties = brush.ResolveState == 2 || brush.EffectiveProperties.Count > 0
            ? brush.EffectiveProperties
            : brush.Properties;
        return Map(properties, brush.Id, defaultLengthUnits);
    }

    /// <summary>Maps a list of brush properties.</summary>
    /// <param name="properties">The properties in order; a later one of the same name replaces an earlier one.</param>
    /// <param name="id">The <c>xml:id</c> of the brush, or <see langword="null"/>.</param>
    /// <param name="defaultLengthUnits">The unit of a <c>width</c> or <c>height</c> without <c>units</c>; centimetres by default.</param>
    /// <returns>The mapping.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> or <paramref name="defaultLengthUnits"/> is <see langword="null"/>.</exception>
    internal static InkBrushMapping Map(IReadOnlyList<InkBrushProperty> properties, string? id = null, string defaultLengthUnits = DefaultLengthUnits)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(defaultLengthUnits);

        var defaulted = new List<string>();
        var unmapped = new List<string>();
        foreach (InkBrushProperty property in properties)
        {
            if (Array.IndexOf(s_knownNames, property.Name) < 0 && !unmapped.Contains(property.Name))
            {
                unmapped.Add(property.Name);
            }
        }

        Length width = ReadLength(properties, "width", defaultLengthUnits, s_defaultWidth, defaulted);
        Length height = ReadLength(properties, "height", defaultLengthUnits, s_defaultHeight, defaulted);

        ColorSpec color = ReadColor(properties, defaulted);
        Ratio transparency = ReadTransparency(properties, defaulted);
        InkTip tip = ReadTip(properties, defaulted);
        bool highlighter = ReadRasterOp(properties, defaulted);
        bool ignorePressure = ReadBoolean(properties, "ignorePressure", false, defaulted);
        bool antiAliased = ReadBoolean(properties, "antiAliased", true, defaulted);
        bool fitToCurve = ReadBoolean(properties, "fitToCurve", false, defaulted);
        (InkEffect effect, string? rawEffect) = ReadEffect(properties);
        InkEffectTexture texture = ReadTexture(properties, defaulted);

        var inkBrush = new InkBrush(id, color, width, height, tip, transparency, highlighter, ignorePressure, fitToCurve, antiAliased, effect, rawEffect);
        return new InkBrushMapping(inkBrush, texture, defaulted, unmapped);
    }

    /// <summary>Maps the token of the <c>inkEffects</c> property to an effect.</summary>
    /// <param name="token">The token as written.</param>
    /// <returns>The effect, and for <see cref="InkEffect.Unknown"/> the token as written; <see langword="null"/> for the raw token otherwise.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static (InkEffect Effect, string? RawEffect) MapEffectToken(string token)
    {
        ArgumentNullException.ThrowIfNull(token);

        string trimmed = token.Trim(' ', '\t', '\r', '\n');
        if (trimmed.Length == 0)
        {
            return (InkEffect.None, null);
        }

        if (trimmed.Length <= 32)
        {
            Span<char> key = stackalloc char[trimmed.Length];
            int length = 0;
            foreach (char c in trimmed)
            {
                if (c is ' ' or '-' or '_')
                {
                    continue;
                }

                key[length++] = char.ToLowerInvariant(c);
            }

            InkEffect known = Lookup(key[..length]);
            if (known != InkEffect.Unknown)
            {
                return (known, null);
            }
        }

        return (InkEffect.Unknown, token);
    }

    private static InkEffect Lookup(ReadOnlySpan<char> key)
    {
        return key switch
        {
            "none" => InkEffect.None,
            "bronze" => InkEffect.Bronze,
            "galaxy" => InkEffect.Galaxy,
            "gold" => InkEffect.Gold,
            "lava" => InkEffect.Lava,
            "ocean" => InkEffect.Ocean,
            "rainbow" or "rainbowglitter" => InkEffect.RainbowGlitter,
            "rosegold" => InkEffect.RoseGold,
            "silver" => InkEffect.Silver,
            _ => InkEffect.Unknown,
        };
    }

    // The last property of a name, or null.
    private static InkBrushProperty? Find(IReadOnlyList<InkBrushProperty> properties, string name)
    {
        for (int i = properties.Count - 1; i >= 0; i--)
        {
            if (string.Equals(properties[i].Name, name, StringComparison.Ordinal))
            {
                return properties[i];
            }
        }

        return null;
    }

    private static void MarkDefaulted(List<string> defaulted, string name)
    {
        if (!defaulted.Contains(name))
        {
            defaulted.Add(name);
        }
    }

    private static Length ReadLength(IReadOnlyList<InkBrushProperty> properties, string name, string defaultUnits, Length fallback, List<string> defaulted)
    {
        InkBrushProperty? property = Find(properties, name);
        if (property is null)
        {
            return fallback;
        }

        if (TryParseDecimal(property.Value, out double value) && value >= 0.0 && TryEmuPerUnit(property.Units ?? defaultUnits, out double emuPerUnit))
        {
            double emu = value * emuPerUnit;
            if (emu <= MaxLengthEmu)
            {
                return Length.From(emu, LengthUnit.Emu);
            }
        }

        MarkDefaulted(defaulted, name);
        return fallback;
    }

    // The length units of InkML section 6.4 that need no font, for brush sizes and for the channels of InkCoordinateMapper. The pica is 12 points, as in CSS and
    // [MS-ODRAWXML] length units. himetric is not a unit of the Recommendation: it is the high metric unit of Windows, 0.01 mm, which Microsoft's ink uses.
    internal static bool TryEmuPerUnit(string units, out double emuPerUnit)
    {
        switch (units)
        {
            case "m":
                emuPerUnit = 36_000_000.0;
                return true;
            case "cm":
                emuPerUnit = 360_000.0;
                return true;
            case "mm":
                emuPerUnit = 36_000.0;
                return true;
            case "in":
                emuPerUnit = 914_400.0;
                return true;
            case "pt":
                emuPerUnit = 12_700.0;
                return true;
            case "pc":
                emuPerUnit = 152_400.0;
                return true;
            case "himetric":
                emuPerUnit = 360.0;
                return true;
            default:
                emuPerUnit = 0.0;
                return false;
        }
    }

    private static ColorSpec ReadColor(IReadOnlyList<InkBrushProperty> properties, List<string> defaulted)
    {
        InkBrushProperty? property = Find(properties, "color");
        if (property is not null)
        {
            string value = property.Value.Trim(' ', '\t', '\r', '\n');
            if (property.Units is null && value.Length == 7 && value[0] == '#' && IsHex(value.AsSpan(1)))
            {
                return ColorSpec.FromHex(value);
            }

            MarkDefaulted(defaulted, "color");
        }

        return ColorSpec.FromSrgb(0, 0, 0);
    }

    private static bool IsHex(ReadOnlySpan<char> digits)
    {
        foreach (char c in digits)
        {
            if (!(c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F'))
            {
                return false;
            }
        }

        return true;
    }

    private static Ratio ReadTransparency(IReadOnlyList<InkBrushProperty> properties, List<string> defaulted)
    {
        InkBrushProperty? property = Find(properties, "transparency");
        if (property is null)
        {
            return Ratio.Zero;
        }

        if (property.Units is null && TryParseInt(property.Value, out int value) && value is >= 0 and <= 255)
        {
            return Ratio.FromFraction(value / 255.0);
        }

        MarkDefaulted(defaulted, "transparency");
        return Ratio.Zero;
    }

    private static InkTip ReadTip(IReadOnlyList<InkBrushProperty> properties, List<string> defaulted)
    {
        InkBrushProperty? property = Find(properties, "tip");
        if (property is null)
        {
            return InkTip.Ellipse;
        }

        string value = property.Value.Trim(' ', '\t', '\r', '\n');
        if (property.Units is null)
        {
            if (string.Equals(value, "ellipse", StringComparison.Ordinal))
            {
                return InkTip.Ellipse;
            }

            if (string.Equals(value, "rectangle", StringComparison.Ordinal))
            {
                return InkTip.Rectangle;
            }
        }

        MarkDefaulted(defaulted, "tip");
        return InkTip.Ellipse;
    }

    private static bool ReadRasterOp(IReadOnlyList<InkBrushProperty> properties, List<string> defaulted)
    {
        InkBrushProperty? property = Find(properties, "rasterOp");
        if (property is null)
        {
            return false;
        }

        string value = property.Value.Trim(' ', '\t', '\r', '\n');
        if (property.Units is null && Array.IndexOf(s_rasterOps, value) >= 0)
        {
            return string.Equals(value, "maskPen", StringComparison.Ordinal);
        }

        MarkDefaulted(defaulted, "rasterOp");
        return false;
    }

    private static bool ReadBoolean(IReadOnlyList<InkBrushProperty> properties, string name, bool fallback, List<string> defaulted)
    {
        InkBrushProperty? property = Find(properties, name);
        if (property is null)
        {
            return fallback;
        }

        if (property.Units is null)
        {
            switch (property.Value.Trim(' ', '\t', '\r', '\n'))
            {
                case "true":
                case "1":
                    return true;
                case "false":
                case "0":
                    return false;
            }
        }

        MarkDefaulted(defaulted, name);
        return fallback;
    }

    private static (InkEffect Effect, string? RawEffect) ReadEffect(IReadOnlyList<InkBrushProperty> properties)
    {
        InkBrushProperty? property = Find(properties, "inkEffects");
        return property is null ? (InkEffect.None, null) : MapEffectToken(property.Value);
    }

    private static InkEffectTexture ReadTexture(IReadOnlyList<InkBrushProperty> properties, List<string> defaulted)
    {
        Length anchorX = ReadAnchor(properties, "anchorX", defaulted);
        Length anchorY = ReadAnchor(properties, "anchorY", defaulted);

        double scale = DefaultScaleFactor;
        InkBrushProperty? property = Find(properties, "scaleFactor");
        if (property is not null)
        {
            if (TryParseDecimal(property.Value, out double value) && value > 0.0 && value <= MaxScaleFactor)
            {
                scale = value;
            }
            else
            {
                MarkDefaulted(defaulted, "scaleFactor");
            }
        }

        return new InkEffectTexture(anchorX, anchorY, scale);
    }

    // The anchors are in High Metric Units (0.01 mm); the units attribute is not significant for them.
    private static Length ReadAnchor(IReadOnlyList<InkBrushProperty> properties, string name, List<string> defaulted)
    {
        InkBrushProperty? property = Find(properties, name);
        if (property is null)
        {
            return Length.Zero;
        }

        if (TryParseDecimal(property.Value, out double value) && Math.Abs(value) * 360.0 <= MaxLengthEmu)
        {
            return Length.From(value, LengthUnit.HundredthMillimeter);
        }

        MarkDefaulted(defaulted, name);
        return Length.Zero;
    }

    // xsd:decimal: an optional sign, digits with an optional fraction, no exponent, no "NaN" or "INF".
    private static bool TryParseDecimal(string text, out double value)
    {
        value = 0.0;
        ReadOnlySpan<char> span = text.AsSpan().Trim(" \t\r\n");
        if (span.Length == 0 || span.Length > MaxNumberLength)
        {
            return false;
        }

        int i = 0;
        if (span[0] is '+' or '-')
        {
            i = 1;
        }

        int digits = 0;
        bool point = false;
        for (; i < span.Length; i++)
        {
            char c = span[i];
            if (c is >= '0' and <= '9')
            {
                digits++;
            }
            else if (c == '.' && !point)
            {
                point = true;
            }
            else
            {
                return false;
            }
        }

        return digits > 0 && double.TryParse(span, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    // xsd:int: an optional sign and digits.
    private static bool TryParseInt(string text, out int value)
    {
        value = 0;
        ReadOnlySpan<char> span = text.AsSpan().Trim(" \t\r\n");
        return span.Length is > 0 and <= 12 && int.TryParse(span, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }
}
