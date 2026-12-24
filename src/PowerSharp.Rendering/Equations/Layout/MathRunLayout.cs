// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>A glyph that a run layout placed.</summary>
/// <param name="Face">The face that the glyph belongs to: the math font, or the text font for characters the math font lacks and for normal text.</param>
/// <param name="GlyphId">The glyph ID in <paramref name="Face"/>.</param>
/// <param name="X">The distance of the glyph origin from the left end of the run, in points.</param>
/// <param name="Y">The distance of the glyph origin below the baseline, in points (negative above it).</param>
/// <param name="FontSize">The font size in points.</param>
/// <param name="Cluster">The UTF-16 index, in <see cref="MathRunLayoutResult.Text"/>, of the first character of the text the glyph comes from.</param>
internal readonly record struct MathPlacedGlyph(FontFace Face, ushort GlyphId, float X, float Y, float FontSize, int Cluster);

/// <summary>The result of <see cref="MathRunLayout"/>: the box of the run and the glyphs in it.</summary>
internal sealed class MathRunLayoutResult
{
    private readonly MathPlacedGlyph[] _glyphs;

    /// <summary>Initializes a result.</summary>
    /// <param name="box">The box of the run: its advance width, the ink extent above and below the baseline, and the italic correction of its last glyph; it has no children.</param>
    /// <param name="text">The text that was shaped.</param>
    /// <param name="glyphs">The glyphs in the order of the text; the array is copied.</param>
    public MathRunLayoutResult(MathLayoutBox box, string text, IReadOnlyList<MathPlacedGlyph> glyphs)
    {
        ArgumentNullException.ThrowIfNull(box);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(glyphs);
        Box = box;
        Text = text;
        _glyphs = new MathPlacedGlyph[glyphs.Count];
        for (int i = 0; i < _glyphs.Length; i++)
        {
            _glyphs[i] = glyphs[i];
        }
    }

    /// <summary>Gets the box of the run.</summary>
    public MathLayoutBox Box { get; }

    /// <summary>
    /// Gets the text that was shaped, which <see cref="MathPlacedGlyph.Cluster"/> indexes: the text of the run with its letters mapped to
    /// the alphanumeric forms of chapter 19 section 6.6.3, and with the base character in the place of an alphanumeric character that no
    /// available font has.
    /// </summary>
    public string Text { get; }

    /// <summary>Gets the glyphs in the order of the text.</summary>
    public IReadOnlyList<MathPlacedGlyph> Glyphs => _glyphs;
}

/// <summary>
/// The layout of a math run (chapter 19 section 6.6.3, FR-MTH-184; T19.13.02): its letters are mapped to the alphanumeric forms that its
/// <c>m:scr</c> and <c>m:sty</c> select (<see cref="MathAlphanumerics"/>), stored alphanumeric characters are kept as they are, and the
/// text is shaped with the math font by the shaper of chapter 12.
/// </summary>
/// <remarks>
/// <para>
/// A run in normal text (<c>m:nor</c>) is not mapped and is shaped with the run's own text font (chapter 19 section 6.6.3); a character
/// that the font of the run does not have comes from the other font. A character of an alphabet that neither font has is drawn as its
/// base character, which is the nearest thing a font without math alphanumerics can show. Ligatures are off: a formula is a row of
/// separate characters. Kerning and the other features of the font apply within a stretch of text from one font.
/// </para>
/// <para>
/// The box measures ink, as the layout of chapter 19 section 6.6 does: the ascent is the top of the highest glyph and the descent the
/// bottom of the lowest, and the italic correction is the one the <c>MATH</c> table gives the last glyph (0 for text in a font without
/// one, and for normal text). The layout is deterministic: nothing but the text, the properties, the fonts and the size is consulted.
/// </para>
/// </remarks>
internal static class MathRunLayout
{
    /// <summary>Lays out a run of the math model.</summary>
    /// <param name="run">The run; its text and <c>m:rPr</c> properties are used.</param>
    /// <param name="font">The math font chosen for the run (<see cref="MathFontSelector"/>).</param>
    /// <param name="fontSize">The font size in points at the style the run is in, above 0.</param>
    /// <param name="convention">The italic convention of letters without <c>m:sty</c>.</param>
    /// <param name="isFunctionName">Whether the run is in an <c>m:fName</c>, where a run of several letters is upright without <c>m:sty</c>.</param>
    /// <returns>The box and the glyphs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> or <paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSize"/> is not finite or not above 0.</exception>
    public static MathRunLayoutResult Layout(MathRun run, MathFontSelection font, float fontSize, MathItalicConvention convention = MathItalicConvention.TeX, bool isFunctionName = false)
    {
        ArgumentNullException.ThrowIfNull(run);
        MathRunProperties properties = run.DeclaredProperties;
        return Layout(GetNormalText(run.Text, run.NormalTextStyle), properties.Script, properties.Style, properties.EffectiveNormalText, font, fontSize, convention, isFunctionName);
    }

