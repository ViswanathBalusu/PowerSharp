// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>What the layout of one equation shares: its fonts, the size of the text around it, and the kind of its zones (chapter 19 section 6.6).</summary>
internal sealed class MathLayoutContext
{
    private readonly DegradedMathGlyphSource? _degraded;

    /// <summary>Initializes a context.</summary>
    /// <param name="font">The fonts.</param>
    /// <param name="baseSize">The size of the text around the equation in points, which content without a size of its own takes.</param>
    /// <param name="isDisplay">Whether the equation is display math.</param>
    /// <param name="calibration">The layout to follow, or <see langword="null"/> for PowerPoint's.</param>
    /// <param name="notice">Reports the degraded layout, or <see langword="null"/>.</param>
    public MathLayoutContext(MathFontSelection font, float baseSize, bool isDisplay, MathLayoutCalibration? calibration = null, DegradedMathNotice? notice = null)
    {
        ArgumentNullException.ThrowIfNull(font);
        Font = font;
        BaseSize = baseSize;
        IsDisplay = isDisplay;
        Calibration = calibration ?? MathLayoutCalibration.PowerPoint;
        if (font.Math is not { HasConstants: true })
        {
            _degraded = font.IsDegraded ? DegradedMathGlyphSource.Create(font, notice) : new DegradedMathGlyphSource(font.Math!.Face);
        }
    }

    /// <summary>Gets the fonts.</summary>
    public MathFontSelection Font { get; }

    /// <summary>Gets the math font, or <see langword="null"/> in the degraded layout.</summary>
    public MathFontData? Math => Font.Math;

    /// <summary>Gets the synthesized shapes and constants of the degraded layout, or <see langword="null"/> when a math font supplies them.</summary>
    public DegradedMathGlyphSource? Degraded => _degraded;

    /// <summary>Gets the size of the text around the equation in points.</summary>
    public float BaseSize { get; }

    /// <summary>Gets a value indicating whether the equation is display math.</summary>
    public bool IsDisplay { get; }

    /// <summary>Gets the layout to follow.</summary>
    public MathLayoutCalibration Calibration { get; }

    /// <summary>Gets a constant in points (or the percentage itself).</summary>
    /// <param name="constant">The constant.</param>
    /// <param name="size">The font size.</param>
    /// <returns>The value.</returns>
    public float Get(MathConstant constant, float size)
    {
        return _degraded?.GetConstant(constant, size) ?? Math!.GetConstant(constant, size);
    }

    /// <summary>Gets the font size of a structure at a style: that of its control properties, else of its first run, else of the text around.</summary>
    /// <param name="node">The structure.</param>
    /// <param name="style">The style.</param>
    /// <returns>The size in points.</returns>
    public float SizeOf(MathNode node, MathStyleLevel style)
    {
        Length? declared = node.ControlPropertiesOrNull?.Size ?? (FirstRun(node)?.DeclaredDrawingProperties)?.Size;
        return SizeAt(declared, style);
    }

    /// <summary>Gets the font size of a run at a style.</summary>
    /// <param name="run">The run.</param>
    /// <param name="style">The style.</param>
    /// <returns>The size in points.</returns>
    public float SizeOf(MathRun run, MathStyleLevel style)
    {
        return SizeAt(run.DeclaredDrawingProperties?.Size, style);
    }

    /// <summary>Gets the formatting of the glyphs and rules of a structure: its control properties, else those of its first run (RR-MTH-003).</summary>
    /// <param name="node">The structure.</param>
    /// <returns>The declared formatting, or <see langword="null"/> for that of the text around the equation.</returns>
    public static RunProperties? FormatOf(MathNode node)
    {
        return node.ControlPropertiesOrNull ?? FirstRun(node)?.DrawingProperties;
    }

    /// <summary>Lays out an argument.</summary>
    /// <param name="argument">The argument.</param>
    /// <param name="structureStyle">The style of the structure.</param>
    /// <param name="role">The role of the argument.</param>
    /// <param name="isFunctionName">Whether the argument is in a function name.</param>
    /// <returns>The box; the empty box for an argument without content (RR-MTH-005).</returns>
    public MathLayoutBox Argument(MathArgument argument, MathStyleLevel structureStyle, MathStyleRole role, bool isFunctionName = false)
    {
        return Row(argument, structureStyle, role, isFunctionName).Box;
    }

    /// <summary>Lays out an argument and tells how its content is spaced.</summary>
    /// <param name="argument">The argument.</param>
    /// <param name="structureStyle">The style of the structure.</param>
    /// <param name="role">The role of the argument.</param>
    /// <param name="isFunctionName">Whether the argument is in a function name.</param>
    /// <returns>The content as one atom.</returns>
    public MathAtomLayout Row(MathArgument argument, MathStyleLevel structureStyle, MathStyleRole role, bool isFunctionName = false)
    {
        return MathRow.Create(this, argument.Nodes, StyleOf(argument, structureStyle, role), isFunctionName).ToAtom();
    }

    /// <summary>Gets the style of an argument.</summary>
    /// <param name="argument">The argument.</param>
    /// <param name="structureStyle">The style of the structure.</param>
    /// <param name="role">The role of the argument.</param>
    /// <returns>The style.</returns>
    public MathStyleLevel StyleOf(MathArgument argument, MathStyleLevel structureStyle, MathStyleRole role)
    {
        MathStyleLevel style = MathLayoutEngine.GetArgumentStyle(structureStyle, role, argument);
        return Calibration.ArgumentSizeEnlarges ? style : style.NotEnlarged();
    }

