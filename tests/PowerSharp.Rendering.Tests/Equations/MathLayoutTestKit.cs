// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// A math font whose glyphs and constants a test chooses, for layouts that can be computed by hand. The outlines are those of
/// <see cref="MathRunLayoutTests.TestFont"/>: at 10 pt glyph g (1 to 12) is <c>3 + 0.2 g</c> wide, <c>4 + 0.3 g</c> high and <c>0.1 g</c> deep.
/// Italic a is glyph 4 (3.8 wide, 5.2 high, 0.4 deep), italic b glyph 8 (4.6, 6.4, 0.8) and the plus sign glyph 7 (4.4, 6.1, 0.7).
/// Constants that a test does not set are 0; the font sizes of scripts are 80 and 60 percent.
/// </summary>
internal sealed class MathLayoutTestKit
{
    public const float Size = 10;
    public const float Tolerance = 0.002f;
    public const int A = 4;
    public const int B = 8;
    public const int Plus = 7;

    /// <summary>A thin, a medium and a thick space at 10 pt: 3, 4 and 5 mu of an 18th of an em.</summary>
    public const float Thin = 30f / 18;
    public const float Medium = 40f / 18;
    public const float Thick = 50f / 18;

    private readonly Dictionary<int, ushort> _map = new() { [0x1D44E] = A, [0x1D44F] = B, ['+'] = Plus };

    /// <summary>Gets the constants in thousandths of an em.</summary>
    public Dictionary<MathConstant, int> Constants { get; init; } = [];

    /// <summary>Gets the italic corrections of glyphs.</summary>
    public Dictionary<int, int> Italics { get; init; } = [];

    /// <summary>Gets the top accent attachment points of glyphs.</summary>
    public Dictionary<int, int> Accents { get; init; } = [];

    /// <summary>Gets the kerning at the corners of glyphs: the heights, and one value more than heights.</summary>
    public Dictionary<int, Dictionary<MathKernCorner, (int[] Heights, int[] Values)>> Kerns { get; init; } = [];

    /// <summary>Gets the glyphs that a glyph grows to vertically.</summary>
    public Dictionary<int, (int Glyph, int Advance)[]> Vertical { get; init; } = [];

    /// <summary>Gets the glyphs that a glyph grows to horizontally.</summary>
    public Dictionary<int, (int Glyph, int Advance)[]> Horizontal { get; init; } = [];

    /// <summary>Gets the parts that a glyph is built from, in both directions.</summary>
    public Dictionary<int, (int Glyph, int Start, int End, int Advance, bool Extends)[]> Assemblies { get; init; } = [];

    public MathLayoutCalibration Calibration { get; init; } = MathLayoutCalibration.PowerPoint;

    /// <summary>Gets the glyphs of characters besides a, b and the plus sign.</summary>
    public Dictionary<int, ushort> Characters { get; init; } = [];

    public MathLayoutContext NewContext(bool isDisplay = true)
    {
        FontFace face = NewFace();
        return new MathLayoutContext(new MathFontSelection(MathFontSource.RunFont, MathFontData.Create(face), face), Size, isDisplay, Calibration);
    }

    /// <summary>Builds the font.</summary>
    public FontFace NewFace()
    {
        foreach ((int character, ushort glyph) in Characters)
        {
            _map[character] = glyph;
        }

        return MathRunLayoutTests.TestFont.Load(1000, Table(), _map);
    }

    /// <summary>Lays out nodes as a zone at 10 pt.</summary>
    public MathLayoutBox Layout(bool isDisplay, params MathNode[] nodes)
    {
        MathZone zone = Zone(nodes);
        MathLayoutBox box = MathRow.Create(NewContext(isDisplay), zone.Nodes, isDisplay ? MathStyleLevel.Display : MathStyleLevel.Text).ToBox();
        zone.Clear();   // The nodes can be laid out again.
        return box;
    }

    public static MathZone Zone(params MathNode[] nodes)
    {
        var zone = new MathZone();
        foreach (MathNode node in nodes)
        {
            zone.Add(node);
        }

        return zone;
    }

    public static MathRun Run(string text)
    {
        return new MathRun(text);
    }

