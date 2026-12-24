// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// What an adjust value of a preset shape is and where it stands (spec 09 section 3.5, FR-SHP-085): returned by
/// <see cref="PresetGeometry.DescribeAdjustments()"/>.
/// </summary>
/// <param name="Name">The name of the adjust value, for example <c>adj</c> or <c>adj2</c>.</param>
/// <param name="DefaultValue">The value the preset defines.</param>
/// <param name="Value">
/// The value in effect: the declared value when there is one, kept as declared even outside the limits (FR-SHP-084), else the default.
/// </param>
/// <param name="Minimum">
/// The lower limit of the handle bound to the adjust value (<c>minX</c>, <c>minY</c>, <c>minR</c> or <c>minAng</c>), evaluated and
/// rounded to the nearest integer; <see langword="null"/> when no handle limits it, or when the limit depends on the shape size and
/// no size was given.
/// </param>
/// <param name="Maximum">The upper limit of the bound handle, as <paramref name="Minimum"/>.</param>
/// <param name="Unit">How the value is read.</param>
/// <param name="Role">What the value does to the shape, from the team-authored table of FR-SHP-086.</param>
/// <param name="HandleIndex">The position in <c>ahLst</c> of the first handle bound to the adjust value, or <see langword="null"/>.</param>
/// <remarks>
/// The limits are those the handle offers in an editor; evaluation does not apply them. A value outside them is limited only where
/// the preset's own <c>pin</c> guides limit it (FR-SHP-084).
/// Describes one guide of <c>a:avLst</c> of a preset of <c>a:prstGeom</c> (ECMA-376 Part 1, section 20.1.9); the description is not stored.
/// </remarks>
public sealed record AdjustmentInfo(string Name, long DefaultValue, long Value, long? Minimum, long? Maximum, AdjustmentUnit Unit, AdjustmentRole Role, int? HandleIndex);

/// <summary>How the value of an adjust value is read (spec 09 section 3.5).</summary>
/// <remarks>
/// The unit of a preset adjust value is derived from its definition: <see cref="Angle"/> when a polar handle binds it as its angle
/// or the preset uses it (or a guide that only pins or copies it) as an angle; else the side of the shape it first scales, in
/// thousandths of a percent (100,000 is the whole side); else <see cref="Ratio"/>.
/// The unit of the value of a guide of <c>a:avLst</c> (ECMA-376 Part 1, section 20.1.9).
/// </remarks>
public enum AdjustmentUnit
{
    /// <summary>A fraction of the shorter side, in thousandths of a percent: 100,000 is the whole side.</summary>
    ShortSideRatio,

    /// <summary>A fraction of the width, in thousandths of a percent.</summary>
    WidthRatio,

    /// <summary>A fraction of the height, in thousandths of a percent.</summary>
    HeightRatio,

    /// <summary>An angle in 60,000ths of a degree, clockwise from the positive x axis.</summary>
    Angle,

    /// <summary>Another ratio in thousandths of a percent, or a number the definition uses in some other way.</summary>
    Ratio,

    /// <summary>A coordinate in shape-local EMU.</summary>
    Coordinate,
}

/// <summary>Derives the <see cref="AdjustmentUnit"/> of each adjust value of a preset shape from its definition, once per preset.</summary>
internal static class AdjustmentUnits
{
    private static readonly AdjustmentUnit[]?[] s_presets = new AdjustmentUnit[]?[PresetShapeTokens.Count];

    /// <summary>Gets the units of the adjust values of a preset, in <c>avLst</c> order.</summary>
    /// <param name="preset">The preset; <see cref="PresetShape.Unknown"/> is <c>rect</c>, which has none.</param>
    /// <returns>The units, computed on first use and shared; do not modify.</returns>
    internal static AdjustmentUnit[] ForPreset(PresetShape preset)
    {
        int index = (uint)preset < PresetShapeTokens.Count ? (int)preset : (int)PresetShape.Rectangle;
        AdjustmentUnit[]? units = Volatile.Read(ref s_presets[index]);
        if (units is null)
        {
            var program = GuideProgram.ForPreset((PresetShape)index);
            var body = GeometryBody.ForPreset((PresetShape)index);
            units = new AdjustmentUnit[program.AdjustCount];
            for (int i = 0; i < units.Length; i++)
            {
                units[i] = Infer(program, body, i);
            }

            units = Interlocked.CompareExchange(ref s_presets[index], units, null) ?? units;
        }

        return units;
    }

