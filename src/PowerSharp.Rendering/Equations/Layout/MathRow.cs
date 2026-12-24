// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>A laid-out part of a formula with the atom classes that decide the space on its two sides.</summary>
/// <param name="Box">The box.</param>
/// <param name="Left">The class towards what stands before it.</param>
/// <param name="Right">The class towards what follows. An n-ary operator with its body is an operator on the left and what its body ends with on the right.</param>
internal readonly record struct MathAtomLayout(MathLayoutBox Box, MathAtomClass Left, MathAtomClass Right)
{
    /// <summary>Makes an atom of one class.</summary>
    /// <param name="box">The box.</param>
    /// <param name="atomClass">The class.</param>
    /// <returns>The atom.</returns>
    public static MathAtomLayout Of(MathLayoutBox box, MathAtomClass atomClass = MathAtomClass.Ord)
    {
        return new MathAtomLayout(box, atomClass, atomClass);
    }
}

/// <summary>One atom of a <see cref="MathRow"/>.</summary>
internal sealed class MathRowAtom
{
    public required MathLayoutBox Box { get; init; }

    public required MathAtomClass Left { get; set; }

    public required MathAtomClass Right { get; set; }

    /// <summary>Gets the font size, which is the em of the space before the atom.</summary>
    public required float Size { get; init; }

    /// <summary>Gets the space that the atom asks for before it besides that of its class: a differential after an ordinary atom.</summary>
    public bool IsDifferential { get; init; }

    /// <summary>Gets the manual break before the atom.</summary>
    public MathBreak? Break { get; init; }

    /// <summary>Gets a value indicating whether an equation array aligns its rows before the atom (<c>m:aln</c>).</summary>
    public bool IsAligned { get; init; }

    /// <summary>Gets the number of alignment marks (<c>&amp;</c>) before the atom.</summary>
    public int Marks { get; set; }

    /// <summary>Gets the space before the atom, with the italic correction of the atom before it.</summary>
    public float Gap { get; set; }
}

/// <summary>
/// The content of a zone or an argument (chapter 19 section 6.6.2, FR-MTH-183): its atoms side by side on one baseline, with the space of their classes and,
/// after a slanted letter, its italic correction unless another slanted letter follows.
/// </summary>
internal sealed class MathRow
{
    private readonly List<MathRowAtom> _atoms = [];

    private MathRow()
    {
    }

    /// <summary>Gets the atoms.</summary>
    public IReadOnlyList<MathRowAtom> Atoms => _atoms;

    /// <summary>Gets the number of alignment marks after the last atom.</summary>
    public int TrailingMarks { get; private set; }

    /// <summary>Lays out nodes side by side. The nesting limit of the model bounds the recursion through their arguments.</summary>
    /// <param name="context">The context.</param>
    /// <param name="nodes">The nodes.</param>
    /// <param name="style">The style of the row.</param>
    /// <param name="isFunctionName">Whether the nodes are in a function name.</param>
    /// <param name="hasMarks">Whether <c>&amp;</c> is an alignment mark, as in the rows of an equation array.</param>
    /// <returns>The row.</returns>
    public static MathRow Create(MathLayoutContext context, IReadOnlyList<MathNode> nodes, MathStyleLevel style, bool isFunctionName = false, bool hasMarks = false)
    {
        var row = new MathRow();
        foreach (MathNode node in nodes)
        {
            if (node is MathRun run)
            {
                row.AddRun(context, run, style, isFunctionName, hasMarks);
                continue;
            }

            MathAtomLayout atom = MathStructureLayout.Layout(context, node, style, isFunctionName);
            var box = node as MathBox;
            row.Add(new MathRowAtom
            {
                Box = atom.Box,
                Left = atom.Left,
                Right = atom.Right,
                Size = context.SizeOf(node, style),
                IsDifferential = box?.EffectiveDifferential ?? false,
                Break = box?.Break,
                IsAligned = box?.EffectiveAlignmentPoint ?? false,
            });
        }

        row.Space(context, style);
        return row;
    }

    /// <summary>Puts the atoms into one box.</summary>
    /// <returns>The box.</returns>
    public MathLayoutBox ToBox()
    {
        return ToBox(0, _atoms.Count);
    }

    /// <summary>Puts a stretch of the atoms into one box, without the space before the first.</summary>
    /// <param name="start">The first atom.</param>
    /// <param name="end">The atom after the last.</param>
    /// <returns>The box.</returns>
    public MathLayoutBox ToBox(int start, int end)
    {
        if (end <= start)
        {
            return MathLayoutBox.Empty;
        }

        var builder = new MathBoxBuilder();
        float x = 0;
        for (int i = start; i < end; i++)
        {
            x += i > start ? _atoms[i].Gap : 0;
            builder.Add(_atoms[i].Box, x);
            x += _atoms[i].Box.Width;
        }

        return builder.Build(x, _atoms[end - 1].Box.ItalicCorrection);
    }

    /// <summary>Makes one atom of the row.</summary>
    /// <returns>The box with the classes of the first and the last atom; an empty row is ordinary.</returns>
    public MathAtomLayout ToAtom()
    {
        return _atoms.Count == 0
            ? MathAtomLayout.Of(MathLayoutBox.Empty)
            : new MathAtomLayout(ToBox(), _atoms[0].Left, _atoms[^1].Right);
    }

    private void Add(MathRowAtom atom)
    {
        atom.Marks = TrailingMarks;
        TrailingMarks = 0;
        _atoms.Add(atom);
    }