    /// <summary>Fills an argument and returns the structure.</summary>
    public static T With<T>(T node, params (Func<T, MathArgument> Argument, MathNode Content)[] arguments)
        where T : MathNode
    {
        foreach ((Func<T, MathArgument> argument, MathNode content) in arguments)
        {
            argument(node).Add(content);
        }

        return node;
    }

    public static MathFraction Fraction(MathNode numerator, MathNode denominator, MathFractionKind? kind = null)
    {
        return With(new MathFraction { Kind = kind }, (static f => f.Numerator, numerator), (static f => f.Denominator, denominator));
    }

    /// <summary>Lists what a layout draws: glyphs, rules (glyph -1) and shapes (glyph -2), with the place of each from the origin of the box.</summary>
    public static List<Drawn> Flatten(MathLayoutBox box)
    {
        var drawn = new List<Drawn>();
        Collect(box, 0, 0, drawn);
        return drawn;
    }

    public static Drawn Glyph(MathLayoutBox box, int glyph, int index = 0)
    {
        return Flatten(box).Where(item => item.Glyph == glyph).ElementAt(index);
    }

    public static Drawn Rule(MathLayoutBox box, int index = 0)
    {
        return Glyph(box, -1, index);
    }

    public static void AssertAt(float x, float y, Drawn drawn, string message = "")
    {
        Assert.AreEqual(x, drawn.X, Tolerance, message + " x");
        Assert.AreEqual(y, drawn.Y, Tolerance, message + " y");
    }

    /// <summary>Checks a rule: its left and top edge, its width and its height.</summary>
    public static void AssertRule(float left, float top, float width, float height, Drawn rule)
    {
        Assert.AreEqual(left, rule.X, Tolerance, "left");
        Assert.AreEqual(top, rule.Y - rule.Height, Tolerance, "top");
        Assert.AreEqual(width, rule.Width, Tolerance, "width");
        Assert.AreEqual(height, rule.Height, Tolerance, "height");
    }

    public static void AssertExtent(float width, float ascent, float descent, MathLayoutBox box)
    {
        Assert.AreEqual(width, box.FullWidth, Tolerance, "width");
        Assert.AreEqual(ascent, box.Ascent, Tolerance, "ascent");
        Assert.AreEqual(descent, box.Descent, Tolerance, "descent");
    }

    private static void Collect(MathLayoutBox box, float x, float y, List<Drawn> drawn)
    {
        switch (box.Content)
        {
            case MathGlyphContent content:
                drawn.AddRange(content.Glyphs.Select(glyph => new Drawn(glyph.GlyphId, x + glyph.X, y + glyph.Y, glyph.FontSize, box.Width, box.Height)));
                break;
            case MathRuleContent:
                drawn.Add(new Drawn(-1, x, y + box.Descent, 0, box.Width, box.Height));
                break;
            case MathShapeContent:
                drawn.Add(new Drawn(-2, x, y, 0, box.Width, box.Height));
                break;
        }

        foreach (MathPositionedBox child in box.Children)
        {
            Collect(child.Box, x + child.X, y + child.Y, drawn);
        }
    }

