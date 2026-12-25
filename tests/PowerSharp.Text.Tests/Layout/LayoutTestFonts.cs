// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Tests.Fonts;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// Small fonts for the layout tests, written byte by byte: the em is 1000 units, so that at 10 pt an advance of 500 is exactly 5 pt and
/// the expected line breaks can be worked out by hand.
/// </summary>
internal static class LayoutTestFonts
{
    /// <summary>Builds a font in which every character of a group has the advance of the group.</summary>
    /// <param name="family">The family name.</param>
    /// <param name="layoutTables">Optional GSUB and GPOS tables. Glyph IDs count the characters in the order of the groups, from 1.</param>
    /// <param name="groups">The characters and their advance in font units.</param>
    internal static byte[] Font(string family, IReadOnlyList<(string Tag, byte[] Data)>? layoutTables, params (string Characters, int Advance)[] groups)
    {
        var advances = new List<int> { 500 };
        var map = new List<(uint Start, uint End, uint Glyph)>();
        foreach ((string characters, int advance) in groups)
        {
            foreach (Rune rune in characters.EnumerateRunes())
            {
                map.Add(((uint)rune.Value, (uint)rune.Value, (uint)advances.Count));
                advances.Add(advance);
            }
        }

        // Glyphs that only substitutions reach.
        for (int i = 0; i < 8; i++)
        {
            advances.Add(900);
        }

        map.Sort(static (a, b) => a.Start.CompareTo(b.Start));
        FontTableWriter hmtx = new();
        foreach (int advance in advances)
        {
            _ = hmtx.U16(advance).S16(0);
        }

        byte[] outline = GlyfTestData.Simple(GlyfTestData.On([(0, 0), (0, 100), (100, 100), (100, 0)]));
        (byte[] glyf, byte[] loca) = GlyfTestData.Tables([.. advances.Select(_ => outline)]);
        List<(string Tag, byte[] Data)> tables =
        [
            ("head", TableBytes.Head(unitsPerEm: 1000, macStyle: 0, indexToLocFormat: 1, xMin: 0, yMin: 0, xMax: 500, yMax: 700)),
            ("hhea", TableBytes.Hhea(ascender: 800, descender: -200, lineGap: 0, numberOfMetrics: advances.Count)),
            ("maxp", TableBytes.Maxp10(advances.Count)),
            ("hmtx", hmtx.ToArray()),
            ("cmap", TableBytes.Cmap((3, 10, TableBytes.CmapFormat12(12, map)))),
            ("loca", loca),
            ("glyf", glyf),
            ("OS/2", TableBytes.Os2(4, weight: 400, width: 5, selection: 0x40)),
            ("post", TableBytes.PostHeader(0x00030000).ToArray()),
            ("name", Name(family)),
        ];
        tables.AddRange(layoutTables ?? []);
        return SfntTestFonts.Font(SfntTestFonts.TrueType, tables);
    }

    internal static FontProvider Provider(params byte[][] fonts)
    {
        var options = new FontOptions();
        return FontProvider.Create(options with
        {
            Sources = options.Sources with { MemoryFonts = [.. fonts.Select(static f => (ReadOnlyMemory<byte>)f)], IncludeSystemFonts = false },
        });
    }

    internal static Itemizer Itemizer(IFontProvider provider, DiagnosticsReporter? reporter = null)
    {
        return new Itemizer(provider, new FontResolver(reporter: reporter), new FontFallback(reporter: reporter));
    }

    internal static LayoutRunStyle Style(string latin, string eastAsian = "", string complexScript = "", float size = 10, string language = "en-US")
    {
        return new LayoutRunStyle
        {
            Fonts = new FontSlotRequests(new FontSlotRequest(latin), new FontSlotRequest(eastAsian.Length == 0 ? latin : eastAsian), new FontSlotRequest(complexScript.Length == 0 ? latin : complexScript)),
            SizePt = size,
            Language = language,
        };
    }

    /// <summary>A box without insets.</summary>
    internal static TextBoxSettings NoInsets { get; } = new() { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0 };

    /// <summary>One paragraph for each text, in the font Latin at 10 pt.</summary>
    internal static LayoutParagraph[] Paragraphs(LayoutParagraphStyle? style, params string[] texts)
    {
        return Array.ConvertAll(texts, text => text.Length == 0 ? Paragraph(style) : Paragraph(style, (text, Style("Latin"))));
    }

    /// <summary>Lays out paragraphs with one font.</summary>
    internal static TextLayout LayOut(byte[] font, float width, float height, TextBoxSettings box, params LayoutParagraph[] paragraphs)
    {
        using FontProvider provider = Provider(font);
        return TextLayoutEngine.Layout(new TextLayoutInput { TextRectangle = new SizeF(width, height), Box = box, Paragraphs = paragraphs }, provider);
    }

    /// <summary>A paragraph whose inlines follow each other in the model.</summary>
    internal static LayoutParagraph Paragraph(LayoutParagraphStyle? style, params (string Text, LayoutRunStyle Style)[] runs)
    {
        var inlines = new List<LayoutInline>();
        int offset = 0;
        foreach ((string text, LayoutRunStyle run) in runs)
        {
            inlines.Add(text == "\v" ? new LayoutInline.Break(run, offset) : new LayoutInline.Text(text, run, offset, text.Length));
            offset += text.Length;
        }

        return new LayoutParagraph(style ?? new LayoutParagraphStyle(), inlines, runs.Length == 0 ? Style("Latin") : runs[^1].Style, null, 0);
    }

    /// <summary>A GSUB table with one feature that replaces single glyphs.</summary>
    internal static byte[] SingleSubstitution(string feature, int[] glyphs, int[] substitutes)
    {
        return LayoutTestData.LayoutTable(
            [(feature, [0])],
            [
                LayoutTestData.Lookup(1, 0, w =>
                {
                    int subtable = w.Position;
                    w.U16(2);
                    int coverage = w.Offset16();
                    w.U16(substitutes.Length).U16(substitutes);
                    w.Here16(coverage, subtable);
                    w.Coverage1(glyphs);
                }),
            ]);
    }

    private static byte[] Name(string family)
    {
        (int Id, string Value)[] records = [(1, family), (2, "Regular"), (4, family), (6, family.Replace(" ", string.Empty, StringComparison.Ordinal))];
        FontTableWriter writer = new FontTableWriter().U16(0).U16(records.Length).U16(6 + (12 * records.Length));
        int offset = 0;
        foreach ((int id, string value) in records)
        {
            _ = writer.U16(3).U16(1).U16(0x409).U16(id).U16(value.Length * 2).U16(offset);
            offset += value.Length * 2;
        }

        foreach ((_, string value) in records)
        {
            _ = writer.Bytes(Encoding.BigEndianUnicode.GetBytes(value));
        }

        return writer.ToArray();
    }
}
