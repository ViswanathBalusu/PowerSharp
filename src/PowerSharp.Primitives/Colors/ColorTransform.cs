// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Text.Json.Serialization;

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// One color transform: its kind and its value in <see cref="Ratio"/> units, <see cref="Angle"/> units or 0
/// (FR-CORE-135, FR-CORE-160 to FR-CORE-162). The named factories validate their argument against the simple type of the
/// element (spec 04 section 5.2); the constructor stores any value, so that a reader keeps what the file says and a
/// writer or the resolver decides what to do with an out-of-range value (SR-CORE-026).
/// </summary>
/// <param name="Kind">The kind of transform.</param>
/// <param name="Value">The value in the units of the kind: 1/100,000 for ratios, 1/60,000 degree for angles, 0 for transforms without a value.</param>
/// <remarks>
/// Two transforms are equal when their kind and value are equal. A transform that was constructed with a <c>Kind</c> that
/// is not a defined member has no element name and is never in the schema range.
/// </remarks>
[JsonConverter(typeof(ColorTransformJsonConverter))]
public readonly record struct ColorTransform(ColorTransformKind Kind, int Value)
{
    /// <summary>Gets the value as a <see cref="Ratio"/> when the kind takes a percentage; <see cref="Ratio.Zero"/> for an angle or for a kind without a value.</summary>
    public Ratio RatioValue => IsRatioKind(Kind) ? new Ratio(Value) : Ratio.Zero;

    /// <summary>Gets the value as an <see cref="Angle"/> when the kind takes an angle (<c>hue</c> and <c>hueOff</c>); <see cref="Angle.Zero"/> for a percentage or for a kind without a value.</summary>
    public Angle AngleValue => IsAngleKind(Kind) ? new Angle(Value) : Angle.Zero;

    /// <summary>Gets a value telling whether the kind has a <c>val</c> attribute; <see langword="false"/> for <c>comp</c>, <c>inv</c>, <c>gray</c>, <c>gamma</c>, <c>invGamma</c> and for a kind that is not a defined member.</summary>
    public bool HasValue => IsRatioKind(Kind) || IsAngleKind(Kind);

    /// <summary>
    /// Gets a value telling whether <see cref="Value"/> is within the simple type of the element (spec 04 section 5.2): for example
    /// 0 to 100,000 for <c>tint</c>, at least 0 for <c>alphaMod</c>, 0 up to but excluding 360 degrees for <c>hue</c>, any
    /// <see cref="int"/> for <c>satOff</c>, and 0 for a kind without a value. <see langword="false"/> for a kind that is not a defined member.
    /// </summary>
    public bool IsInSchemaRange => IsInRange(Kind, Value);

    /// <summary>Gets the DrawingML local name of the element, for example <c>tint</c>, <c>lumMod</c> or <c>invGamma</c> (FR-CORE-162); empty for a kind that is not a defined member.</summary>
    public string ElementName => (uint)Kind < (uint)Names.Count ? Names.Elements[(int)Kind] : string.Empty;

    /// <summary>Creates <c>a:tint</c>.</summary>
    /// <param name="value">The amount of white to mix in, 0 percent to 100 percent (<c>ST_PositiveFixedPercentage</c>).</param>
    /// <returns>The transform.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is below 0 percent or above 100 percent.</exception>
    public static ColorTransform Tint(Ratio value)
    {
        return Create(ColorTransformKind.Tint, value);
    }

    /// <summary>Creates <c>a:shade</c>.</summary>
    /// <param name="value">The amount of the color that remains when mixing in black, 0 percent to 100 percent (<c>ST_PositiveFixedPercentage</c>).</param>
    /// <returns>The transform.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is below 0 percent or above 100 percent.</exception>
    public static ColorTransform Shade(Ratio value)
    {
        return Create(ColorTransformKind.Shade, value);
    }

    /// <summary>Creates <c>a:comp</c>, which has no value.</summary>
    /// <returns>The transform.</returns>
    public static ColorTransform Complement()
    {
        return new ColorTransform(ColorTransformKind.Complement, 0);
    }

    /// <summary>Creates <c>a:inv</c>, which has no value.</summary>
    /// <returns>The transform.</returns>
    public static ColorTransform Inverse()
    {
        return new ColorTransform(ColorTransformKind.Inverse, 0);
    }

    /// <summary>Creates <c>a:gray</c>, which has no value.</summary>
    /// <returns>The transform.</returns>
    public static ColorTransform Gray()
    {
        return new ColorTransform(ColorTransformKind.Gray, 0);
    }

    /// <summary>Creates <c>a:alpha</c>.</summary>
    /// <param name="value">The opacity, 0 percent to 100 percent (<c>ST_PositiveFixedPercentage</c>).</param>
    /// <returns>The transform.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is below 0 percent or above 100 percent.</exception>
    public static ColorTransform Alpha(Ratio value)
    {
        return Create(ColorTransformKind.Alpha, value);
    }

    /// <summary>Creates <c>a:alphaOff</c>.</summary>
    /// <param name="value">The change of the opacity, -100 percent to 100 percent (<c>ST_FixedPercentage</c>).</param>
    /// <returns>The transform.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is below -100 percent or above 100 percent.</exception>
    public static ColorTransform AlphaOffset(Ratio value)
    {
        return Create(ColorTransformKind.AlphaOffset, value);
    }

    /// <summary>Creates <c>a:alphaMod</c>.</summary>
    /// <param name="value">The factor for the opacity, 0 percent or more (<c>ST_PositivePercentage</c>).</param>
    /// <returns>The transform.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is below 0 percent.</exception>
    public static ColorTransform AlphaModulation(Ratio value)
    {
        return Create(ColorTransformKind.AlphaModulation, value);
    }

    /// <summary>Creates <c>a:hue</c>.</summary>
    /// <param name="value">The hue, 0 degrees up to but excluding 360 degrees (<c>ST_PositiveFixedAngle</c>).</param>
    /// <returns>The transform.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative or 360 degrees or more.</exception>
    public static ColorTransform Hue(Angle value)
    {
        return Create(ColorTransformKind.Hue, value);
    }

    /// <summary>Creates <c>a:hueOff</c>.</summary>
    /// <param name="value">The change of the hue; any angle (<c>ST_Angle</c>).</param>
    /// <returns>The transform.</returns>
    public static ColorTransform HueOffset(Angle value)
    {
        return Create(ColorTransformKind.HueOffset, value);
    }

    /// <summary>Creates <c>a:hueMod</c>.</summary>
    /// <param name="value">The factor for the hue, 0 percent or more (<c>ST_PositivePercentage</c>).</param>
    /// <returns>The transform.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is below 0 percent.</exception>
    public static ColorTransform HueModulation(Ratio value)
    {
        return Create(ColorTransformKind.HueModulation, value);
    }

    /// <summary>Creates <c>a:sat</c>.</summary>
    /// <param name="value">The saturation; any percentage (<c>ST_Percentage</c>), clamped when resolved.</param>
    /// <returns>The transform.</returns>
    public static ColorTransform Saturation(Ratio value)
    {
        return Create(ColorTransformKind.Saturation, value);
    }

    /// <summary>Creates <c>a:satOff</c>.</summary>
    /// <param name="value">The change of the saturation; any percentage (<c>ST_Percentage</c>).</param>
    /// <returns>The transform.</returns>
    public static ColorTransform SaturationOffset(Ratio value)
    {
        return Create(ColorTransformKind.SaturationOffset, value);
    }

    /// <summary>Creates <c>a:satMod</c>.</summary>
    /// <param name="value">The factor for the saturation; any percentage (<c>ST_Percentage</c>).</param>
    /// <returns>The transform.</returns>
    public static ColorTransform SaturationModulation(Ratio value)
    {
        return Create(ColorTransformKind.SaturationModulation, value);
    }

    /// <summary>Creates <c>a:lum</c>.</summary>
    /// <param name="value">The luminance; any percentage (<c>ST_Percentage</c>), clamped when resolved.</param>
    /// <returns>The transform.</returns>
    public static ColorTransform Luminance(Ratio value)
    {
        return Create(ColorTransformKind.Luminance, value);
    }

    /// <summary>Creates <c>a:lumOff</c>.</summary>
    /// <param name="value">The change of the luminance; any percentage (<c>ST_Percentage</c>).</param>
    /// <returns>The transform.</returns>
    public static ColorTransform LuminanceOffset(Ratio value)
    {
        return Create(ColorTransformKind.LuminanceOffset, value);
    }

    /// <summary>Creates <c>a:lumMod</c>.</summary>
    /// <param name="value">The factor for the luminance; any percentage (<c>ST_Percentage</c>).</param>
    /// <returns>The transform.</returns>
    public static ColorTransform LuminanceModulation(Ratio value)
    {
        return Create(ColorTransformKind.LuminanceModulation, value);
    }

    /// <summary>Creates <c>a:red</c>.</summary>
    /// <param name="value">The red component; any percentage (<c>ST_Percentage</c>), clamped when resolved.</param>
    /// <returns>The transform.</returns>
    public static ColorTransform Red(Ratio value)
    {
        return Create(ColorTransformKind.Red, value);
    }

    /// <summary>Creates <c>a:redOff</c>.</summary>
    /// <param name="value">The change of the red component; any percentage (<c>ST_Percentage</c>).</param>
    /// <returns>The transform.</returns>
    public static ColorTransform RedOffset(Ratio value)
    {
        return Create(ColorTransformKind.RedOffset, value);
    }

    /// <summary>Creates <c>a:redMod</c>.</summary>
    /// <param name="value">The factor for the red component; any percentage (<c>ST_Percentage</c>).</param>
    /// <returns>The transform.</returns>
    public static ColorTransform RedModulation(Ratio value)
    {
        return Create(ColorTransformKind.RedModulation, value);
    }

    /// <summary>Creates <c>a:green</c>.</summary>
    /// <param name="value">The green component; any percentage (<c>ST_Percentage</c>), clamped when resolved.</param>
    /// <returns>The transform.</returns>
    public static ColorTransform Green(Ratio value)
    {
        return Create(ColorTransformKind.Green, value);
    }

    /// <summary>Creates <c>a:greenOff</c>.</summary>
    /// <param name="value">The change of the green component; any percentage (<c>ST_Percentage</c>).</param>
    /// <returns>The transform.</returns>
    public static ColorTransform GreenOffset(Ratio value)
    {
        return Create(ColorTransformKind.GreenOffset, value);
    }

    /// <summary>Creates <c>a:greenMod</c>.</summary>
    /// <param name="value">The factor for the green component; any percentage (<c>ST_Percentage</c>).</param>
    /// <returns>The transform.</returns>
    public static ColorTransform GreenModulation(Ratio value)
    {
        return Create(ColorTransformKind.GreenModulation, value);
    }

    /// <summary>Creates <c>a:blue</c>.</summary>
    /// <param name="value">The blue component; any percentage (<c>ST_Percentage</c>), clamped when resolved.</param>
    /// <returns>The transform.</returns>
    public static ColorTransform Blue(Ratio value)
    {
        return Create(ColorTransformKind.Blue, value);
    }

    /// <summary>Creates <c>a:blueOff</c>.</summary>
    /// <param name="value">The change of the blue component; any percentage (<c>ST_Percentage</c>).</param>
    /// <returns>The transform.</returns>
    public static ColorTransform BlueOffset(Ratio value)
    {
        return Create(ColorTransformKind.BlueOffset, value);
    }

    /// <summary>Creates <c>a:blueMod</c>.</summary>
    /// <param name="value">The factor for the blue component; any percentage (<c>ST_Percentage</c>).</param>
    /// <returns>The transform.</returns>
    public static ColorTransform BlueModulation(Ratio value)
    {
        return Create(ColorTransformKind.BlueModulation, value);
    }

    /// <summary>Creates <c>a:gamma</c>, which has no value.</summary>
    /// <returns>The transform.</returns>
    public static ColorTransform Gamma()
    {
        return new ColorTransform(ColorTransformKind.Gamma, 0);
    }

    /// <summary>Creates <c>a:invGamma</c>, which has no value.</summary>
    /// <returns>The transform.</returns>
    public static ColorTransform InverseGamma()
    {
        return new ColorTransform(ColorTransformKind.InverseGamma, 0);
    }

    /// <summary>Finds the kind of a transform element by its DrawingML local name, comparing ordinally and case-sensitively (FR-CORE-162).</summary>
    /// <param name="elementName">The local name as UTF-16 characters, for example <c>lumMod</c>; without a prefix.</param>
    /// <param name="kind">The kind when the name is one of the 28 names; otherwise <see cref="ColorTransformKind.Tint"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="elementName"/> is the name of a transform element.</returns>
    public static bool TryGetKind(ReadOnlySpan<char> elementName, out ColorTransformKind kind)
    {
        int member = Names.Find(elementName);
        kind = member < 0 ? default : (ColorTransformKind)member;
        return member >= 0;
    }

    /// <summary>Finds the kind of a transform element by its DrawingML local name, comparing ordinally and case-sensitively (FR-CORE-162).</summary>
    /// <param name="utf8ElementName">The local name as UTF-8 bytes, for example <c>lumMod</c>; without a prefix.</param>
    /// <param name="kind">The kind when the bytes are one of the 28 names; otherwise <see cref="ColorTransformKind.Tint"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="utf8ElementName"/> is the name of a transform element.</returns>
    public static bool TryGetKind(ReadOnlySpan<byte> utf8ElementName, out ColorTransformKind kind)
    {
        int member = Names.Find(utf8ElementName);
        kind = member < 0 ? default : (ColorTransformKind)member;
        return member >= 0;
    }

    private static ColorTransform Create(ColorTransformKind kind, Ratio value)
    {
        if (!IsInRange(kind, value.Units))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The value is outside the range of the simple type of the " + Names.Elements[(int)kind] + " element.");
        }

        return new ColorTransform(kind, value.Units);
    }

    private static ColorTransform Create(ColorTransformKind kind, Angle value)
    {
        if (!IsInRange(kind, value.Units))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The value is outside the range of the simple type of the " + Names.Elements[(int)kind] + " element.");
        }

        return new ColorTransform(kind, value.Units);
    }

    private static bool IsRatioKind(ColorTransformKind kind)
    {
        return kind is ColorTransformKind.Tint
            or ColorTransformKind.Shade
            or (>= ColorTransformKind.Alpha and <= ColorTransformKind.AlphaModulation)
            or (>= ColorTransformKind.HueModulation and <= ColorTransformKind.BlueModulation);
    }

    private static bool IsAngleKind(ColorTransformKind kind)
    {
        return kind is ColorTransformKind.Hue or ColorTransformKind.HueOffset;
    }

    private static bool IsInRange(ColorTransformKind kind, int value)
    {
        switch (kind)
        {
            case ColorTransformKind.Tint:
            case ColorTransformKind.Shade:
            case ColorTransformKind.Alpha:
                return value is >= 0 and <= Ratio.UnitsPerWhole;
            case ColorTransformKind.AlphaOffset:
                return value is >= -Ratio.UnitsPerWhole and <= Ratio.UnitsPerWhole;
            case ColorTransformKind.AlphaModulation:
            case ColorTransformKind.HueModulation:
                return value >= 0;
            case ColorTransformKind.Hue:
                return value is >= 0 and < Angle.FullCircleUnits;
            case ColorTransformKind.HueOffset:
                return true;
            case ColorTransformKind.Complement:
            case ColorTransformKind.Inverse:
            case ColorTransformKind.Gray:
            case ColorTransformKind.Gamma:
            case ColorTransformKind.InverseGamma:
                return value == 0;
            default:
                // The remaining kinds are ST_Percentage, which is the whole Int32 range.
                return (uint)kind <= (uint)ColorTransformKind.BlueModulation;
        }
    }

    // The names of the 28 elements in the order of the kinds, and a binary search over them in ordinal order. Element
    // names are ASCII, so the UTF-16 and UTF-8 orders are the same.
    private static class Names
    {
        public static readonly string[] Elements =
        [
            "tint",
            "shade",
            "comp",
            "inv",
            "gray",
            "alpha",
            "alphaOff",
            "alphaMod",
            "hue",
            "hueOff",
            "hueMod",
            "sat",
            "satOff",
            "satMod",
            "lum",
            "lumOff",
            "lumMod",
            "red",
            "redOff",
            "redMod",
            "green",
            "greenOff",
            "greenMod",
            "blue",
            "blueOff",
            "blueMod",
            "gamma",
            "invGamma",
        ];

        private static readonly byte[][] s_utf8Elements = CreateUtf8(Elements);
        private static readonly int[] s_kindsInNameOrder = CreateOrder(Elements);

        public static int Count => Elements.Length;

        public static int Find(ReadOnlySpan<char> name)
        {
            int low = 0;
            int high = s_kindsInNameOrder.Length - 1;
            while (low <= high)
            {
                int middle = low + ((high - low) >> 1);
                int member = s_kindsInNameOrder[middle];
                int order = name.SequenceCompareTo(Elements[member].AsSpan());
                if (order == 0)
                {
                    return member;
                }

                if (order < 0)
                {
                    high = middle - 1;
                }
                else
                {
                    low = middle + 1;
                }
            }

            return -1;
        }

        public static int Find(ReadOnlySpan<byte> name)
        {
            int low = 0;
            int high = s_kindsInNameOrder.Length - 1;
            while (low <= high)
            {
                int middle = low + ((high - low) >> 1);
                int member = s_kindsInNameOrder[middle];
                int order = name.SequenceCompareTo(s_utf8Elements[member].AsSpan());
                if (order == 0)
                {
                    return member;
                }

                if (order < 0)
                {
                    high = middle - 1;
                }
                else
                {
                    low = middle + 1;
                }
            }

            return -1;
        }

        private static byte[][] CreateUtf8(string[] names)
        {
            byte[][] bytes = new byte[names.Length][];
            for (int i = 0; i < names.Length; i++)
            {
                bytes[i] = Encoding.UTF8.GetBytes(names[i]);
            }

            return bytes;
        }

        private static int[] CreateOrder(string[] names)
        {
            int[] order = new int[names.Length];
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            Array.Sort(order, (a, b) => string.CompareOrdinal(names[a], names[b]));
            return order;
        }
    }
}