    /// <summary>Derives the unit of one adjust value (see <see cref="AdjustmentUnit"/>).</summary>
    /// <param name="program">The compiled definition.</param>
    /// <param name="body">The compiled handles and paths of the definition.</param>
    /// <param name="adjust">The position of the adjust value in <c>avLst</c>.</param>
    /// <returns>The unit.</returns>
    internal static AdjustmentUnit Infer(GuideProgram program, GeometryBody body, int adjust)
    {
        foreach (CompiledHandle handle in body.Handles)
        {
            if (handle.Polar && handle.Reference2 == adjust)
            {
                return AdjustmentUnit.Angle;
            }
        }

        // The adjust value and the guides that only pin, copy or bound it.
        bool[] aliases = new bool[program.SlotCount];
        aliases[GuideProgram.AdjustSlot(adjust)] = true;
        for (int g = program.AdjustCount; g < program.FormulaCount; g++)
        {
            if (program.GetOperator(g) is not GuideOperator op)
            {
                continue;
            }

            ReadOnlySpan<GuideOperand> operands = program.GetOperands(g);
            bool x = IsAlias(operands[0], aliases);
            bool y = IsAlias(operands[1], aliases);
            bool z = IsAlias(operands[2], aliases);
            switch (op)
            {
                case GuideOperator.Pin when y:
                case GuideOperator.Value or GuideOperator.Absolute when x:
                case GuideOperator.Minimum or GuideOperator.Maximum when x || y:
                    aliases[BuiltInGuides.Count + g] = true;
                    break;

                case GuideOperator.MultiplyDivide when x != y:
                    if (UnitOfSide(x ? operands[1] : operands[0]) is AdjustmentUnit unit)
                    {
                        return unit;
                    }

                    break;

                case GuideOperator.Sine or GuideOperator.Cosine or GuideOperator.Tangent when y:
                    return AdjustmentUnit.Angle;

                case GuideOperator.AddSubtract when (x || y || z) && (IsAngle(operands[0]) || IsAngle(operands[1]) || IsAngle(operands[2])):
                    return AdjustmentUnit.Angle;

                default:
                    break;
            }
        }

        foreach (CompiledPath path in body.Paths)
        {
            int next = 0;
            foreach (PathCommandKind command in path.Commands)
            {
                if (command == PathCommandKind.ArcTo && (IsAlias(path.Operands[next + 2], aliases) || IsAlias(path.Operands[next + 3], aliases)))
                {
                    return AdjustmentUnit.Angle;
                }

                next += CompiledPath.OperandCountOf(command);
            }
        }

        return AdjustmentUnit.Ratio;
    }

    private static bool IsAlias(GuideOperand operand, bool[] aliases)
    {
        return operand.Slot >= 0 && aliases[operand.Slot];
    }

    private static bool IsAngle(GuideOperand operand)
    {
        return operand.Slot is >= BuiltInGuides.FirstAngle and < BuiltInGuides.Count;
    }

    // The side a built-in guide measures: ss and ssd*, w, r and wd*, h, b and hd*.
    private static AdjustmentUnit? UnitOfSide(GuideOperand operand)
    {
        return operand.Slot switch
        {
            BuiltInGuides.ShortSide or (>= 26 and <= 31) => AdjustmentUnit.ShortSideRatio,
            BuiltInGuides.Width or BuiltInGuides.Right or (>= 10 and <= 18) => AdjustmentUnit.WidthRatio,
            BuiltInGuides.Height or BuiltInGuides.Bottom or (>= 19 and <= 25) => AdjustmentUnit.HeightRatio,
            _ => null,
        };
    }
}