    private void AddRun(MathLayoutContext context, MathRun run, MathStyleLevel style, bool isFunctionName, bool hasMarks)
    {
        MathRunProperties properties = run.DeclaredProperties;
        string text = run.Text;
        bool marks = hasMarks && !properties.EffectiveLiteral && !properties.EffectiveNormalText;
        bool isFirst = true;
        int start = 0;
        while (start < text.Length)
        {
            int mark = marks ? text.IndexOf('&', start) : -1;
            int end = mark < 0 ? text.Length : mark;
            if (end > start)
            {
                AddText(context, run, text[start..end], style, isFunctionName, isFirst);
                isFirst = false;
            }

            if (mark < 0)
            {
                break;
            }

            TrailingMarks++;
            start = mark + 1;
        }
    }

    private void AddText(MathLayoutContext context, MathRun run, string text, MathStyleLevel style, bool isFunctionName, bool isFirst)
    {
        MathRunProperties properties = run.DeclaredProperties;
        float size = context.SizeOf(run, style);
        var tokens = new List<AtomToken>();
        AtomSpacing.Tokenize(text, properties.EffectiveNormalText, isFunctionName, _atoms.Count > 0 ? _atoms[^1].Right : null, tokens);

        // The scene joins the glyphs of one run, which it knows by this object, so that the one that all runs share is not taken.
        RunProperties? format = run.DrawingProperties;
        foreach (AtomToken token in tokens)
        {
            MathRunLayoutResult result = MathRunLayout.Layout(
                MathRunLayout.GetNormalText(text.Substring(token.Start, token.Length), run.NormalTextStyle),
                properties.Script,
                properties.Style,
                properties.EffectiveNormalText,
                context.Font,
                size,
                context.Calibration.ItalicConvention,
                isFunctionName,
                Math.Max(0, style.ScriptLevel));
            MathLayoutBox box = result.Box;
            Add(new MathRowAtom
            {
                Box = new MathLayoutBox(box.Width, box.Ascent, box.Descent, box.ItalicCorrection, content: new MathGlyphContent(result.Text, result.Glyphs, format)),
                Left = token.AtomClass,
                Right = token.AtomClass,
                Size = size,
                Break = isFirst ? properties.Break : null,
                IsAligned = isFirst && properties.EffectiveAlignmentPoint,
            });
            isFirst = false;
        }
    }

    private void Space(MathLayoutContext context, MathStyleLevel style)
    {
        for (int i = 0; i < _atoms.Count; i++)
        {
            MathRowAtom atom = _atoms[i];
            MathRowAtom? before = i > 0 ? _atoms[i - 1] : null;
            if (atom.Left == MathAtomClass.Bin)
            {
                if (before is null || before.Right is MathAtomClass.Bin or MathAtomClass.Op or MathAtomClass.Rel or MathAtomClass.Open or MathAtomClass.Punct)
                {
                    MakeOrdinary(atom);
                }
            }
            else if (before?.Right == MathAtomClass.Bin && atom.Left is MathAtomClass.Rel or MathAtomClass.Close or MathAtomClass.Punct)
            {
                MakeOrdinary(before!);
            }
        }

        for (int i = 1; i < _atoms.Count; i++)
        {
            MathRowAtom before = _atoms[i - 1];
            MathRowAtom atom = _atoms[i];
            float gap = AtomSpacing.GetSpacing(before.Right, atom.Left, style, atom.Size);
            if (atom.IsDifferential && before.Right == MathAtomClass.Ord)
            {
                gap = Math.Max(gap, AtomSpacing.ThinMu * atom.Size / AtomSpacing.MuPerEm);
            }

            atom.Gap = gap + (before.Box.ItalicCorrection != 0 && !(atom.Left == MathAtomClass.Ord && before.Box.Content is MathGlyphContent && StartsSlanted(context, atom.Box)) ? before.Box.ItalicCorrection : 0);
        }
    }

    private static void MakeOrdinary(MathRowAtom atom)
    {
        atom.Left = MathAtomClass.Ord;
        atom.Right = MathAtomClass.Ord;
    }

    // Only between two letters of runs: at the edge of a structure the correction stays.
    private static bool StartsSlanted(MathLayoutContext context, MathLayoutBox box)
    {
        return box.Content is MathGlyphContent && context.Math is { } math && MathGlyphEnds.First(box) is { } glyph && ReferenceEquals(glyph.Face, math.Face) && math.GetItalicsCorrection(glyph.GlyphId, glyph.FontSize) > 0;
    }
}

/// <summary>Finds the glyph at the left or right end of the baseline of a box, for italic corrections and math kerning.</summary>
internal static class MathGlyphEnds
{
    /// <summary>Gets the first glyph on the baseline.</summary>
    /// <param name="box">The box.</param>
    /// <returns>The glyph, or <see langword="null"/> when something else stands there.</returns>
    public static MathPlacedGlyph? First(MathLayoutBox box)
    {
        return Find(box, isFirst: true);
    }

    /// <summary>Gets the last glyph on the baseline.</summary>
    /// <param name="box">The box.</param>
    /// <returns>The glyph, or <see langword="null"/> when something else stands there.</returns>
    public static MathPlacedGlyph? Last(MathLayoutBox box)
    {
        return Find(box, isFirst: false);
    }

    private static MathPlacedGlyph? Find(MathLayoutBox box, bool isFirst)
    {
        MathLayoutBox current = box;
        while (true)
        {
            if (current.Content is not null)
            {
                return current.Content is MathGlyphContent { Glyphs.Count: > 0 } content ? content.Glyphs[isFirst ? 0 : ^1] : null;
            }

            if (current.Children.Count == 0)
            {
                return null;
            }

            MathPositionedBox child = current.Children[isFirst ? 0 : ^1];
            if (child.Y != 0)
            {
                return null;
            }

            current = child.Box;
        }
    }
}