    // OpenType MATH: the header, MathConstants, MathGlyphInfo and MathVariants, written in the order of their offsets.
    private byte[] Table()
    {
        var w = new Writer();
        w.U16(1, 0);
        int constants = w.Offset16();
        int info = w.Offset16();
        int variants = w.Offset16();

        w.Here16(constants, 0);
        w.U16(Get(MathConstant.ScriptPercentScaleDown, 80), Get(MathConstant.ScriptScriptPercentScaleDown, 60));
        w.U16(Get(MathConstant.DelimitedSubFormulaMinHeight), Get(MathConstant.DisplayOperatorMinHeight));
        for (MathConstant constant = MathConstant.MathLeading; constant <= MathConstant.RadicalKernAfterDegree; constant++)
        {
            w.U16(Get(constant), 0);
        }

        w.U16(Get(MathConstant.RadicalDegreeBottomRaisePercent));

        w.Here16(info, 0);
        int infoStart = w.Position;
        int italics = w.Offset16();
        int accents = w.Offset16();
        w.U16(0);
        int kerns = w.Offset16();
        Values(italics, Italics);
        Values(accents, Accents);
        w.Here16(kerns, infoStart);
        int kernStart = w.Position;
        int kernCoverage = w.Offset16();
        int[] kerned = [.. Kerns.Keys.Order()];
        w.U16(kerned.Length);
        var fields = new List<(int Field, (int[] Heights, int[] Values) Kern)>();
        foreach (int glyph in kerned)
        {
            foreach (MathKernCorner corner in (MathKernCorner[])[MathKernCorner.TopRight, MathKernCorner.TopLeft, MathKernCorner.BottomRight, MathKernCorner.BottomLeft])
            {
                int field = w.Offset16();
                if (Kerns[glyph].TryGetValue(corner, out (int[] Heights, int[] Values) kern))
                {
                    fields.Add((field, kern));
                }
            }
        }

        foreach ((int field, (int[] heights, int[] values)) in fields)
        {
            w.Here16(field, kernStart);
            w.U16(heights.Length);
            foreach (int value in heights.Concat(values))
            {
                w.U16(value, 0);
            }
        }

        w.Here16(kernCoverage, kernStart);
        w.Coverage(kerned);

        w.Here16(variants, 0);
        int variantsStart = w.Position;
        w.U16(20);
        int verticalCoverage = w.Offset16();
        int horizontalCoverage = w.Offset16();
        int[] vertical = [.. Vertical.Keys.Order()];
        int[] horizontal = [.. Horizontal.Keys.Order()];
        w.U16(vertical.Length, horizontal.Length);
        int[] constructions = [.. vertical.Concat(horizontal).Select(_ => w.Offset16())];
        for (int i = 0; i < constructions.Length; i++)
        {
            int glyph = i < vertical.Length ? vertical[i] : horizontal[i - vertical.Length];
            (int Glyph, int Advance)[] forms = i < vertical.Length ? Vertical[glyph] : Horizontal[glyph];
            w.Here16(constructions[i], variantsStart);
            int start = w.Position;
            int assembly = w.Offset16();
            w.U16(forms.Length);
            foreach ((int form, int advance) in forms)
            {
                w.U16(form, advance);
            }

            if (Assemblies.TryGetValue(glyph, out (int Glyph, int Start, int End, int Advance, bool Extends)[]? parts))
            {
                w.Here16(assembly, start);
                w.U16(0, 0, parts.Length);
                foreach ((int part, int from, int to, int advance, bool extends) in parts)
                {
                    w.U16(part, from, to, advance, extends ? 1 : 0);
                }
            }
        }

        w.Here16(verticalCoverage, variantsStart);
        w.Coverage(vertical);
        w.Here16(horizontalCoverage, variantsStart);
        w.Coverage(horizontal);
        return w.ToArray();

        int Get(MathConstant constant, int fallback = 0)
        {
            return Constants.GetValueOrDefault(constant, fallback);
        }

        void Values(int field, Dictionary<int, int> values)
        {
            w.Here16(field, infoStart);
            int start = w.Position;
            int coverage = w.Offset16();
            int[] glyphs = [.. values.Keys.Order()];
            w.U16(glyphs.Length);
            foreach (int glyph in glyphs)
            {
                w.U16(values[glyph], 0);
            }

            w.Here16(coverage, start);
            w.Coverage(glyphs);
        }
    }

    /// <summary>A drawn thing: its glyph, its origin (the bottom left corner of a rule), its font size and the size of its box.</summary>
    internal readonly record struct Drawn(int Glyph, float X, float Y, float FontSize, float Width, float Height);

    private sealed class Writer
    {
        private readonly List<byte> _bytes = [];

        public int Position => _bytes.Count;

        public void U16(params int[] values)
        {
            foreach (int value in values)
            {
                _bytes.Add((byte)(value >> 8));
                _bytes.Add((byte)value);
            }
        }

        public int Offset16()
        {
            U16(0);
            return Position - 2;
        }

        public void Here16(int field, int parent)
        {
            int offset = Position - parent;
            _bytes[field] = (byte)(offset >> 8);
            _bytes[field + 1] = (byte)offset;
        }

        public void Coverage(int[] glyphs)
        {
            U16(1, glyphs.Length);
            U16(glyphs);
        }

        public byte[] ToArray()
        {
            return [.. _bytes];
        }
    }
}