    /// <summary>Lays out the text of a run with the properties that decide its letter forms.</summary>
    /// <param name="text">The text of the run.</param>
    /// <param name="script">The declared alphabet (<c>m:scr</c>), or <see langword="null"/>.</param>
    /// <param name="style">The declared style (<c>m:sty</c>), or <see langword="null"/>.</param>
    /// <param name="isNormalText">Whether the run is normal text (<c>m:nor</c>).</param>
    /// <param name="font">The math font chosen for the run.</param>
    /// <param name="fontSize">The font size in points, above 0.</param>
    /// <param name="convention">The italic convention of letters without <c>m:sty</c>.</param>
    /// <param name="isFunctionName">Whether the run is in an <c>m:fName</c>.</param>
    /// <param name="scriptLevel">The script level: above 0, the glyphs of the math font are its script forms (OpenType <c>ssty</c>).</param>
    /// <returns>The box and the glyphs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSize"/> is not finite or not above 0.</exception>
    public static MathRunLayoutResult Layout(string text, MathScript? script, MathStyle? style, bool isNormalText, MathFontSelection font, float fontSize, MathItalicConvention convention = MathItalicConvention.TeX, bool isFunctionName = false, int scriptLevel = 0)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);
        if (!float.IsFinite(fontSize) || fontSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fontSize), fontSize, "The font size must be finite and above 0.");
        }

        string display = GetDisplayText(text, script, style, isNormalText, convention, isFunctionName);
        FontFace? mathFace = font.Math?.Face;
        FontFace? primary = isNormalText ? font.TextFace ?? mathFace : mathFace ?? font.TextFace;
        if (primary is null || display.Length == 0)
        {
            return new MathRunLayoutResult(MathLayoutBox.Empty, display, []);
        }

        FontFace? secondary = ReferenceEquals(primary, mathFace) ? font.TextFace : mathFace;
        if (ReferenceEquals(secondary, primary))
        {
            secondary = null;
        }

        // Split the characters into stretches of one face, choosing for each character the face that has it.
        var effective = new StringBuilder(display.Length);
        var stretches = new List<(FontFace Face, int Start, int Length)>();
        for (int i = 0; i < display.Length;)
        {
            int codePoint = ReadCodePoint(display, i, out int units);
            (FontFace face, int drawn) = Choose(codePoint, primary, secondary, font.Fallback);
            int start = effective.Length;
            effective.Append(new Rune(drawn));
            int length = effective.Length - start;
            if (stretches.Count > 0 && ReferenceEquals(stretches[^1].Face, face))
            {
                (FontFace last, int lastStart, int lastLength) = stretches[^1];
                stretches[^1] = (last, lastStart, lastLength + length);
            }
            else
            {
                stretches.Add((face, start, length));
            }

            i += units;
        }

        string shapedText = effective.ToString();
        return Shape(shapedText, stretches, font, fontSize, scriptLevel);
    }

    /// <summary>Gets the text that a run draws: its letters in the alphabets that its properties select, or the text itself for normal text.</summary>
    /// <param name="text">The text of the run.</param>
    /// <param name="script">The declared alphabet (<c>m:scr</c>), or <see langword="null"/>.</param>
    /// <param name="style">The declared style (<c>m:sty</c>), or <see langword="null"/>.</param>
    /// <param name="isNormalText">Whether the run is normal text (<c>m:nor</c>), which is not mapped.</param>
    /// <param name="convention">The italic convention of letters without <c>m:sty</c>.</param>
    /// <param name="isFunctionName">Whether the run is in an <c>m:fName</c>, where a run of several letters is upright when it declares no style.</param>
    /// <returns>The text; <paramref name="text"/> itself when nothing changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static string GetDisplayText(string text, MathScript? script, MathStyle? style, bool isNormalText, MathItalicConvention convention = MathItalicConvention.TeX, bool isFunctionName = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (isNormalText)
        {
            return text;
        }

        // The letters of a function name such as sin are upright; a single letter is a variable like any other.
        if (isFunctionName && (style is null or MathStyle.Unknown) && CountLetters(text) > 1)
        {
            style = MathStyle.Plain;
        }

        // The hyphen of a formula is a minus sign (MathML Core section 3.2.1.1; PowerPoint draws it so).
        return MathAlphanumerics.MapText(text, script, style, convention).Replace('-', Minus);
    }

    /// <summary>
    /// Returns the characters that show bold or italic normal text (<c>b</c> and <c>i</c> of <c>a:rPr</c> beside <c>m:nor</c>). The faces of an equation have no bold or italic of their own, but the font
    /// of an equation has these letters as characters, and a font without them draws the plain letter.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="style">The style of the normal text (<see cref="MathRun.NormalTextStyle"/>), or <see langword="null"/> for plain text and for math letters.</param>
    /// <returns>The characters to draw.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static string GetNormalText(string text, MathStyle? style)
    {
        ArgumentNullException.ThrowIfNull(text);
        return style is null ? text : MathAlphanumerics.MapText(text, MathScript.Roman, style);
    }

    private const char Minus = '\u2212';

    private static int CountLetters(string text)
    {
        int count = 0;
        foreach (char c in text)
        {
            if (char.IsLetter(c))
            {
                count++;
            }
        }

        return count;
    }

    private static int ReadCodePoint(string text, int index, out int units)
    {
        char c = text[index];
        if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            units = 2;
            return char.ConvertToUtf32(c, text[index + 1]);
        }

        // A lone surrogate cannot be a character of a face; it is drawn as the replacement character.
        units = 1;
        return char.IsSurrogate(c) ? 0xFFFD : c;
    }

    // The face and the character to draw for a character: the first face that has it, then the first that has its base character,
    // then the face that the fallback finds, and the .notdef of the first face when none has either. Invisible format characters (U+2061 and the like) stay with the first face.
    private static (FontFace Face, int CodePoint) Choose(int codePoint, FontFace primary, FontFace? secondary, Func<int, FontFace?>? fallback)
    {
        if (primary.TryGetGlyph(codePoint, out _))
        {
            return (primary, codePoint);
        }

        if (secondary is not null && secondary.TryGetGlyph(codePoint, out _))
        {
            return (secondary, codePoint);
        }

        if (codePoint == Minus)
        {
            return primary.TryGetGlyph('-', out _) || secondary is null ? (primary, '-') : (secondary, '-');
        }

        if (CharUnicodeInfo.GetUnicodeCategory(codePoint) == UnicodeCategory.Format)
        {
            return (primary, codePoint);
        }

        if (MathAlphanumerics.TryDecode(codePoint, out int baseCodePoint, out _))
        {
            if (primary.TryGetGlyph(baseCodePoint, out _))
            {
                return (primary, baseCodePoint);
            }

            if (secondary is not null && secondary.TryGetGlyph(baseCodePoint, out _))
            {
                return (secondary, baseCodePoint);
            }
        }

        return fallback?.Invoke(codePoint) is { } other && other.TryGetGlyph(codePoint, out _) ? (other, codePoint) : (primary, codePoint);
    }

    private static MathRunLayoutResult Shape(string text, List<(FontFace Face, int Start, int Length)> stretches, MathFontSelection font, float fontSize, int scriptLevel)
    {
        var options = new FeatureSettings { DisableLigatures = true };
        var glyphs = new List<MathPlacedGlyph>(text.Length);
        float penX = 0;
        float top = float.NegativeInfinity;
        float bottom = float.NegativeInfinity;
        FontFace? lastFace = null;
        ushort lastGlyph = 0;
        foreach ((FontFace face, int start, int length) in stretches)
        {
            var request = new ShapingRequest(face, fontSize, TextDirection.LeftToRight, ScriptTag.Unspecified, LanguageSystemTag.Default, false, options);
            ShapedText shaped = TextShaper.Shared.Shape(text, start, length, request);
            float scale = fontSize / face.UnitsPerEm;
            ReadOnlySpan<ushort> ids = shaped.GlyphIds;
            ReadOnlySpan<int> clusters = shaped.Clusters;
            ReadOnlySpan<GlyphPosition> positions = shaped.Positions;
            for (int i = 0; i < ids.Length; i++)
            {
                GlyphPosition position = positions[i];
                ushort glyph = ids[i];
                int advance = position.XAdvance;
                if (scriptLevel > 0 && ReferenceEquals(face, font.Math?.Face) && face.TryGetMathScriptGlyph(glyph, scriptLevel, out ushort script))
                {
                    advance += face.GetGlyphMetrics(script).Advance - face.GetGlyphMetrics(glyph).Advance;
                    glyph = script;
                }

                // The shaper's y axis points up and ours points down.
                glyphs.Add(new MathPlacedGlyph(face, glyph, penX + (position.XOffset * scale), -position.YOffset * scale, fontSize, clusters[i]));
                RectangleF bounds = face.GetGlyphMetrics(glyph).Bounds;
                if (bounds.Width > 0 || bounds.Height > 0)
                {
                    top = Math.Max(top, (bounds.Y + bounds.Height + position.YOffset) * scale);
                    bottom = Math.Max(bottom, -(bounds.Y + position.YOffset) * scale);
                }

                penX += advance * scale;
                lastFace = face;
                lastGlyph = glyph;
            }
        }

        float italicCorrection = 0;
        if (font.Math is { } math && ReferenceEquals(lastFace, math.Face))
        {
            italicCorrection = math.GetItalicsCorrection(lastGlyph, fontSize);
        }

        float ascent = float.IsNegativeInfinity(top) ? 0 : top;
        float descent = float.IsNegativeInfinity(bottom) ? 0 : bottom;
        return new MathRunLayoutResult(new MathLayoutBox(Math.Max(0, penX), ascent, descent, italicCorrection), text, glyphs);
    }
}
