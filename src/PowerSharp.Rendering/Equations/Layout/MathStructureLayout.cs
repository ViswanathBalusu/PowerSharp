// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Equations;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>Lays out a structure with the algorithm that chapter 19 section 6.6.4 names for it (FR-MTH-180).</summary>
internal static class MathStructureLayout
{
    /// <summary>Lays out a structure.</summary>
    /// <param name="context">The context.</param>
    /// <param name="node">The structure.</param>
    /// <param name="style">The style it stands in.</param>
    /// <param name="isFunctionName">Whether it is in a function name.</param>
    /// <returns>The structure as an atom.</returns>
    public static MathAtomLayout Layout(MathLayoutContext context, MathNode node, MathStyleLevel style, bool isFunctionName)
    {
        ArgumentNullException.ThrowIfNull(context);
        MathAtomClass table = context.Calibration.TablesAreInner ? MathAtomClass.Inner : MathAtomClass.Ord;
        return node switch
        {
            MathFraction fraction => MathAtomLayout.Of(FractionLayout.Layout(context, fraction, style), MathAtomClass.Inner),
            MathRadical radical => MathAtomLayout.Of(RadicalLayout.Layout(context, radical, style)),
            MathSubscript or MathSuperscript or MathSubSuperscript or MathPreSubSuperscript => ScriptLayout.Layout(context, node, style, isFunctionName),
            MathNary nary => NaryLayout.Layout(context, nary, style),
            MathLowerLimit lower => LimitLayout.Layout(context, lower, lower.Base, lower.Limit, isUpper: false, style, isFunctionName),
            MathUpperLimit upper => LimitLayout.Layout(context, upper, upper.Base, upper.Limit, isUpper: true, style, isFunctionName),
            MathFunction function => LayoutFunction(context, function, style),
            MathDelimiter delimiter => DelimiterLayout.Layout(context, delimiter, style),
            MathAccent accent => MathAtomLayout.Of(AccentLayout.Layout(context, accent, style)),
            MathBar bar => MathAtomLayout.Of(BarLayout.Layout(context, bar, style)),
            MathGroupCharacter group => MathAtomLayout.Of(GroupCharacterLayout.Layout(context, group, style), MathAtomClass.Op),
            MathMatrix matrix => MathAtomLayout.Of(MatrixLayout.Layout(context, matrix, style), table),
            MathEquationArray array => MathAtomLayout.Of(EquationArrayLayout.Layout(context, array, style), table),
            MathBox box => BoxLayout.Layout(context, box, style),
            MathPhantom phantom => MathAtomLayout.Of(BoxLayout.Layout(context, phantom, style)),
            MathBorderBox border => MathAtomLayout.Of(BoxLayout.Layout(context, border, style)),

            // Content that the model only keeps (PreservedMathNode) has no text to draw.
            _ => MathAtomLayout.Of(MathLayoutBox.Empty),
        };
    }

    // The name, a thin space unless the argument opens with a delimiter, and the argument.
    private static MathAtomLayout LayoutFunction(MathLayoutContext context, MathFunction function, MathStyleLevel style)
    {
        MathLayoutBox name = context.Argument(function.Name, style, MathStyleRole.Same, isFunctionName: true);
        MathAtomLayout body = context.Row(function.Base, style, MathStyleRole.Same);
        bool opens = body.Left == MathAtomClass.Open || (function.Base.Nodes.Count > 0 && function.Base.Nodes[0] is MathDelimiter);
        float gap = opens || body.Box.Width <= 0 ? 0 : AtomSpacing.GetSpacing(MathAtomClass.Op, MathAtomClass.Ord, style, context.SizeOf(function, style));
        var builder = new MathBoxBuilder();
        builder.Add(name, 0);
        float x = name.FullWidth + gap;
        builder.Add(body.Box, x);
        return new MathAtomLayout(builder.Build(x + body.Box.Width, body.Box.ItalicCorrection), MathAtomClass.Op, body.Box.Width > 0 ? context.GetEndClass(body.Right) : MathAtomClass.Op);
    }
}