    /// <summary>Gets the class with which an n-ary operator or a function ends.</summary>
    /// <param name="last">The class of the last atom of its body.</param>
    /// <returns>Inner in PowerPoint, which leaves a thin space before a following letter; else <paramref name="last"/>.</returns>
    public MathAtomClass GetEndClass(MathAtomClass last)
    {
        return Calibration.NaryBodyFollowsSpacingTable ? last : MathAtomClass.Inner;
    }

    /// <summary>Gets the role of the cells of matrices and equation arrays.</summary>
    public MathStyleRole CellRole => Calibration.TableCellsKeepDisplayStyle ? MathStyleRole.Same : MathStyleRole.TableCell;

    /// <summary>Makes the box of a glyph.</summary>
    /// <param name="face">The face.</param>
    /// <param name="glyph">The glyph.</param>
    /// <param name="size">The font size.</param>
    /// <param name="text">The character it stands for.</param>
    /// <param name="format">The formatting.</param>
    /// <returns>The box, with the ink of the glyph as its extent. A glyph without advance is as wide as its ink and starts there.</returns>
    public MathLayoutBox GlyphBox(FontFace face, ushort glyph, float size, string text, RunProperties? format)
    {
        GlyphMetrics metrics = face.GetGlyphMetrics(glyph);
        float scale = size / face.UnitsPerEm;
        float width = metrics.Advance * scale;
        float x = 0;
        if (metrics.Advance <= 0)
        {
            width = metrics.Bounds.Width * scale;
            x = -metrics.Bounds.X * scale;
        }

        float italic = Math is { } math && ReferenceEquals(face, math.Face) ? math.GetItalicsCorrection(glyph, size) : 0;
        var content = new MathGlyphContent(text, [new MathPlacedGlyph(face, glyph, x, 0, size, 0)], format);
        return new MathLayoutBox(width, (metrics.Bounds.Y + metrics.Bounds.Height) * scale, -metrics.Bounds.Y * scale, italic, content: content);
    }

    /// <summary>Makes the box of a character in the math font, else in the text font.</summary>
    /// <param name="character">The character.</param>
    /// <param name="size">The font size.</param>
    /// <param name="format">The formatting.</param>
    /// <returns>The box.</returns>
    public MathLayoutBox CharacterBox(Rune character, float size, RunProperties? format)
    {
        string text = character.ToString();
        if (TryGetGlyph(character, out FontFace? face, out ushort glyph))
        {
            return GlyphBox(face!, glyph, size, text, format);
        }

        MathRunLayoutResult result = MathRunLayout.Layout(text, null, MathStyle.Plain, false, Font, size);
        return new MathLayoutBox(result.Box.Width, result.Box.Ascent, result.Box.Descent, 0, content: new MathGlyphContent(result.Text, result.Glyphs, format));
    }

    /// <summary>Finds the glyph of a character in the math font, else in the text font.</summary>
    /// <param name="character">The character.</param>
    /// <param name="face">The face that has it.</param>
    /// <param name="glyph">The glyph.</param>
    /// <returns><see langword="true"/> when a font has the character.</returns>
    public bool TryGetGlyph(Rune character, out FontFace? face, out ushort glyph)
    {
        face = Math?.Face;
        if (face is not null && face.TryGetGlyph(character.Value, out glyph))
        {
            return true;
        }

        face = Font.TextFace;
        glyph = 0;
        return face is not null && face.TryGetGlyph(character.Value, out glyph);
    }

    /// <summary>Gets the first character of a property such as the character of a delimiter.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The character, or <see langword="null"/> when there is none.</returns>
    public static Rune? FirstRune(string? text)
    {
        return string.IsNullOrEmpty(text) ? null : Rune.DecodeFromUtf16(text, out Rune rune, out _) == System.Buffers.OperationStatus.Done ? rune : Rune.ReplacementChar;
    }

    private float SizeAt(Length? declared, MathStyleLevel style)
    {
        float size = declared is { } own ? (float)own.ToPoints() : BaseSize;
        return style.GetFontSize(
            size > 0 ? size : BaseSize,
            Get(MathConstant.ScriptPercentScaleDown, size),
            Get(MathConstant.ScriptScriptPercentScaleDown, size));
    }

    // The first run in document order. The walk stops there, and an explicit stack keeps it off the call stack.
    private static MathRun? FirstRun(MathNode node)
    {
        var pending = new Stack<MathNode>();
        var arguments = new List<MathArgument>();
        pending.Push(node);
        while (pending.Count > 0)
        {
            MathNode current = pending.Pop();
            if (current is MathRun run)
            {
                return run;
            }

            arguments.Clear();
            current.CollectArguments(arguments);
            for (int i = arguments.Count - 1; i >= 0; i--)
            {
                IReadOnlyList<MathNode> nodes = arguments[i].Nodes;
                if (nodes.Count > 0)
                {
                    // Only the first node of an argument matters unless it is empty, so the rest waits below it.
                    for (int k = nodes.Count - 1; k >= 0; k--)
                    {
                        pending.Push(nodes[k]);
                    }
                }
            }
        }

        return null;
    }
}
