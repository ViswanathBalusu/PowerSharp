// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Fonts.Cid;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>Type 3 fonts (T31.12.06).</summary>
[TestClass]
[Requirement("FR-IMP-191")]
public sealed class Type3FontTests
{
    private static readonly PdfPaint s_green = new(new PdfRgb(0, 128, 0));
    private static readonly PdfPaint s_blue = new(new PdfRgb(0, 0, 255));

    // a: a red square after d0; b: the same after d1; c: a line after d1; d: a line after d0.
    private static readonly (string, byte[]?)[] s_objects =
    [
        ("<< /Type /Font /Subtype /Type3 /FontBBox [0 0 10 10] /FontMatrix [0.1 0 0 0.1 0 0] /CharProcs << /a 4 0 R /b 5 0 R /c 6 0 R /d 7 0 R >>"
            + " /Encoding << /Differences [97 /a /b /c /d /e] >> /FirstChar 97 /Widths [8 6 5] /Resources << /ExtGState << /G << /LW 3 >> >> >> >>", null),
        ("<< >>", "8 0 d0 1 0 0 rg 0 0 5 5 re f"u8.ToArray()),
        ("<< >>", "6 0 0 0 5 5 d1 1 0 0 rg 0 0 5 5 re f"u8.ToArray()),
        ("<< >>", "5 0 0 0 5 5 d1 /G gs 0 0 m 5 5 l S"u8.ToArray()),
        ("<< >>", "5 0 d0 0 0 m 5 5 l S"u8.ToArray()),
    ];

    [TestMethod]
    [DataRow('a', 255, 0)]
    [DataRow('b', 0, 128)]
    public void Areas_HaveTheirColor_OrThatOfTheText(char code, int red, int green)
    {
        using var fonts = new FontTestDocument(null, null, s_objects);

        PageContent glyph = Interpret(fonts, code)!;

        // Ten units of glyph space are one of text space, which the state scales by 20.
        var mark = (PathMark)glyph.Marks.Single();
        Assert.AreEqual(new PdfRectangle(100, 200, 110, 210), mark.Path.Bounds);
        Assert.AreEqual(red, mark.Fill!.Color.R);
        Assert.AreEqual(green, mark.Fill.Color.G);
        Assert.AreEqual(code == 'b', glyph.Glyph!.Value.IsUncolored);
    }

    [TestMethod]
    [DataRow('c', 128, 0, 3.0)]
    [DataRow('d', 0, 255, 1.0)]
    public void Lines_TakeTheFillOnlyWithoutColors(char code, int green, int blue, double width)
    {
        using var fonts = new FontTestDocument(null, null, s_objects);

        PdfStroke stroke = ((PathMark)Interpret(fonts, code)!.Marks.Single()).Stroke!;

        Assert.AreEqual(green, stroke.Paint.Color.G);
        Assert.AreEqual(blue, stroke.Paint.Color.B);
        Assert.AreEqual(width, stroke.Width, "The resources of the font are used.");
    }

    [TestMethod]
    public void Widths_AreInGlyphSpace()
    {
        using var fonts = new FontTestDocument(null, null, s_objects);

        PdfFont font = fonts.Get(3);

        Assert.AreEqual("0.8 0.6 0.5", string.Join(' ', FontTestDocument.Show(font, (byte)'a', (byte)'b', (byte)'c').Select(g => g.Width.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));
        Assert.AreEqual("abc", FontTestDocument.GetText(font, (byte)'a', (byte)'b', (byte)'c'));
        Assert.IsTrue(font.Face.GetOutline(0).IsEmpty);
        Assert.IsNull(font.Substitute);
        Assert.AreEqual(0, fonts.Document.Count("PS3108"));
    }

    [TestMethod]
    public void WithoutAProcedure_NothingIsDrawn()
    {
        using var fonts = new FontTestDocument(null, null, s_objects);

        Assert.IsNull(Interpret(fonts, 'e'));
        Assert.IsNull(Interpret(fonts, 'z'));
        Assert.AreEqual(0, fonts.Document.Count("PS3119"));
    }

    [TestMethod]
    [Requirement("FR-IMP-503")]
    public void AGlyph_IsNotDrawnInsideOfItself()
    {
        using var fonts = new FontTestDocument(null, null, s_objects);
        var font = (Type3Font)fonts.Get(3);
        var nesting = new Type3Nesting(fonts.Document.Store.Guard, fonts.Document.Store.Limits);
        Assert.IsTrue(font.TryGetProcedure(new PdfCode('a', 1), out PdfStream? procedure));

        Assert.IsTrue(nesting.TryEnter(procedure));
        Assert.IsNull(Interpret(fonts, 'a', nesting));
        Assert.AreEqual(1, fonts.Document.Count("PS3119"));
        Assert.IsNotNull(Interpret(fonts, 'b', nesting), "Another glyph may be drawn inside.");

        nesting.Leave(procedure);
        Assert.IsNotNull(Interpret(fonts, 'a', nesting));
        Assert.IsNotNull(Interpret(fonts, 'a', nesting), "A glyph is left when it is drawn.");
        Assert.AreEqual(1, fonts.Document.Count("PS3119"));
    }

    [TestMethod]
    public void MaxType3Depth_BoundsTheNesting()
    {
        using var fonts = new FontTestDocument(null, new PdfImportLimits { MaxType3Depth = 1 }, s_objects);
        var font = (Type3Font)fonts.Get(3);
        var nesting = new Type3Nesting(fonts.Document.Store.Guard, fonts.Document.Store.Limits);
        Assert.IsTrue(font.TryGetProcedure(new PdfCode('a', 1), out PdfStream? procedure));

        Assert.IsTrue(nesting.TryEnter(procedure));
        Assert.IsNull(Interpret(fonts, 'b', nesting));
        Assert.AreEqual(1, fonts.Document.Count("PS3119"));
    }

    private static PageContent? Interpret(FontTestDocument fonts, char code, Type3Nesting? nesting = null)
    {
        var state = new GraphicsState { Matrix = new PdfMatrix(20, 0, 0, 20, 100, 200), Fill = s_green, Stroke = s_blue };
        nesting ??= new Type3Nesting(fonts.Document.Store.Guard, fonts.Document.Store.Limits);
        PageContent? glyph = ((Type3Font)fonts.Get(3)).Interpret(new PdfCode(code, 1), new ContentInterpreter(fonts.Document.Document), nesting, state, PdfDictionary.Empty);
        Assert.AreEqual(20, state.Matrix.A, "The state of the text stays.");
        return glyph;
    }
}
