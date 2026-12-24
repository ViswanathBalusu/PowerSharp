// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// The shaping of math runs (T19.13.02, FR-MTH-184): the letters of a run are drawn in the alphabets that its properties select, stored
/// alphanumeric characters are drawn as stored, and the text is shaped with the math font. The fonts are built by the test (<see cref="TestFont"/>),
/// so that their glyph IDs, advances and ink are known numbers: glyph g (from 1) is <c>300 + 20 g</c> units wide, 500 for glyph 0, and its ink
/// reaches from <c>-10 g</c> to <c>400 + 30 g</c> units. The expectations are those numbers times the size over the units per em.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MathRunLayoutTests
{
    private const float Tolerance = 0.0001f;

    // The math font (1000 units per em, with the MATH table of MathTestFont: italics correction 40 for glyph 10, -5 for glyph 11).
    private static readonly Dictionary<int, ushort> s_mathMap = new()
    {
        ['a'] = 1,
        ['b'] = 2,
        ['1'] = 3,
        [0x1D44E] = 4,   // italic a
        [0x1D41A] = 5,   // bold a
        [0x210E] = 6,    // planck constant (italic h)
        ['c'] = 9,
        [0x1D44F] = 8,   // italic b
        ['x'] = 10,
        [0x1D465] = 11,  // italic x
    };

    // The text font (2000 units per em, no MATH table).
    private static readonly Dictionary<int, ushort> s_textMap = new()
    {
        ['a'] = 2,
        ['b'] = 3,
        ['+'] = 7,
        ['x'] = 12,
    };

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_LettersWithoutStyle_AreShapedAsMathItalic()
    {
        MathFontSelection font = MathSelection();

        MathRunLayoutResult result = MathRunLayout.Layout("ab", null, null, false, font, 10);

        // Italic a (glyph 4, 380 units) and italic b (glyph 8, 460 units): two surrogate pairs.
        Assert.AreEqual("\U0001D44E\U0001D44F", result.Text);
        Assert.HasCount(2, result.Glyphs);
        AssertGlyph(result.Glyphs[0], font.Math!.Face, 4, 0, 0);
        AssertGlyph(result.Glyphs[1], font.Math.Face, 8, 3.8f, 2);
        Assert.AreEqual(8.4f, result.Box.Width, Tolerance);
        Assert.AreEqual(6.4f, result.Box.Ascent, Tolerance);      // glyph 8: 400 + 240 units
        Assert.AreEqual(0.8f, result.Box.Descent, Tolerance);     // glyph 8: 80 units
        Assert.AreEqual(0f, result.Box.ItalicCorrection);
        Assert.IsEmpty(result.Box.Children);
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_PlainStyle_KeepsTheUprightLetters()
    {
        MathFontSelection font = MathSelection();

        MathRunLayoutResult result = MathRunLayout.Layout("ab1", null, MathStyle.Plain, false, font, 10);

        Assert.AreEqual("ab1", result.Text);
        Assert.AreEqual("1 2 3", Ids(result));
        Assert.AreEqual("0 1 2", Clusters(result));
        Assert.AreEqual((320 + 340 + 360) * 0.01f, result.Box.Width, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_StoredAlphanumerics_RenderAsStored()
    {
        MathFontSelection font = MathSelection();

        // A bold a stored in the text stays bold under every style: no style, plain, italic and a script.
        foreach (MathStyle? style in new MathStyle?[] { null, MathStyle.Plain, MathStyle.Italic, MathStyle.BoldItalic })
        {
            MathRunLayoutResult result = MathRunLayout.Layout("\U0001D41A", null, style, false, font, 10);
            Assert.AreEqual("\U0001D41A", result.Text, style.ToString());
            Assert.HasCount(1, result.Glyphs);
            Assert.AreEqual((ushort)5, result.Glyphs[0].GlyphId);
        }

        MathRunLayoutResult script = MathRunLayout.Layout("\U0001D41A\u210E", MathScript.Script, MathStyle.Bold, false, font, 10);
        Assert.AreEqual("\U0001D41A\u210E", script.Text);
        Assert.AreEqual("5 6", Ids(script));
        Assert.AreEqual("0 2", Clusters(script));
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_Style_SelectsTheAlphabetOfTheRun()
    {
        MathFontSelection font = MathSelection();

        MathRunLayoutResult bold = MathRunLayout.Layout("a", MathScript.Roman, MathStyle.Bold, false, font, 10);
        MathRunLayoutResult italic = MathRunLayout.Layout("a", MathScript.Roman, MathStyle.Italic, false, font, 10);

        Assert.AreEqual("\U0001D41A", bold.Text);
        Assert.AreEqual((ushort)5, bold.Glyphs[0].GlyphId);
        Assert.AreEqual("\U0001D44E", italic.Text);
        Assert.AreEqual((ushort)4, italic.Glyphs[0].GlyphId);

        // A character that the alphabet has no glyph for in either font is drawn as its base character: bold script a has no glyph, and a does.
        MathRunLayoutResult script = MathRunLayout.Layout("a", MathScript.Script, MathStyle.Bold, false, font, 10);
        Assert.AreEqual("a", script.Text);
        Assert.AreEqual((ushort)1, script.Glyphs[0].GlyphId);
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_ItalicCorrection_IsThatOfTheLastGlyphInTheMathTable()
    {
        MathFontSelection font = MathSelection();

        MathRunLayoutResult upright = MathRunLayout.Layout("x", null, MathStyle.Plain, false, font, 10);
        MathRunLayoutResult italic = MathRunLayout.Layout("x", null, null, false, font, 10);
        MathRunLayoutResult sequence = MathRunLayout.Layout("xa", null, MathStyle.Plain, false, font, 10);

        Assert.AreEqual(0.4f, upright.Box.ItalicCorrection, Tolerance);     // glyph 10: 40 units
        Assert.AreEqual(-0.05f, italic.Box.ItalicCorrection, Tolerance);    // glyph 11: -5 units
        Assert.AreEqual(0f, sequence.Box.ItalicCorrection, Tolerance);      // glyph 1 has none
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_NormalText_UsesTheTextFontWithoutMapping()
    {
        MathFontSelection font = MathSelection();

        MathRunLayoutResult result = MathRunLayout.Layout("ab", null, MathStyle.Bold, true, font, 10);

        // Not mapped (bold would give glyph 5), and from the text font: glyph 2 is 340 units and glyph 3 360 units of 2000 per em.
        Assert.AreEqual("ab", result.Text);
        Assert.AreEqual("2 3", Ids(result));
        Assert.AreSame(font.TextFace, result.Glyphs[0].Face);
        Assert.AreEqual(340 * 10f / 2000, result.Glyphs[1].X, Tolerance);
        Assert.AreEqual((340 + 360) * 10f / 2000, result.Box.Width, Tolerance);
        Assert.AreEqual(0f, result.Box.ItalicCorrection);
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_CharacterOfTheOtherFont_ComesFromThatFont()
    {
        MathFontSelection font = MathSelection();

        // The math font has no +, the text font has it (glyph 7: 440 units of 2000 per em).
        MathRunLayoutResult result = MathRunLayout.Layout("a+b", null, null, false, font, 10);

        Assert.AreEqual("\U0001D44E+\U0001D44F", result.Text);
        Assert.HasCount(3, result.Glyphs);
        Assert.AreSame(font.Math!.Face, result.Glyphs[0].Face);
        Assert.AreSame(font.TextFace, result.Glyphs[1].Face);
        Assert.AreSame(font.Math.Face, result.Glyphs[2].Face);
        AssertGlyph(result.Glyphs[0], font.Math.Face, 4, 0, 0);
        AssertGlyph(result.Glyphs[1], font.TextFace!, 7, 3.8f, 2);
        AssertGlyph(result.Glyphs[2], font.Math.Face, 8, 3.8f + 2.2f, 3);
        Assert.AreEqual(3.8f + 2.2f + 4.6f, result.Box.Width, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_AlphanumericThatNoFontHas_IsDrawnAsItsBaseCharacter()
    {
        MathFontSelection font = MathSelection();

        // Italic c (U+1D450) is in neither font; c is in the math font (glyph 9).
        MathRunLayoutResult result = MathRunLayout.Layout("c", null, null, false, font, 10);
        Assert.AreEqual("c", result.Text);
        Assert.AreEqual((ushort)9, result.Glyphs[0].GlyphId);
        Assert.AreSame(font.Math!.Face, result.Glyphs[0].Face);

        // A stored alphanumeric character that no font has falls back the same way: a stored italic c, then a character of neither font.
        MathRunLayoutResult stored = MathRunLayout.Layout("\U0001D450", null, null, false, font, 10);
        Assert.AreEqual("c", stored.Text);
        MathRunLayoutResult missing = MathRunLayout.Layout("\u00E9", null, null, false, font, 10);
        Assert.AreEqual("\u00E9", missing.Text);
        Assert.AreEqual((ushort)0, missing.Glyphs[0].GlyphId);
        Assert.AreEqual(5f, missing.Box.Width, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_DegradedFont_ShapesWithTheTextFont()
    {
        FontFace text = TestFont.Load(2000, null, s_textMap);
        var font = new MathFontSelection(MathFontSource.Degraded, null, text);

        MathRunLayoutResult result = MathRunLayout.Layout("ab+", null, null, false, font, 10);

        // The text font has no math italic: the letters are drawn upright; no MATH table, so no italic correction.
        Assert.AreEqual("ab+", result.Text);
        Assert.AreEqual("2 3 7", Ids(result));
        Assert.IsTrue(result.Glyphs.All(g => ReferenceEquals(g.Face, text)));
        Assert.AreEqual((340 + 360 + 440) * 10f / 2000, result.Box.Width, Tolerance);
        Assert.AreEqual(0f, result.Box.ItalicCorrection);

        MathRunLayoutResult x = MathRunLayout.Layout("x", null, MathStyle.Plain, false, font, 10);
        Assert.AreEqual(0f, x.Box.ItalicCorrection);
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_FunctionName_IsUprightWhenItHasSeveralLetters()
    {
        MathFontSelection font = MathSelection();

        // A run of several letters in m:fName is upright without m:sty (sin), a single letter is a variable (x), and m:sty still wins.
        Assert.AreEqual("ab", MathRunLayout.GetDisplayText("ab", null, null, false, MathItalicConvention.TeX, true));
        Assert.AreEqual("\U0001D44E\U0001D44F", MathRunLayout.GetDisplayText("ab", null, null, false, MathItalicConvention.TeX, false));
        Assert.AreEqual("\U0001D465", MathRunLayout.GetDisplayText("x", null, null, false, MathItalicConvention.TeX, true));
        Assert.AreEqual("\U0001D41A\U0001D41B", MathRunLayout.GetDisplayText("ab", null, MathStyle.Bold, false, MathItalicConvention.TeX, true));
        Assert.AreEqual("ab", MathRunLayout.GetDisplayText("ab", null, MathStyle.Unknown, false, MathItalicConvention.TeX, true));
        Assert.AreEqual("\U0001D41A", MathRunLayout.GetDisplayText("a", null, MathStyle.Bold, false));

        MathRunLayoutResult result = MathRunLayout.Layout("ab", null, null, false, font, 10, MathItalicConvention.TeX, isFunctionName: true);
        Assert.AreEqual("ab", result.Text);
        Assert.AreEqual("1 2", Ids(result));
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_MathRun_UsesItsTextAndProperties()
    {
        MathFontSelection font = MathSelection();
        var run = new MathRun("a");
        run.Properties.Style = MathStyle.Bold;

        MathRunLayoutResult bold = MathRunLayout.Layout(run, font, 10);
        Assert.AreEqual("\U0001D41A", bold.Text);

        var normal = new MathRun("ab");
        normal.Properties.NormalText = true;
        Assert.AreEqual("ab", MathRunLayout.Layout(normal, font, 10).Text);
        Assert.AreSame(font.TextFace, MathRunLayout.Layout(normal, font, 10).Glyphs[0].Face);

        Assert.AreEqual("\U0001D44E", MathRunLayout.Layout(new MathRun("a"), font, 10).Text);
        Assert.ThrowsExactly<ArgumentNullException>(() => MathRunLayout.Layout((MathRun)null!, font, 10));
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_SizeScalesWidthInkAndPositions()
    {
        MathFontSelection font = MathSelection();

        MathRunLayoutResult small = MathRunLayout.Layout("ab", null, null, false, font, 10);
        MathRunLayoutResult large = MathRunLayout.Layout("ab", null, null, false, font, 24);

        Assert.AreEqual(small.Box.Width * 2.4f, large.Box.Width, Tolerance);
        Assert.AreEqual(small.Box.Ascent * 2.4f, large.Box.Ascent, Tolerance);
        Assert.AreEqual(small.Box.Descent * 2.4f, large.Box.Descent, Tolerance);
        Assert.AreEqual(small.Glyphs[1].X * 2.4f, large.Glyphs[1].X, Tolerance);
        Assert.AreEqual(24f, large.Glyphs[1].FontSize);
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Layout_NoText_NoFont_Or_BadInput()
    {
        MathFontSelection font = MathSelection();

        MathRunLayoutResult empty = MathRunLayout.Layout(string.Empty, null, null, false, font, 10);
        Assert.AreEqual(0f, empty.Box.Width);
        Assert.AreEqual(0f, empty.Box.Height);
        Assert.IsEmpty(empty.Glyphs);

        var none = new MathFontSelection(MathFontSource.Degraded, null, null);
        MathRunLayoutResult noFont = MathRunLayout.Layout("ab", null, null, false, none, 10);
        Assert.IsEmpty(noFont.Glyphs);
        Assert.AreEqual(0f, noFont.Box.Width);
        Assert.AreEqual("\U0001D44E\U0001D44F", noFont.Text);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathRunLayout.Layout("a", null, null, false, font, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathRunLayout.Layout("a", null, null, false, font, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathRunLayout.Layout("a", null, null, false, font, float.NaN));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathRunLayout.Layout(null!, null, null, false, font, 10));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathRunLayout.Layout("a", null, null, false, null!, 10));
    }

    private static string Ids(MathRunLayoutResult result)
    {
        return string.Join(' ', result.Glyphs.Select(g => g.GlyphId));
    }

    private static string Clusters(MathRunLayoutResult result)
    {
        return string.Join(' ', result.Glyphs.Select(g => g.Cluster));
    }

    private static MathFontSelection MathSelection()
    {
        FontFace math = TestFont.Load(1000, MathTestFont.Table(), s_mathMap);
        FontFace text = TestFont.Load(2000, null, s_textMap);
        return new MathFontSelection(MathFontSource.RunFont, MathFontData.Create(math), text);
    }

    private static void AssertGlyph(MathPlacedGlyph glyph, FontFace face, ushort id, float x, int cluster)
    {
        Assert.AreSame(face, glyph.Face);
        Assert.AreEqual(id, glyph.GlyphId);
        Assert.AreEqual(x, glyph.X, Tolerance);
        Assert.AreEqual(0f, glyph.Y, Tolerance);
        Assert.AreEqual(10f, glyph.FontSize);
        Assert.AreEqual(cluster, glyph.Cluster);
    }

    /// <summary>
    /// A TrueType font with 100 glyphs: glyph 0 is 500 units wide with a box of ink, glyph g from 1 to 12 is <c>300 + 20 g</c> wide with ink from
    /// <c>-10 g</c> to <c>400 + 30 g</c>, the others are empty. The character map is a format 12 subtable of the characters given; an optional
    /// MATH table is added.
    /// </summary>
    internal static class TestFont
    {
        public static FontFace Load(int unitsPerEm, byte[]? math, Dictionary<int, ushort> map)
        {
            IReadOnlyList<FontFace> faces = FontFace.Load(Create(unitsPerEm, math, map), new FontLoadOptions());
            return Assert.ContainsSingle(faces);
        }

        private static byte[] Create(int unitsPerEm, byte[]? math, Dictionary<int, ushort> map)
        {
            const int GlyphCount = 100;
            const int InkGlyphs = 13;
            var glyf = new Writer();
            var loca = new Writer();
            var hmtx = new Writer();
            for (int g = 0; g < GlyphCount; g++)
            {
                loca.U32((uint)glyf.Position);
                int advance = g == 0 ? 500 : 300 + (20 * g);
                if (g < InkGlyphs)
                {
                    int yMin = g == 0 ? 0 : -10 * g;
                    int yMax = g == 0 ? 700 : 400 + (30 * g);
                    glyf.Bytes(Rectangle(20, yMin, advance - 20, yMax));
                    hmtx.U16(advance, 20);
                }
                else
                {
                    hmtx.U16(advance, 0);
                }
            }

            loca.U32((uint)glyf.Position);

            var tables = new List<(string Tag, byte[] Data)>
            {
                ("head", Head(unitsPerEm)),
                ("hhea", Hhea(unitsPerEm, GlyphCount)),
                ("hmtx", hmtx.ToArray()),
                ("maxp", Maxp(GlyphCount)),
                ("cmap", Cmap(map)),
                ("name", Name()),
                ("loca", loca.ToArray()),
                ("glyf", glyf.ToArray()),
            };
            if (math is not null)
            {
                tables.Add(("MATH", math));
            }

            return Sfnt(tables);
        }

        private static byte[] Rectangle(int xMin, int yMin, int xMax, int yMax)
        {
            var w = new Writer();
            w.U16(1, xMin, yMin, xMax, yMax);
            w.U16(3, 0);
            w.Bytes([1, 1, 1, 1]);
            w.U16(xMin, xMax - xMin, 0, xMin - xMax);
            w.U16(yMin, 0, yMax - yMin, 0);
            while (w.Position % 4 != 0)
            {
                w.Bytes([0]);
            }

            return w.ToArray();
        }

        private static byte[] Head(int unitsPerEm)
        {
            var w = new Writer();
            w.U16(1, 0);
            w.U32(0x00010000);
            w.U32(0);
            w.U32(0x5F0F3CF5);
            w.U16(0, unitsPerEm);
            w.U32(0);
            w.U32(0);
            w.U32(0);
            w.U32(0);
            w.U16(0, -500, 1000, 1500);
            w.U16(0, 8, 2);
            w.U16(1, 0);
            return w.ToArray();
        }

        private static byte[] Hhea(int unitsPerEm, int glyphCount)
        {
            var w = new Writer();
            w.U32(0x00010000);
            w.U16(unitsPerEm * 8 / 10, -(unitsPerEm * 2 / 10), 0, unitsPerEm, 0, 0, unitsPerEm, 1, 0, 0, 0, 0, 0, 0, 0, glyphCount);
            return w.ToArray();
        }

        private static byte[] Maxp(int glyphCount)
        {
            var w = new Writer();
            w.U32(0x00010000);
            w.U16(glyphCount, 4, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0);
            return w.ToArray();
        }

        private static byte[] Name()
        {
            (int Id, string Value)[] records = [(1, "Run Test"), (2, "Regular"), (4, "Run Test"), (6, "RunTest-Regular")];
            var w = new Writer();
            w.U16(0, records.Length, 6 + (12 * records.Length));
            int offset = 0;
            foreach ((int id, string value) in records)
            {
                int length = value.Length * 2;
                w.U16(3, 1, 0x409, id, length, offset);
                offset += length;
            }

            foreach ((_, string value) in records)
            {
                w.Bytes(Encoding.BigEndianUnicode.GetBytes(value));
            }

            return w.ToArray();
        }

        // Format 12, one group per character, in code point order.
        private static byte[] Cmap(Dictionary<int, ushort> map)
        {
            var groups = map.OrderBy(pair => pair.Key).ToList();
            var w = new Writer();
            w.U16(0, 1, 3, 10);
            w.U32(12);
            w.U16(12, 0);
            w.U32((uint)(16 + (12 * groups.Count)));
            w.U32(0);
            w.U32((uint)groups.Count);
            foreach ((int codePoint, ushort glyph) in groups)
            {
                w.U32((uint)codePoint);
                w.U32((uint)codePoint);
                w.U32(glyph);
            }

            return w.ToArray();
        }

        private static byte[] Sfnt(List<(string Tag, byte[] Data)> tables)
        {
            tables.Sort(static (left, right) => string.CompareOrdinal(left.Tag, right.Tag));
            int count = tables.Count;
            int dataStart = 12 + (16 * count);
            var body = new List<byte>();
            var directory = new Writer();
            directory.U32(0x00010000);
            int searchRange = 16;
            int entrySelector = 4;
            while (searchRange * 2 <= count * 16)
            {
                searchRange *= 2;
                entrySelector++;
            }

            directory.U16(count, searchRange, entrySelector, (count * 16) - searchRange);
            int headChecksumPosition = -1;
            foreach ((string tag, byte[] data) in tables)
            {
                if (tag == "head")
                {
                    headChecksumPosition = dataStart + body.Count + 8;
                }

                directory.Bytes(Encoding.ASCII.GetBytes(tag));
                directory.U32(Checksum(data));
                directory.U32((uint)(dataStart + body.Count));
                directory.U32((uint)data.Length);
                body.AddRange(data);
                while (body.Count % 4 != 0)
                {
                    body.Add(0);
                }
            }

            byte[] font = [.. directory.ToArray(), .. body];

            // The checkSumAdjustment of head makes the sum of the whole file 0xB1B0AFBA; the table checksum of head counts it as zero.
            uint adjustment = unchecked(0xB1B0AFBA - Checksum(font));
            font[headChecksumPosition] = (byte)(adjustment >> 24);
            font[headChecksumPosition + 1] = (byte)(adjustment >> 16);
            font[headChecksumPosition + 2] = (byte)(adjustment >> 8);
            font[headChecksumPosition + 3] = (byte)adjustment;
            return font;
        }

        private static uint Checksum(byte[] data)
        {
            uint sum = 0;
            for (int i = 0; i < data.Length; i += 4)
            {
                uint word = 0;
                for (int k = 0; k < 4; k++)
                {
                    word = (word << 8) | (i + k < data.Length ? data[i + k] : (uint)0);
                }

                sum = unchecked(sum + word);
            }

            return sum;
        }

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

            public void U32(uint value)
            {
                _bytes.AddRange([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
            }

            public void Bytes(byte[] value)
            {
                _bytes.AddRange(value);
            }

            public byte[] ToArray()
            {
                return [.. _bytes];
            }
        }
    }

    // A file has bold and italic of normal text in a:rPr, beside m:nor.
    [TestMethod]
    [Requirement("FR-MTH-054")]
    public void NormalText_IsDrawnWithTheBoldAndItalicOfItsFormatting()
    {
        Assert.AreEqual("a-b", MathRunLayout.GetNormalText("a-b", null));
        Assert.AreEqual("\U0001D41A-\U0001D41B", MathRunLayout.GetNormalText("a-b", MathStyle.Bold));
        Assert.AreEqual("\U0001D44E \U0001D44F", MathRunLayout.GetNormalText("a b", MathStyle.Italic));

        MathRun run = MathBuilder.Normal("x");
        Assert.IsNull(run.NormalTextStyle);
        run.DrawingProperties!.Bold = true;
        Assert.AreEqual(MathStyle.Bold, run.NormalTextStyle);
        run.DrawingProperties.Italic = true;
        Assert.AreEqual(MathStyle.BoldItalic, run.NormalTextStyle);
        run.Properties.NormalText = null;
        Assert.IsNull(run.NormalTextStyle, "The letters of math have m:sty.");
    }
}
