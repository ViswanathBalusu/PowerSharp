// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Ppt.Geometry;

/// <summary>The formulas of the <c>SG</c> record ([MS-ODRAW] 2.2.58, <c>sgf</c>).</summary>
internal enum BinaryFormula : ushort
{
    /// <summary>a + b − c.</summary>
    Sum = 0,

    /// <summary>a × b ÷ c.</summary>
    Product = 1,

    /// <summary>(a + b) ÷ 2.</summary>
    Mid = 2,

    /// <summary>|a|.</summary>
    Absolute = 3,

    /// <summary>The lesser of a and b.</summary>
    Min = 4,

    /// <summary>The greater of a and b.</summary>
    Max = 5,

    /// <summary>b when a is greater than 0, else c.</summary>
    If = 6,

    /// <summary>√(a² + b² + c²).</summary>
    Mod = 7,

    /// <summary>The angle atan2(b, a) in 16.16 degrees.</summary>
    ArcTan2 = 8,

    /// <summary>a × sin(b).</summary>
    Sin = 9,

    /// <summary>a × cos(b).</summary>
    Cos = 10,

    /// <summary>a × cos(atan2(c, b)).</summary>
    CosArcTan2 = 11,

    /// <summary>a × sin(atan2(c, b)).</summary>
    SinArcTan2 = 12,

    /// <summary>√a.</summary>
    SquareRoot = 13,

    /// <summary>a + (b − c) × 2¹⁶: an angle and two whole degrees.</summary>
    SumAngle = 14,

    /// <summary>c × √(1 − (a ÷ b)²).</summary>
    Ellipse = 15,

    /// <summary>a × tan(b).</summary>
    Tan = 16,
}

/// <summary>One operand of an <c>SG</c> record: a constant of 16 bits or a reference to a property or another formula.</summary>
/// <param name="IsReference">Whether <paramref name="Value"/> is a reference (<c>fCalculatedParam</c>).</param>
/// <param name="Value">The constant or the reference.</param>
internal readonly record struct BinaryOperand(bool IsReference, ushort Value)
{
    /// <summary>The first reference to another formula.</summary>
    internal const ushort FirstGuide = 0x0400;

    /// <summary>The last reference to another formula.</summary>
    internal const ushort LastGuide = 0x047F;

    /// <summary>The reference to <c>adjustValue</c>; the other seven follow.</summary>
    internal const ushort FirstAdjust = 0x0147;

    /// <summary>The reference to the width of the shape in EMU.</summary>
    internal const ushort ShapeWidth = 0x04FC;

    /// <summary>The reference to the height of the shape in EMU.</summary>
    internal const ushort ShapeHeight = 0x04FD;

    /// <summary>The reference to half the width of the shape in EMU.</summary>
    internal const ushort HalfShapeWidth = 0x04FE;

    /// <summary>The reference to half the height of the shape in EMU.</summary>
    internal const ushort HalfShapeHeight = 0x04FF;

    /// <summary>Makes a constant.</summary>
    /// <param name="value">The constant.</param>
    /// <returns>The operand.</returns>
    internal static BinaryOperand Constant(ushort value)
    {
        return new BinaryOperand(false, value);
    }

    /// <summary>Makes a reference to another formula.</summary>
    /// <param name="index">The index of the formula.</param>
    /// <returns>The operand.</returns>
    internal static BinaryOperand Guide(int index)
    {
        return new BinaryOperand(true, (ushort)(FirstGuide + index));
    }
}

