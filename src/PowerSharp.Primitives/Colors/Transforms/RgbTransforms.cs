// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Primitives.Colors.Transforms;

/// <summary>
/// The transforms that work on the red, green and blue components (spec 04 section 6.8, FR-CORE-164 to FR-CORE-167,
/// FR-CORE-171, FR-CORE-172, FR-CORE-176): <c>tint</c>, <c>shade</c>, <c>comp</c>, <c>inv</c>, <c>gray</c>, the red, green
/// and blue families, <c>gamma</c> and <c>invGamma</c>. The running color is gamma-encoded; a step of a kind whose space is
/// <see cref="TransformSpace.Linear"/> decodes the components it reads, computes in linear light and encodes the components
/// it wrote, so a component a step does not touch (the green and blue components of <c>red</c>, for example) is passed on
/// bit for bit. Every result component is clamped to [0, 1].
/// </summary>
internal static class RgbTransforms
{
    // Rec. 709 / sRGB luminance weights of the section 6.8 gray row.
    private const double WeightRed = 0.2126;
    private const double WeightGreen = 0.7152;
    private const double WeightBlue = 0.0722;

    private enum Operation
    {
        Tint,
        Shade,
        Inverse,
        Set,
        Add,
        Multiply,
    }

    /// <summary>Tells whether a kind is handled by <see cref="Apply"/>.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for the 14 kinds <c>tint</c> to <c>gray</c>, <c>red</c> to <c>blueMod</c>, <c>gamma</c> and <c>invGamma</c>.</returns>
    internal static bool IsRgbKind(ColorTransformKind kind)
    {
        return kind is ColorTransformKind.Tint
            or ColorTransformKind.Shade
            or ColorTransformKind.Complement
            or ColorTransformKind.Inverse
            or ColorTransformKind.Gray
            or (>= ColorTransformKind.Red and <= ColorTransformKind.InverseGamma);
    }

    /// <summary>Applies one RGB-family transform to gamma-encoded components.</summary>
    /// <param name="transform">The transform; for a kind outside the family the components are left unchanged.</param>
    /// <param name="space">
    /// The space the step works in, from <see cref="TransformSpaceTable.GetSpace"/>. It is ignored by <c>comp</c>, which
    /// works on the encoded components, and by <c>gamma</c> and <c>invGamma</c>, which define their own conversion.
    /// </param>
    /// <param name="red">The encoded red component, in [0, 1]; receives the result.</param>
    /// <param name="green">The encoded green component, in [0, 1]; receives the result.</param>
    /// <param name="blue">The encoded blue component, in [0, 1]; receives the result.</param>
    internal static void Apply(ColorTransform transform, TransformSpace space, ref double red, ref double green, ref double blue)
    {
        double value = transform.RatioValue.ToFraction();
        switch (transform.Kind)
        {
            case ColorTransformKind.Tint:
                MapAll(Operation.Tint, value, space, ref red, ref green, ref blue);
                break;
            case ColorTransformKind.Shade:
                MapAll(Operation.Shade, value, space, ref red, ref green, ref blue);
                break;
            case ColorTransformKind.Inverse:
                MapAll(Operation.Inverse, value, space, ref red, ref green, ref blue);
                break;
            case ColorTransformKind.Complement:
                Complement(ref red, ref green, ref blue);
                break;
            case ColorTransformKind.Gray:
                Gray(space, ref red, ref green, ref blue);
                break;
            case ColorTransformKind.Red:
                red = Map(Operation.Set, red, value, space);
                break;
            case ColorTransformKind.RedOffset:
                red = Map(Operation.Add, red, value, space);
                break;
            case ColorTransformKind.RedModulation:
                red = Map(Operation.Multiply, red, value, space);
                break;
            case ColorTransformKind.Green:
                green = Map(Operation.Set, green, value, space);
                break;
            case ColorTransformKind.GreenOffset:
                green = Map(Operation.Add, green, value, space);
                break;
            case ColorTransformKind.GreenModulation:
                green = Map(Operation.Multiply, green, value, space);
                break;
            case ColorTransformKind.Blue:
                blue = Map(Operation.Set, blue, value, space);
                break;
            case ColorTransformKind.BlueOffset:
                blue = Map(Operation.Add, blue, value, space);
                break;
            case ColorTransformKind.BlueModulation:
                blue = Map(Operation.Multiply, blue, value, space);
                break;
            case ColorTransformKind.Gamma:
                // The input counts as linear light: each component goes through the encoding function.
                red = SrgbTransfer.Encode(red);
                green = SrgbTransfer.Encode(green);
                blue = SrgbTransfer.Encode(blue);
                break;
            case ColorTransformKind.InverseGamma:
                red = SrgbTransfer.Decode(red);
                green = SrgbTransfer.Decode(green);
                blue = SrgbTransfer.Decode(blue);
                break;
            default:
                break;
        }
    }

    private static void MapAll(Operation operation, double value, TransformSpace space, ref double red, ref double green, ref double blue)
    {
        red = Map(operation, red, value, space);
        green = Map(operation, green, value, space);
        blue = Map(operation, blue, value, space);
    }

    // One component through one operation in the given space; the result is an encoded component in [0, 1].
    private static double Map(Operation operation, double encoded, double value, TransformSpace space)
    {
        if (space == TransformSpace.Linear)
        {
            double linear = SrgbTransfer.Decode(encoded);
            return SrgbTransfer.Encode(Compute(operation, linear, value));
        }

        return TransformEngine.Clamp01(Compute(operation, encoded, value));
    }

    private static double Compute(Operation operation, double c, double v)
    {
        double result = operation switch
        {
            Operation.Tint => 1.0 - ((1.0 - c) * v),
            Operation.Shade => c * v,
            Operation.Inverse => 1.0 - c,
            Operation.Set => v,
            Operation.Add => c + v,
            Operation.Multiply => c * v,
            _ => c,
        };

        return TransformEngine.Clamp01(result);
    }

    // c' = max + min - c on the encoded components; the result always lies between min and max.
    private static void Complement(ref double red, ref double green, ref double blue)
    {
        double max = Math.Max(red, Math.Max(green, blue));
        double min = Math.Min(red, Math.Min(green, blue));
        double sum = max + min;
        red = TransformEngine.Clamp01(sum - red);
        green = TransformEngine.Clamp01(sum - green);
        blue = TransformEngine.Clamp01(sum - blue);
    }

    private static void Gray(TransformSpace space, ref double red, ref double green, ref double blue)
    {
        if (space == TransformSpace.Linear)
        {
            double luminance = (WeightRed * SrgbTransfer.Decode(red)) + (WeightGreen * SrgbTransfer.Decode(green)) + (WeightBlue * SrgbTransfer.Decode(blue));
            double encoded = SrgbTransfer.Encode(luminance);
            red = encoded;
            green = encoded;
            blue = encoded;
        }
        else
        {
            double y = TransformEngine.Clamp01((WeightRed * red) + (WeightGreen * green) + (WeightBlue * blue));
            red = y;
            green = y;
            blue = y;
        }
    }
}
