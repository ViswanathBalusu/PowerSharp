// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Color;

namespace PowerSharp.Text.Tests.Fonts.Color;

/// <summary>Layered color glyphs of <c>COLR</c> version 0 with the palette of <c>CPAL</c> (T12.16.01, FR-LYT-334).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColrV0Tests
{
    private static readonly ColorF s_text = new(0.25f, 0.5f, 0.75f, 1f);

    [TestMethod]
    [Requirement("FR-LYT-334")]
    public void Layers_AreFilledOutlinesFromBottomToTop()
    {
        FontFace face = Load(out RecordingDiagnosticsSink sink, ColorTestFont.ColrV0((4, [(1, 0), (2, 3), (3, 0xFFFF)]), (5, [(1, 1)])));

        ColorGlyph glyph = face.GetColorGlyph(4, s_text)!;

        Assert.AreEqual(ColorGlyphFormats.ColrV0, glyph.Format);
        Assert.AreEqual(new RectangleF(0, 0, 1000, 1000), glyph.Bounds);
        (RectangleF, ColorF)[] expected =
        [
            (new RectangleF(0, 0, 1000, 1000), new ColorF(1, 0, 0, 1)),
            (new RectangleF(0, 0, 500, 1000), new ColorF(1, 1, 1, 128 / 255f)),
            (new RectangleF(0, 0, 1000, 500), s_text),
        ];
        CollectionAssert.AreEqual(expected, Fills(glyph.Content));
        Assert.AreEqual(new ColorF(0, 1, 0, 1), Fills(face.GetColorGlyph(5, s_text)!.Content).Single().Color);
        Assert.IsNull(face.GetColorGlyph(1, s_text));
        sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-LYT-334")]
    public void LayerWithoutGlyphOrColor_IsLeftOut()
    {
        FontFace face = Load(out RecordingDiagnosticsSink sink, ColorTestFont.ColrV0((4, [(1, 4), (99, 0), (2, 2)])));

        (RectangleF box, ColorF color) = Fills(face.GetColorGlyph(4, s_text)!.Content).Single();

        Assert.AreEqual((new RectangleF(0, 0, 500, 1000), new ColorF(0, 0, 1, 1)), (box, color));
        CollectionAssert.AreEqual(new List<string> { "PS1202" }, sink.Codes.ToList());
    }

    [TestMethod]
    [Requirement("FR-LYT-334")]
    public void FontWithoutPalette_HasNoColorGlyphs()
    {
        byte[] font = ColorTestFont.Create(("COLR", ColorTestFont.ColrV0((4, [(1, 0)]))));
        var sink = new RecordingDiagnosticsSink();

        Assert.IsNull(FontFace.Load(font, new FontLoadOptions { Diagnostics = sink })[0].GetColorGlyph(4, s_text));
        CollectionAssert.AreEqual(new List<string> { "PS1202" }, sink.Codes.ToList());
    }

    /// <summary>Every shorter table and every table with one changed byte is read without an exception.</summary>
    [TestMethod]
    [Requirement("FR-LYT-334")]
    public void DamagedTables_DoNotThrow()
    {
        byte[] colr = ColorTestFont.ColrV0((4, [(1, 0), (2, 3)]), (5, [(1, 1)]));
        for (int i = 0; i < colr.Length; i++)
        {
            byte[] changed = [.. colr];
            changed[i] ^= 0xFF;
            foreach (byte[] table in new[] { colr[..i], changed })
            {
                FontFace face = FontFace.Load(ColorTestFont.Create(("COLR", table), ("CPAL", ColorTestFont.Palette)))[0];
                _ = face.GetColorGlyph(4, s_text);
                _ = face.GetColorGlyph(5, s_text);
            }
        }

        for (int i = 0; i < ColorTestFont.Palette.Length; i++)
        {
            byte[] changed = [.. ColorTestFont.Palette];
            changed[i] ^= 0xFF;
            foreach (byte[] table in new[] { changed[..i], changed })
            {
                _ = FontFace.Load(ColorTestFont.Create(("COLR", colr), ("CPAL", table)))[0].GetColorGlyph(4, s_text);
            }
        }
    }

    internal static FontFace Load(out RecordingDiagnosticsSink sink, byte[] colr)
    {
        sink = new RecordingDiagnosticsSink();
        return FontFace.Load(ColorTestFont.Create(("COLR", colr), ("CPAL", ColorTestFont.Palette)), new FontLoadOptions { Diagnostics = sink })[0];
    }

    internal static (RectangleF Box, ColorF Color)[] Fills(DisplayList list)
    {
        return
        [
            .. list.Commands.ToArray().Where(static command => command.Opcode == Opcode.FillPath).Select(static command => command.AsFillPath())
                .Select(fill => (list.Resources.Paths[fill.Path].Bounds, ((SolidPaint)list.Resources.Paints[fill.Paint]).Color)),
        ];
    }
}