/// <summary>An <c>SG</c> record.</summary>
/// <param name="Formula">The formula.</param>
/// <param name="A">The first operand.</param>
/// <param name="B">The second operand.</param>
/// <param name="C">The third operand.</param>
internal readonly record struct BinaryGuide(BinaryFormula Formula, BinaryOperand A, BinaryOperand B, BinaryOperand C)
{
    /// <summary>The bytes of the record.</summary>
    internal const int Size = 8;

    /// <summary>Reads a record.</summary>
    /// <param name="source">At least <see cref="Size"/> bytes.</param>
    /// <returns>The record.</returns>
    internal static BinaryGuide Read(ReadOnlySpan<byte> source)
    {
        ushort head = BinaryPrimitives.ReadUInt16LittleEndian(source);
        return new BinaryGuide(
            (BinaryFormula)(head & 0x1FFF),
            new BinaryOperand((head & 0x2000) != 0, BinaryPrimitives.ReadUInt16LittleEndian(source[2..])),
            new BinaryOperand((head & 0x4000) != 0, BinaryPrimitives.ReadUInt16LittleEndian(source[4..])),
            new BinaryOperand((head & 0x8000) != 0, BinaryPrimitives.ReadUInt16LittleEndian(source[6..])));
    }

    /// <summary>Writes the record.</summary>
    /// <param name="target">At least <see cref="Size"/> bytes.</param>
    internal void Write(Span<byte> target)
    {
        int head = (ushort)Formula & 0x1FFF;
        head |= (A.IsReference ? 0x2000 : 0) | (B.IsReference ? 0x4000 : 0) | (C.IsReference ? 0x8000 : 0);
        BinaryPrimitives.WriteUInt16LittleEndian(target, (ushort)head);
        BinaryPrimitives.WriteUInt16LittleEndian(target[2..], A.Value);
        BinaryPrimitives.WriteUInt16LittleEndian(target[4..], B.Value);
        BinaryPrimitives.WriteUInt16LittleEndian(target[6..], C.Value);
    }
}

/// <summary>What the formulas of a shape can refer to besides each other.</summary>
/// <param name="Left"><c>geoLeft</c>.</param>
/// <param name="Top"><c>geoTop</c>.</param>
/// <param name="Right"><c>geoRight</c>.</param>
/// <param name="Bottom"><c>geoBottom</c>.</param>
internal sealed record GuideContext(int Left = 0, int Top = 0, int Right = 21600, int Bottom = 21600)
{
    /// <summary>The adjust values of the shape, adjust value 1 first; a missing one is 0.</summary>
    internal IReadOnlyList<int> Adjusts { get; init; } = [];

    /// <summary><c>xLimo</c>.</summary>
    internal int LimitX { get; init; } = int.MinValue;

    /// <summary><c>yLimo</c>.</summary>
    internal int LimitY { get; init; } = int.MinValue;

    /// <summary>Whether the shape has a line.</summary>
    internal bool HasLine { get; init; } = true;

    /// <summary>The width of the line in EMU.</summary>
    internal int LineWidth { get; init; } = 9525;

    /// <summary>The width of the shape in EMU; only the evaluation needs it.</summary>
    internal double ShapeWidth { get; init; }

    /// <summary>The height of the shape in EMU; only the evaluation needs it.</summary>
    internal double ShapeHeight { get; init; }
}

/// <summary>
/// Converts the guide formulas of custom geometry between the binary format and the model (spec 22 section 6.4 step 5, T22.10.04). A guide of the
/// model has the value that the formula has in the binary format, angles included: they stay in 16.16 degrees and are scaled where a function
/// takes or gives them.
/// </summary>
internal static class GuideFormulaConverter
{
    /// <summary>The most formulas that <c>pGuides</c> may have ([MS-ODRAW] 2.3.6.27).</summary>
    internal const int MaxBinaryGuides = 128;

    private const int EmuPerPixel = 9525;

    // 60,000 units of the model for 65,536 of the binary format, in lowest terms.
    private const int ModelTurn = 1875;
    private const int BinaryTurn = 2048;

