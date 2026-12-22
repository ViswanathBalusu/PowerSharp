// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Equations;
using PowerSharp.Graphics.Paths;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>Lays out boxes, phantoms and border boxes (chapter 19 section 6.6.5, FR-MTH-192; T19.16.03).</summary>
internal static class BoxLayout
{
    /// <summary>The space between a border and the content, in mu.</summary>
    public const int BorderPaddingMu = 3;

    /// <summary>
    /// Lays out a box, which draws nothing itself. It is spaced like the single atom in it, and as an operator emulator like the operator in it; other
    /// content makes it an ordinary atom.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="box">The box.</param>
    /// <param name="style">The style it stands in.</param>
    /// <returns>The content as an atom.</returns>
    public static MathAtomLayout Layout(MathLayoutContext context, MathBox box, MathStyleLevel style)
    {
        var row = MathRow.Create(context, box.Base.Nodes, context.StyleOf(box.Base, style, MathStyleRole.Same));
        if (row.Atoms.Count == 1)
        {
            return IsLoneOperator(box, out MathAtomClass lone) ? MathAtomLayout.Of(row.ToBox(), lone) : row.ToAtom();
        }

        MathAtomClass emulated = MathAtomClass.Ord;
        if (box.EffectiveOperatorEmulator)
        {
            emulated = MathAtomClass.Op;
            foreach (MathRowAtom atom in row.Atoms)
            {
                if (atom.Left is MathAtomClass.Bin or MathAtomClass.Rel or MathAtomClass.Op)
                {
                    emulated = atom.Left;
                    break;
                }
            }
        }

        return MathAtomLayout.Of(row.ToBox(), emulated);
    }

    /// <summary>Lays out a phantom: its content, drawn or not, with the metrics that the file sets to zero.</summary>
    /// <param name="context">The context.</param>
    /// <param name="phantom">The phantom.</param>
    /// <param name="style">The style it stands in.</param>
    /// <returns>The box.</returns>
    public static MathLayoutBox Layout(MathLayoutContext context, MathPhantom phantom, MathStyleLevel style)
    {
        MathLayoutBox content = context.Argument(phantom.Base, style, MathStyleRole.Same);
        float width = phantom.EffectiveZeroWidth ? 0 : content.FullWidth;
        float ascent = phantom.EffectiveZeroAscent ? 0 : content.Ascent;
        float descent = phantom.EffectiveZeroDescent ? 0 : content.Descent;
        return new MathLayoutBox(width, ascent, descent, 0, phantom.EffectiveShow ? [new MathPositionedBox(0, 0, content)] : null);
    }

    /// <summary>Lays out a border box: a rule on each side that is not hidden, with padding on that side, and strikes through the box.</summary>
    /// <param name="context">The context.</param>
    /// <param name="border">The border box.</param>
    /// <param name="style">The style it stands in.</param>
    /// <returns>The box.</returns>
    public static MathLayoutBox Layout(MathLayoutContext context, MathBorderBox border, MathStyleLevel style)
    {
        MathLayoutBox content = context.Argument(border.Base, style, MathStyleRole.Same);
        float size = context.SizeOf(border, style);
        RunProperties? format = MathLayoutContext.FormatOf(border);
        float thickness = context.Get(MathConstant.OverbarRuleThickness, size);
        float margin = thickness + (BorderPaddingMu * size / AtomSpacing.MuPerEm);
        float left = border.EffectiveHideLeft ? 0 : margin;
        float right = border.EffectiveHideRight ? 0 : margin;
        float ascent = content.Ascent + (border.EffectiveHideTop ? 0 : margin);
        float descent = content.Descent + (border.EffectiveHideBottom ? 0 : margin);
        float width = left + content.FullWidth + right;
        float height = ascent + descent;
        var builder = new MathBoxBuilder();
        builder.Add(content, left);
        if (!(thickness > 0 && width > 0 && height > 0))
        {
            return builder.Build(width);
        }

        var across = MathLayoutBox.Rule(width, thickness, format);
        var upright = MathLayoutBox.Rule(thickness, height, format);
        AddIf(!border.EffectiveHideTop, across, 0, thickness - ascent);
        AddIf(!border.EffectiveHideBottom, across, 0, descent);
        AddIf(!border.EffectiveHideLeft, upright, 0, descent);
        AddIf(!border.EffectiveHideRight, upright, width - thickness, descent);
        AddIf(border.EffectiveStrikeHorizontal, across, 0, ((descent - ascent) / 2) + (thickness / 2));
        AddIf(border.EffectiveStrikeVertical, upright, (width - thickness) / 2, descent);
        if (border.EffectiveStrikeBottomLeftToTopRight)
        {
            builder.Add(Strike(width, ascent, descent, thickness, goesUp: true, format), 0);
        }

        if (border.EffectiveStrikeTopLeftToBottomRight)
        {
            builder.Add(Strike(width, ascent, descent, thickness, goesUp: false, format), 0);
        }

        return builder.Build(width, ascent, descent);

        void AddIf(bool isDrawn, MathLayoutBox rule, float x, float y)
        {
            if (isDrawn)
            {
                builder.Add(rule, x, y);
            }
        }
    }

    // A lone operator in a box has no neighbor in the row, which makes a binary operator ordinary there; outside the box it is what it was.
    private static bool IsLoneOperator(MathBox box, out MathAtomClass atomClass)
    {
        atomClass = box.Base.Nodes.Count == 1 ? AtomSpacing.GetNodeClass(box.Base.Nodes[0]) : MathAtomClass.Ord;
        return atomClass == MathAtomClass.Bin;
    }

    // A diagonal from corner to corner, cut off at the corners so that it stays in the box.
    private static MathLayoutBox Strike(float width, float ascent, float descent, float thickness, bool goesUp, RunProperties? format)
    {
        float height = ascent + descent;
        float diagonal = MathF.Sqrt((width * width) + (height * height));
        float dx = Math.Min(width, thickness * diagonal / (2 * height));
        float dy = Math.Min(height, thickness * diagonal / (2 * width));
        float top = -ascent;
        float bottom = descent;
        var path = new PathBuilder();
        Vector2[] corners = goesUp
            ? [new(0, bottom), new(0, bottom - dy), new(width - dx, top), new(width, top), new(width, top + dy), new(dx, bottom)]
            : [new(0, top), new(dx, top), new(width, bottom - dy), new(width, bottom), new(width - dx, bottom), new(0, top + dy)];
        path.MoveTo(corners[0]);
        for (int i = 1; i < corners.Length; i++)
        {
            path.LineTo(corners[i]);
        }

        path.Close();
        return MathLayoutBox.OfShape(new MathShape(path.ToPath(), width, ascent, descent), format);
    }
}