    /// <summary>Gets the name of the guide that a formula becomes.</summary>
    /// <param name="index">The index of the formula.</param>
    /// <returns>The name.</returns>
    internal static string NameOf(int index)
    {
        return "G" + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Gets the name of the guide of an adjust value.</summary>
    /// <param name="number">The number of the adjust value, 1 to 8.</param>
    /// <returns>The name.</returns>
    internal static string AdjustNameOf(int number)
    {
        return "adj" + number.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Converts the formulas of a shape to guides of the model.</summary>
    /// <param name="formulas">The formulas in their order.</param>
    /// <param name="context">What they refer to.</param>
    /// <returns>The guides: for each formula the helpers it needs and then the guide with <see cref="NameOf"/>.</returns>
    internal static List<GeometryGuide> ToModel(ReadOnlySpan<BinaryGuide> formulas, GuideContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var guides = new List<GeometryGuide>(formulas.Length * 2);
        for (int i = 0; i < formulas.Length; i++)
        {
            ToModel(formulas[i], i, context, guides);
        }

        return guides;
    }

    /// <summary>
    /// Converts guides of the model to formulas. A formula takes constants of 16 bits only, so greater ones, negative ones, <c>pin</c> and the
    /// angles need formulas of their own.
    /// </summary>
    /// <param name="adjusts">The adjust values: their guides are references to the properties.</param>
    /// <param name="guides">The guides in their order.</param>
    /// <param name="formulas">The formulas.</param>
    /// <param name="indexes">The index of the formula that holds each guide.</param>
    /// <returns><see langword="false"/> when a guide has no binary form or more than <see cref="MaxBinaryGuides"/> formulas are needed.</returns>
    internal static bool TryToBinary(
        IReadOnlyList<GeometryGuide> adjusts,
        IReadOnlyList<GeometryGuide> guides,
        [NotNullWhen(true)] out List<BinaryGuide>? formulas,
        [NotNullWhen(true)] out Dictionary<string, int>? indexes)
    {
        ArgumentNullException.ThrowIfNull(adjusts);
        ArgumentNullException.ThrowIfNull(guides);
        var writer = new BinaryWriter(adjusts);
        foreach (GeometryGuide guide in guides)
        {
            if (!writer.TryAdd(guide))
            {
                formulas = null;
                indexes = null;
                return false;
            }
        }

        formulas = writer.Formulas;
        indexes = writer.Indexes;
        return true;
    }

    /// <summary>Computes the formulas for one size of the shape, for the parts of the geometry that need numbers.</summary>
    /// <param name="formulas">The formulas.</param>
    /// <param name="context">What they refer to.</param>
    /// <returns>The values; a formula that has no finite value counts as 0.</returns>
    internal static double[] Evaluate(ReadOnlySpan<BinaryGuide> formulas, GuideContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        double[] values = new double[formulas.Length];
        for (int i = 0; i < formulas.Length; i++)
        {
            BinaryGuide formula = formulas[i];
            double a = Evaluate(formula.A, i, values, context);
            double b = Evaluate(formula.B, i, values, context);
            double c = Evaluate(formula.C, i, values, context);
            double value = formula.Formula switch
            {
                BinaryFormula.Sum => a + b - c,
                BinaryFormula.Product => a * b / c,
                BinaryFormula.Mid => (a + b) / 2,
                BinaryFormula.Absolute => Math.Abs(a),
                BinaryFormula.Min => Math.Min(a, b),
                BinaryFormula.Max => Math.Max(a, b),
                BinaryFormula.If => a > 0 ? b : c,
                BinaryFormula.Mod => Math.Sqrt((a * a) + (b * b) + (c * c)),
                BinaryFormula.ArcTan2 => DeterministicMath.Atan2(b, a) * 180 / Math.PI * 65536,
                BinaryFormula.Sin => a * DeterministicMath.Sin(ToRadians(b)),
                BinaryFormula.Cos => a * DeterministicMath.Cos(ToRadians(b)),
                BinaryFormula.CosArcTan2 => a * DeterministicMath.Cos(DeterministicMath.Atan2(c, b)),
                BinaryFormula.SinArcTan2 => a * DeterministicMath.Sin(DeterministicMath.Atan2(c, b)),
                BinaryFormula.SquareRoot => Math.Sqrt(a),
                BinaryFormula.SumAngle => a + ((b - c) * 65536),
                BinaryFormula.Ellipse => c * Math.Sqrt(1 - (a / b * (a / b))),
                BinaryFormula.Tan => a * DeterministicMath.Tan(ToRadians(b)),
                _ => 0,
            };
            values[i] = double.IsFinite(value) ? value : 0;
        }

        return values;
    }

    private static double Evaluate(BinaryOperand operand, int current, double[] values, GuideContext context)
    {
        if (!operand.IsReference)
        {
            return operand.Value;
        }

        return operand.Value switch
        {
            >= BinaryOperand.FirstGuide and <= BinaryOperand.LastGuide => operand.Value - BinaryOperand.FirstGuide < current ? values[operand.Value - BinaryOperand.FirstGuide] : 0,
            BinaryOperand.ShapeWidth => context.ShapeWidth,
            BinaryOperand.ShapeHeight => context.ShapeHeight,
            BinaryOperand.HalfShapeWidth => context.ShapeWidth / 2,
            BinaryOperand.HalfShapeHeight => context.ShapeHeight / 2,
            0x04F8 => context.ShapeWidth / EmuPerPixel,
            0x04F9 => context.ShapeHeight / EmuPerPixel,
            _ => GetConstant(operand.Value, context),
        };
    }

    // The references whose value does not depend on the size of the shape ([MS-ODRAW] 2.2.58, the table of param1).
    private static double GetConstant(ushort reference, GuideContext context)
    {
        return reference switch
        {
            0x0140 => ((double)context.Left + context.Right) / 2,
            0x0141 => ((double)context.Top + context.Bottom) / 2,
            0x0142 => (double)context.Right - context.Left,
            0x0143 => (double)context.Bottom - context.Top,
            >= BinaryOperand.FirstAdjust and < BinaryOperand.FirstAdjust + 8 =>
                reference - BinaryOperand.FirstAdjust < context.Adjusts.Count ? context.Adjusts[reference - BinaryOperand.FirstAdjust] : 0,
            0x0153 => context.LimitX,
            0x0154 => context.LimitY,
            0x01FC => context.HasLine ? 1 : 0,
            0x04F7 => (double)context.LineWidth / EmuPerPixel,
            _ => 0,
        };
    }

    private static double ToRadians(double fixedDegrees)
    {
        return fixedDegrees / 65536 * Math.PI / 180;
    }

    private static void ToModel(in BinaryGuide formula, int index, GuideContext context, List<GeometryGuide> guides)
    {
        string name = NameOf(index);
        GeometryValue a = Operand(formula.A, index, "a", context, guides);
        GeometryValue b = Operand(formula.B, index, "b", context, guides);
        GeometryValue c = Operand(formula.C, index, "c", context, guides);
        switch (formula.Formula)
        {
            case BinaryFormula.Sum:
                Add(guides, name, GuideOperator.AddSubtract, a, b, c);
                break;
            case BinaryFormula.Product:
                Add(guides, name, GuideOperator.MultiplyDivide, a, b, c);
                break;
            case BinaryFormula.Mid:
                Add(guides, name, GuideOperator.AddDivide, a, b, GeometryValue.Of(2));
                break;
            case BinaryFormula.Absolute:
                Add(guides, name, GuideOperator.Absolute, a);
                break;
            case BinaryFormula.Min:
                Add(guides, name, GuideOperator.Minimum, a, b);
                break;
            case BinaryFormula.Max:
                Add(guides, name, GuideOperator.Maximum, a, b);
                break;
            case BinaryFormula.If:
                Add(guides, name, GuideOperator.IfElse, a, b, c);
                break;
            case BinaryFormula.Mod:
                Add(guides, name, GuideOperator.Modulus, a, b, c);
                break;
            case BinaryFormula.ArcTan2:
                Add(guides, name + "m", GuideOperator.ArcTan2, a, b);
                Add(guides, name, GuideOperator.MultiplyDivide, GeometryValue.Guide(name + "m"), GeometryValue.Of(BinaryTurn), GeometryValue.Of(ModelTurn));
                break;
            case BinaryFormula.Sin:
            case BinaryFormula.Cos:
            case BinaryFormula.Tan:
                Add(guides, name + "m", GuideOperator.MultiplyDivide, b, GeometryValue.Of(ModelTurn), GeometryValue.Of(BinaryTurn));
                Add(guides, name, ToOperator(formula.Formula), a, GeometryValue.Guide(name + "m"));
                break;
            case BinaryFormula.CosArcTan2:
                Add(guides, name, GuideOperator.CosArcTan2, a, b, c);
                break;
            case BinaryFormula.SinArcTan2:
                Add(guides, name, GuideOperator.SinArcTan2, a, b, c);
                break;
            case BinaryFormula.SquareRoot:
                Add(guides, name, GuideOperator.SquareRoot, a);
                break;
            case BinaryFormula.SumAngle:
                // PowerPoint subtracts the third operand as it does for a sum; [MS-ODRAW] writes a plus sign.
                Add(guides, name + "m", GuideOperator.AddSubtract, b, GeometryValue.Of(0), c);
                Add(guides, name + "n", GuideOperator.MultiplyDivide, GeometryValue.Guide(name + "m"), GeometryValue.Of(65536), GeometryValue.Of(1));
                Add(guides, name, GuideOperator.AddSubtract, a, GeometryValue.Guide(name + "n"), GeometryValue.Of(0));
                break;
            case BinaryFormula.Ellipse:
                Add(guides, name + "m", GuideOperator.MultiplyDivide, a, a, GeometryValue.Of(1));
                Add(guides, name + "n", GuideOperator.MultiplyDivide, b, b, GeometryValue.Of(1));
                Add(guides, name + "o", GuideOperator.AddSubtract, GeometryValue.Guide(name + "n"), GeometryValue.Of(0), GeometryValue.Guide(name + "m"));
                Add(guides, name + "p", GuideOperator.SquareRoot, GeometryValue.Guide(name + "o"));
                Add(guides, name + "q", GuideOperator.Absolute, b);
                Add(guides, name, GuideOperator.MultiplyDivide, c, GeometryValue.Guide(name + "p"), GeometryValue.Guide(name + "q"));
                break;
            default:
                Add(guides, name, GuideOperator.Value, GeometryValue.Of(0));
                break;
        }
    }

    private static GuideOperator ToOperator(BinaryFormula formula)
    {
        return formula switch
        {
            BinaryFormula.Sin => GuideOperator.Sine,
            BinaryFormula.Cos => GuideOperator.Cosine,
            _ => GuideOperator.Tangent,
        };
    }

    private static GeometryValue Operand(BinaryOperand operand, int index, string suffix, GuideContext context, List<GeometryGuide> guides)
    {
        if (!operand.IsReference)
        {
            return GeometryValue.Of(operand.Value);
        }

        switch (operand.Value)
        {
            case >= BinaryOperand.FirstGuide and <= BinaryOperand.LastGuide:
                // A formula may use the ones before it only; a reference that breaks the rule reads as 0, so no cycle can arise.
                return operand.Value - BinaryOperand.FirstGuide < index ? GeometryValue.Guide(NameOf(operand.Value - BinaryOperand.FirstGuide)) : GeometryValue.Of(0);
            case >= BinaryOperand.FirstAdjust and < BinaryOperand.FirstAdjust + 8:
                return GeometryValue.Guide(AdjustNameOf(operand.Value - BinaryOperand.FirstAdjust + 1));
            case BinaryOperand.ShapeWidth:
                return GeometryValue.Guide("w");
            case BinaryOperand.ShapeHeight:
                return GeometryValue.Guide("h");
            case BinaryOperand.HalfShapeWidth:
                return GeometryValue.Guide("wd2");
            case BinaryOperand.HalfShapeHeight:
                return GeometryValue.Guide("hd2");
            case 0x04F8:
            case 0x04F9:
                string pixels = NameOf(index) + suffix;
                Add(guides, pixels, GuideOperator.MultiplyDivide, GeometryValue.Guide(operand.Value == 0x04F8 ? "w" : "h"), GeometryValue.Of(1), GeometryValue.Of(EmuPerPixel));
                return GeometryValue.Guide(pixels);
            default:
                double value = GetConstant(operand.Value, context);
                if (value == Math.Floor(value))
                {
                    return GeometryValue.Of((long)value);
                }

                string fraction = NameOf(index) + suffix;
                Add(guides, fraction, GuideOperator.MultiplyDivide, GeometryValue.Of((long)Math.Round(value * EmuPerPixel * 2)), GeometryValue.Of(1), GeometryValue.Of(EmuPerPixel * 2));
                return GeometryValue.Guide(fraction);
        }
    }

    private static void Add(List<GeometryGuide> guides, string name, GuideOperator op, GeometryValue a, GeometryValue? b = null, GeometryValue? c = null)
    {
        guides.Add(new GeometryGuide(name, new GuideFormula(op, a, b, c)));
    }

    // Collects formulas and hands out operands for constants and guides.
    private sealed class BinaryWriter
    {
        private readonly Dictionary<string, int> _adjusts = new(StringComparer.Ordinal);
        private readonly Dictionary<long, int> _constants = [];

        internal BinaryWriter(IReadOnlyList<GeometryGuide> adjusts)
        {
            for (int i = 0; i < adjusts.Count && i < 8; i++)
            {
                _ = _adjusts.TryAdd(adjusts[i].Name, i);
            }
        }

        internal List<BinaryGuide> Formulas { get; } = [];

        internal Dictionary<string, int> Indexes { get; } = new(StringComparer.Ordinal);

        internal bool TryAdd(GeometryGuide guide)
        {
            GuideFormula formula = guide.Formula;
            if (!TryGet(formula.A, out BinaryOperand a) || !TryGet(formula.B, out BinaryOperand b) || !TryGet(formula.C, out BinaryOperand c))
            {
                return false;
            }

            var zero = BinaryOperand.Constant(0);
            BinaryOperand result;
            switch (formula.Operator)
            {
                case GuideOperator.MultiplyDivide:
                    result = Emit(BinaryFormula.Product, a, b, c);
                    break;
                case GuideOperator.AddSubtract:
                    result = Emit(BinaryFormula.Sum, a, b, c);
                    break;
                case GuideOperator.AddDivide:
                    result = Emit(BinaryFormula.Product, Emit(BinaryFormula.Sum, a, b, zero), BinaryOperand.Constant(1), c);
                    break;
                case GuideOperator.IfElse:
                    result = Emit(BinaryFormula.If, a, b, c);
                    break;
                case GuideOperator.Absolute:
                    result = Emit(BinaryFormula.Absolute, a, zero, zero);
                    break;
                case GuideOperator.Minimum:
                    result = Emit(BinaryFormula.Min, a, b, zero);
                    break;
                case GuideOperator.Maximum:
                    result = Emit(BinaryFormula.Max, a, b, zero);
                    break;
                case GuideOperator.Modulus:
                    result = Emit(BinaryFormula.Mod, a, b, c);
                    break;
                case GuideOperator.SquareRoot:
                    result = Emit(BinaryFormula.SquareRoot, a, zero, zero);
                    break;
                case GuideOperator.ArcTan2:
                    result = Emit(BinaryFormula.Product, Emit(BinaryFormula.ArcTan2, a, b, zero), BinaryOperand.Constant(ModelTurn), BinaryOperand.Constant(BinaryTurn));
                    break;
                case GuideOperator.Sine:
                    result = Emit(BinaryFormula.Sin, a, ToBinaryAngle(b), zero);
                    break;
                case GuideOperator.Cosine:
                    result = Emit(BinaryFormula.Cos, a, ToBinaryAngle(b), zero);
                    break;
                case GuideOperator.Tangent:
                    result = Emit(BinaryFormula.Tan, a, ToBinaryAngle(b), zero);
                    break;
                case GuideOperator.CosArcTan2:
                    result = Emit(BinaryFormula.CosArcTan2, a, b, c);
                    break;
                case GuideOperator.SinArcTan2:
                    result = Emit(BinaryFormula.SinArcTan2, a, b, c);
                    break;
                case GuideOperator.Pin:
                    // y < x gives x, else y > z gives z, else y; in this order, which also holds when x is greater than z.
                    BinaryOperand upper = Emit(BinaryFormula.If, Emit(BinaryFormula.Sum, b, zero, c), c, b);
                    result = Emit(BinaryFormula.If, Emit(BinaryFormula.Sum, a, zero, b), a, upper);
                    break;
                case GuideOperator.Value:
                    result = Emit(BinaryFormula.Sum, a, zero, zero);
                    break;
                default:
                    return false;
            }

            Indexes[guide.Name] = result.Value - BinaryOperand.FirstGuide;
            return Formulas.Count <= MaxBinaryGuides;
        }

        private BinaryOperand ToBinaryAngle(BinaryOperand angle)
        {
            return Emit(BinaryFormula.Product, angle, BinaryOperand.Constant(BinaryTurn), BinaryOperand.Constant(ModelTurn));
        }

        // The operand of a formula that is one too many is never written: TryAdd fails for the guide.
        private BinaryOperand Emit(BinaryFormula formula, BinaryOperand a, BinaryOperand b, BinaryOperand c)
        {
            Formulas.Add(new BinaryGuide(formula, a, b, c));
            return BinaryOperand.Guide(Math.Min(Formulas.Count - 1, MaxBinaryGuides));
        }

        private bool TryGet(GeometryValue? value, out BinaryOperand operand)
        {
            operand = BinaryOperand.Constant(0);
            if (value is not GeometryValue present)
            {
                return true;
            }

            if (present.GuideName is not { } name)
            {
                operand = ToConstant(present.Literal);
                return true;
            }

            if (_adjusts.TryGetValue(name, out int adjust))
            {
                operand = new BinaryOperand(true, (ushort)(BinaryOperand.FirstAdjust + adjust));
                return true;
            }

            if (Indexes.TryGetValue(name, out int index))
            {
                operand = BinaryOperand.Guide(index);
                return true;
            }

            return TryGetBuiltIn(name, out operand);
        }

        // Every constant beyond 16 bits is high × 32768 + low, and a negative one is subtracted from 0.
        private BinaryOperand ToConstant(long value)
        {
            if (value is >= 0 and <= ushort.MaxValue)
            {
                return BinaryOperand.Constant((ushort)value);
            }

            if (_constants.TryGetValue(value, out int known))
            {
                return BinaryOperand.Guide(known);
            }

            var zero = BinaryOperand.Constant(0);
            BinaryOperand result = value < 0
                ? Emit(BinaryFormula.Sum, zero, zero, ToConstant(value == long.MinValue ? long.MaxValue : -value))
                : Emit(
                    BinaryFormula.Sum,
                    Emit(BinaryFormula.Product, ToConstant(value >> 15), BinaryOperand.Constant(1 << 15), BinaryOperand.Constant(1)),
                    BinaryOperand.Constant((ushort)(value & 0x7FFF)),
                    zero);
            _constants[value] = result.Value - BinaryOperand.FirstGuide;
            return result;
        }

        // The built-in guides of ECMA-376 Part 1 §20.1.9.11 as far as they are lengths of the shape or constant angles.
        private bool TryGetBuiltIn(string name, out BinaryOperand operand)
        {
            BinaryOperand width = new(true, BinaryOperand.ShapeWidth);
            BinaryOperand height = new(true, BinaryOperand.ShapeHeight);
            switch (name)
            {
                case "l":
                case "t":
                    operand = BinaryOperand.Constant(0);
                    return true;
                case "w":
                case "r":
                    operand = width;
                    return true;
                case "h":
                case "b":
                    operand = height;
                    return true;
                case "hc":
                case "wd2":
                    operand = new BinaryOperand(true, BinaryOperand.HalfShapeWidth);
                    return true;
                case "vc":
                case "hd2":
                    operand = new BinaryOperand(true, BinaryOperand.HalfShapeHeight);
                    return true;
                case "ss":
                    operand = Emit(BinaryFormula.Min, width, height, BinaryOperand.Constant(0));
                    return true;
                case "ls":
                    operand = Emit(BinaryFormula.Max, width, height, BinaryOperand.Constant(0));
                    return true;
                case "cd2":
                    operand = ToConstant(10_800_000);
                    return true;
                case "cd4":
                    operand = ToConstant(5_400_000);
                    return true;
                case "cd8":
                    operand = ToConstant(2_700_000);
                    return true;
                case "3cd4":
                    operand = ToConstant(16_200_000);
                    return true;
                case "3cd8":
                    operand = ToConstant(8_100_000);
                    return true;
                case "5cd8":
                    operand = ToConstant(13_500_000);
                    return true;
                case "7cd8":
                    operand = ToConstant(18_900_000);
                    return true;
                default:
                    return TryGetFraction(name, width, height, out operand);
            }
        }

        // wdN, hdN and ssdN: a side divided by N.
        private bool TryGetFraction(string name, BinaryOperand width, BinaryOperand height, out BinaryOperand operand)
        {
            operand = default;
            int digits = name.StartsWith("ssd", StringComparison.Ordinal) ? 3 : 2;
            if (name.Length <= digits || !ushort.TryParse(name.AsSpan(digits), NumberStyles.None, CultureInfo.InvariantCulture, out ushort divisor) || divisor == 0)
            {
                return false;
            }

            BinaryOperand side;
            switch (name[..digits])
            {
                case "wd":
                    side = width;
                    break;
                case "hd":
                    side = height;
                    break;
                case "ssd":
                    side = Emit(BinaryFormula.Min, width, height, BinaryOperand.Constant(0));
                    break;
                default:
                    return false;
            }

            operand = Emit(BinaryFormula.Product, side, BinaryOperand.Constant(1), BinaryOperand.Constant(divisor));
            return true;
        }
    }
}
