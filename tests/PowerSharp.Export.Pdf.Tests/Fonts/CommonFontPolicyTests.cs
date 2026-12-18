// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>
/// Tests of the non-embedded common fonts (T27.09.07, spec 27 FR-PDF-200 and FR-PDF-201, section 6.9): which runs qualify, the base-14 names, the
/// widths of the codes 32 to 126, the symbol fonts that never qualify and the override of the profiles that require embedding. The faces are
/// tiny TrueType fonts assembled byte by byte by <see cref="TestFont"/> with known advances; the expected widths and names are worked out by hand
/// from those advances and from the table of section 6.9.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CommonFontPolicyTests
{
    private const int FirstObjectNumber = 3;

    // ASCII glyph of code c is c - 0x1F (glyph 1 is the space); the glyph of U+00E9 is 96 and glyph 97 is a ligature that no character maps to.
    private const int AccentGlyph = 96;
    private const int LigatureGlyph = 97;

    private static CommonFontSettings Enabled(params string[] additional)
    {
        return new CommonFontSettings { EmbedCommonFontsForAscii = false, AdditionalCommonFamilies = additional };
    }

    private static PdfObjectWriter NewObjects(MemoryStream? stream = null)
    {
        return new PdfObjectWriter(new CountingOutput(stream ?? new MemoryStream()));
    }

    private static uint[] AsciiGlyphs(string text)
    {
        return [.. text.Select(static c => (uint)(c - 0x1F))];
    }

    private static GlyphRun Run(
        FontFace face,
        string text,
        uint[]? glyphs = null,
        GlyphCluster[]? clusters = null,
        int bidiLevel = 0,
        GlyphOrientation orientation = GlyphOrientation.Horizontal)
    {
        glyphs ??= AsciiGlyphs(text);
        clusters ??= [.. Enumerable.Range(0, glyphs.Length).Select(static i => new GlyphCluster(i, 1))];
        return GlyphRun.Create(
            face,
            12f,
            glyphs,
            GlyphPositions.FromAdvances(new float[glyphs.Length].Select(static _ => 5f).ToArray()),
            new PointF(72f, 100f),
            orientation,
            bidiLevel,
            "en-US",
            text,
            clusters);
    }

    // Standard names and mapping ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-200")]
    [DataRow("Arial", false, false, "Helvetica")]
    [DataRow("Arial", true, false, "Helvetica-Bold")]
    [DataRow("Arial", false, true, "Helvetica-Oblique")]
    [DataRow("Arial", true, true, "Helvetica-BoldOblique")]
    [DataRow("Helvetica", true, true, "Helvetica-BoldOblique")]
    [DataRow("Times New Roman", false, false, "Times-Roman")]
    [DataRow("Times New Roman", true, false, "Times-Bold")]
    [DataRow("Times New Roman", false, true, "Times-Italic")]
    [DataRow("Times New Roman", true, true, "Times-BoldItalic")]
    [DataRow("Times", false, true, "Times-Italic")]
    [DataRow("Courier New", false, false, "Courier")]
    [DataRow("Courier New", true, false, "Courier-Bold")]
    [DataRow("Courier New", false, true, "Courier-Oblique")]
    [DataRow("Courier", true, true, "Courier-BoldOblique")]
    [DataRow("ARIAL", false, false, "Helvetica")]
    [DataRow("times new roman", true, true, "Times-BoldItalic")]
    [DataRow("  courier new ", false, false, "Courier")]
    public void GetStandardName_MapsTheBase14Families(string family, bool bold, bool italic, string expected)
    {
        Assert.AreEqual(expected, CommonFontPolicy.GetStandardName(family, bold, italic));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    [DataRow("Calibri")]
    [DataRow("Arial Narrow")]
    [DataRow("Symbol")]
    [DataRow("ZapfDingbats")]
    [DataRow("")]
    public void GetStandardName_OtherFamilies_HaveNone(string family)
    {
        Assert.IsNull(CommonFontPolicy.GetStandardName(family, false, false));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    [DataRow("Symbol", true)]
    [DataRow("symbol", true)]
    [DataRow("Wingdings", true)]
    [DataRow("Wingdings 2", true)]
    [DataRow("Wingdings 3", true)]
    [DataRow("Webdings", true)]
    [DataRow("ZapfDingbats", true)]
    [DataRow("Zapf Dingbats", true)]
    [DataRow("ITC Zapf Dingbats", true)]
    [DataRow("Arial", false)]
    [DataRow("Symbola", false)]
    public void IsSymbolFamily_NamesTheSymbolFonts(string family, bool expected)
    {
        Assert.AreEqual(expected, CommonFontPolicy.IsSymbolFamily(family));
    }

    // Qualifying runs --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-200")]
    [DataRow("Arial", 400, false, "Helvetica")]
    [DataRow("Arial", 700, true, "Helvetica-BoldOblique")]
    [DataRow("Times New Roman", 700, false, "Times-Bold")]
    [DataRow("Courier New", 400, true, "Courier-Oblique")]
    public void AsciiOneToOneRun_InABase14Family_UsesTheStandardType1Name(string family, int weight, bool italic, string expected)
    {
        FontFace face = TestFont.Create(family, weight: weight, italic: italic);
        CommonFontPolicy policy = new(Enabled(), NewObjects());
        GlyphRun run = Run(face, "Hello, World ~");

        Assert.AreEqual(CommonFontRejection.None, policy.Evaluate(run));
        PdfCommonFont? font = policy.TryUse(run);

        Assert.IsNotNull(font);
        Assert.AreEqual(expected, font.BaseFont);
        Assert.IsTrue(font.IsStandardType1);
        Assert.AreEqual(weight == 700, font.IsBold);
        Assert.AreEqual(italic, font.IsItalic);
        Assert.AreEqual(FirstObjectNumber, font.ObjectNumber);
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void TheFullAsciiRange_Qualifies()
    {
        FontFace face = TestFont.Create("Arial");
        CommonFontPolicy policy = new(Enabled(), NewObjects());
        string text = string.Concat(Enumerable.Range(0x20, 0x7F - 0x20).Select(static c => (char)c));

        Assert.AreEqual(CommonFontRejection.None, policy.Evaluate(Run(face, text)));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void AdditionalFamily_IsWrittenAsANonEmbeddedTrueTypeFont_WithThePostScriptName()
    {
        FontFace face = TestFont.Create("Calibri", weight: 700, postScriptName: "Calibri-Bold");
        CommonFontPolicy policy = new(Enabled("calibri"), NewObjects());

        PdfCommonFont? font = policy.TryUse(Run(face, "Text"));

        Assert.IsNotNull(font);
        Assert.AreEqual("Calibri-Bold", font.BaseFont);
        Assert.IsFalse(font.IsStandardType1);
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    [DataRow(400, false, "Open Sans", "OpenSans")]
    [DataRow(700, false, "Open Sans", "OpenSans-Bold")]
    [DataRow(400, true, "Open Sans", "OpenSans-Italic")]
    [DataRow(700, true, "Open Sans", "OpenSans-BoldItalic")]
    public void AdditionalFamily_WithoutAPostScriptName_GetsTheFamilyWithoutSpacesAndTheStyle(int weight, bool italic, string family, string expected)
    {
        FontFace face = TestFont.Create(family, weight: weight, italic: italic);
        CommonFontPolicy policy = new(Enabled(" OPEN SANS "), NewObjects());

        PdfCommonFont? font = policy.TryUse(Run(face, "Text"));

        Assert.IsNotNull(font);
        Assert.AreEqual(expected, font.BaseFont);
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void AdditionalFamily_WithAnUnusablePostScriptName_FallsBackToTheFamilyName()
    {
        FontFace face = TestFont.Create("Open Sans", postScriptName: "Open (Sans)");
        CommonFontPolicy policy = new(Enabled("Open Sans"), NewObjects());

        Assert.AreEqual("OpenSans", policy.TryUse(Run(face, "Text"))!.BaseFont);
    }

    // Runs that do not qualify -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void OptionTrue_Disables_AndTheRunIsEmbedded()
    {
        CommonFontPolicy policy = new(CommonFontSettings.Default, NewObjects());

        GlyphRun run = Run(TestFont.Create("Arial"), "Hello");

        Assert.IsFalse(policy.UsesNonEmbeddedFonts);
        Assert.AreEqual(CommonFontRejection.Disabled, policy.Evaluate(run));
        Assert.IsNull(policy.TryUse(run));
        Assert.AreEqual(0, policy.FontCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void CharacterOutsideAscii_IsEmbedded_AndSoIsTheWholeRun()
    {
        FontFace face = TestFont.Create("Arial");
        CommonFontPolicy policy = new(Enabled(), NewObjects());

        GlyphRun accent = Run(face, "caf\u00E9", [(uint)('c' - 0x1F), (uint)('a' - 0x1F), (uint)('f' - 0x1F), AccentGlyph]);
        GlyphRun tab = Run(face, "a\tb", [(uint)('a' - 0x1F), 1, (uint)('b' - 0x1F)]);
        GlyphRun del = Run(face, "a\u007Fb", [(uint)('a' - 0x1F), 1, (uint)('b' - 0x1F)]);

        Assert.AreEqual(CommonFontRejection.NotAscii, policy.Evaluate(accent));
        Assert.AreEqual(CommonFontRejection.NotAscii, policy.Evaluate(tab));
        Assert.AreEqual(CommonFontRejection.NotAscii, policy.Evaluate(del));
        Assert.IsNull(policy.TryUse(accent));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void Ligature_IsNotOneToOne()
    {
        FontFace face = TestFont.Create("Arial");
        CommonFontPolicy policy = new(Enabled(), NewObjects());

        // "fi" shaped to one ligature glyph with a cluster of two characters.
        GlyphRun ligature = Run(face, "fi", [LigatureGlyph], [new GlyphCluster(0, 2)]);

        Assert.AreEqual(CommonFontRejection.NotOneToOne, policy.Evaluate(ligature));
        Assert.IsNull(policy.TryUse(ligature));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void GlyphThatIsNotTheCmapGlyphOfItsCharacter_IsNotOneToOne()
    {
        FontFace face = TestFont.Create("Arial");
        CommonFontPolicy policy = new(Enabled(), NewObjects());

        // 'b' drawn with the glyph of 'c', as a substitution feature would.
        GlyphRun substituted = Run(face, "ab", [(uint)('a' - 0x1F), (uint)('c' - 0x1F)]);

        Assert.AreEqual(CommonFontRejection.NotOneToOne, policy.Evaluate(substituted));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void GlyphCountThatDiffersFromTheCharacterCount_IsNotOneToOne()
    {
        FontFace face = TestFont.Create("Arial");
        CommonFontPolicy policy = new(Enabled(), NewObjects());

        GlyphRun shorter = Run(face, "abc", AsciiGlyphs("ab"), [new GlyphCluster(0, 1), new GlyphCluster(1, 2)]);
        GlyphRun reordered = Run(face, "ab", AsciiGlyphs("ab"), [new GlyphCluster(1, 1), new GlyphCluster(0, 1)]);

        Assert.AreEqual(CommonFontRejection.NotOneToOne, policy.Evaluate(shorter));
        Assert.AreEqual(CommonFontRejection.NotOneToOne, policy.Evaluate(reordered));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void CharacterWithoutAGlyph_IsNotOneToOne()
    {
        // The test font has no glyph for '~'; the run shows .notdef for it.
        FontFace face = TestFont.Create("Arial", mapTilde: false);
        CommonFontPolicy policy = new(Enabled(), NewObjects());

        GlyphRun run = Run(face, "a~", [(uint)('a' - 0x1F), 0]);

        Assert.AreEqual(CommonFontRejection.NotOneToOne, policy.Evaluate(run));
        Assert.AreEqual(CommonFontRejection.None, policy.Evaluate(Run(face, "a}")));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void EmptyRun_RightToLeftRun_AndVerticalRun_DoNotQualify()
    {
        FontFace face = TestFont.Create("Arial");
        CommonFontPolicy policy = new(Enabled(), NewObjects());

        Assert.AreEqual(CommonFontRejection.Empty, policy.Evaluate(Run(face, string.Empty)));
        Assert.AreEqual(CommonFontRejection.NotHorizontalLeftToRight, policy.Evaluate(Run(face, "abc", bidiLevel: 1)));
        Assert.AreEqual(CommonFontRejection.NotHorizontalLeftToRight, policy.Evaluate(Run(face, "abc", orientation: GlyphOrientation.Vertical)));
        Assert.AreEqual(CommonFontRejection.None, policy.Evaluate(Run(face, "abc", bidiLevel: 2)));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void FamilyOutsideTheCommonSet_IsEmbedded_UnlessListedAsAdditional()
    {
        FontFace face = TestFont.Create("Calibri");

        CommonFontPolicy plain = new(Enabled(), NewObjects());
        CommonFontPolicy other = new(Enabled("Cambria"), NewObjects());
        CommonFontPolicy listed = new(Enabled("Cambria", "CALIBRI"), NewObjects());

        Assert.AreEqual(CommonFontRejection.NotCommonFamily, plain.Evaluate(Run(face, "Text")));
        Assert.AreEqual(CommonFontRejection.NotCommonFamily, other.Evaluate(Run(face, "Text")));
        Assert.AreEqual(CommonFontRejection.None, listed.Evaluate(Run(face, "Text")));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    [DataRow(300, 5)]
    [DataRow(600, 5)]
    [DataRow(900, 5)]
    [DataRow(400, 3)]
    [DataRow(700, 7)]
    public void FaceThatTheViewerCannotFindByName_IsEmbedded(int weight, int widthClass)
    {
        FontFace face = TestFont.Create("Arial", weight: weight, widthClass: widthClass);
        CommonFontPolicy policy = new(Enabled(), NewObjects());

        Assert.AreEqual(CommonFontRejection.UnsupportedStyle, policy.Evaluate(Run(face, "Text")));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    [Requirement("FR-PDF-211")]
    public void VariableFontInstance_IsEmbedded()
    {
        FontFace face = TestFont.Create("Arial");
        CommonFontPolicy policy = new(Enabled(), NewObjects());
        GlyphRun run = Run(face, "Text");

        Assert.AreEqual(CommonFontRejection.None, policy.Evaluate(run, VariationCoordinates.FromNormalized([0, 0])));
        Assert.AreEqual(CommonFontRejection.UnsupportedStyle, policy.Evaluate(run, VariationCoordinates.FromNormalized([VariationCoordinates.One])));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void FaceOfAnotherImplementation_IsEmbedded()
    {
        CommonFontPolicy policy = new(Enabled(), NewObjects());
        var run = GlyphRun.Create(
            BoxGlyphFontFace.Default,
            12f,
            [43u],
            GlyphPositions.FromAdvances([7.2f]),
            new PointF(72f, 100f),
            GlyphOrientation.Horizontal,
            0,
            "en-US",
            "H",
            [new GlyphCluster(0, 1)]);

        Assert.AreEqual(CommonFontRejection.UnsupportedFace, policy.Evaluate(run));
    }

    // Symbol fonts -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-200")]
    [DataRow("Symbol")]
    [DataRow("Wingdings")]
    [DataRow("Wingdings 2")]
    [DataRow("Webdings")]
    [DataRow("ZapfDingbats")]
    public void SymbolFamily_NeverQualifies_EvenWhenListedAsAdditional(string family)
    {
        FontFace face = TestFont.Create(family);
        CommonFontPolicy policy = new(Enabled(family), NewObjects());

        GlyphRun run = Run(face, "abc");

        Assert.AreEqual(CommonFontRejection.SymbolFont, policy.Evaluate(run));
        Assert.IsNull(policy.TryUse(run));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void FaceWithASymbolCmap_NeverQualifies_UnderAnyFamilyName()
    {
        FontFace face = TestFont.Create("Arial", symbolCmap: true);
        CommonFontPolicy policy = new(Enabled(), NewObjects());

        Assert.AreEqual(CommonFontRejection.SymbolFont, policy.Evaluate(Run(face, "abc")));
    }

    // Widths and the written objects -----------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void Widths_AreTheHmtxAdvancesScaledTo1000PerEm()
    {
        // 2048 units per em, advance of glyph g = 1000 + 11 * g; the width of code c is round((1000 + 11 * (c - 31)) * 1000 / 2048).
        FontFace face = TestFont.Create("Arial", unitsPerEm: 2048, advance: static g => 1000 + (11 * g));
        CommonFontPolicy policy = new(Enabled(), NewObjects());

        PdfCommonFont font = policy.TryUse(Run(face, "A"))!;

        Assert.AreEqual(95, font.Widths.Length);
        for (int code = 32; code <= 126; code++)
        {
            int advance = 1000 + (11 * (code - 31));
            decimal expected = Math.Round(advance * 1000m / 2048m, MidpointRounding.AwayFromZero);
            Assert.AreEqual((int)expected, font.Widths[code - 32], "code " + code.ToString(CultureInfo.InvariantCulture));
        }

        // Spot values worked out by hand: the space (glyph 1) is 1011 / 2.048 = 493.65 and 'A' (glyph 34) is 1374 / 2.048 = 670.9.
        Assert.AreEqual(494, font.Widths[0]);
        Assert.AreEqual(671, font.Widths[65 - 32]);
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void Widths_RoundHalvesAwayFromZero()
    {
        // 16 units per em: 1 unit is 62.5 and 3 units are 187.5; both round up.
        FontFace face = TestFont.Create("Arial", unitsPerEm: 16, advance: static g => (g % 2 == 0) ? 3 : 1);
        CommonFontPolicy policy = new(Enabled(), NewObjects());

        PdfCommonFont font = policy.TryUse(Run(face, "A"))!;

        Assert.AreEqual(63, font.Widths[0]);    // space, glyph 1: 1 unit
        Assert.AreEqual(188, font.Widths[1]);   // '!', glyph 2: 3 units
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void UnmappedCode_TakesTheAdvanceOfGlyphZero()
    {
        // Glyph 0 is 777 units and the font has no glyph for '~' (code 126).
        FontFace face = TestFont.Create("Arial", mapTilde: false, advance: static g => g == 0 ? 777 : 500);
        CommonFontPolicy policy = new(Enabled(), NewObjects());

        PdfCommonFont font = policy.TryUse(Run(face, "A"))!;

        Assert.AreEqual(777, font.Widths[126 - 32]);
        Assert.AreEqual(500, font.Widths[125 - 32]);
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void StandardFont_IsWrittenAsType1_WithWinAnsiAndWidths_AndNoDescriptor()
    {
        using MemoryStream stream = new();
        PdfObjectWriter objects = NewObjects(stream);
        CommonFontPolicy policy = new(Enabled(), objects);
        DeferredObjectQueue queue = new();
        policy.Schedule(queue);
        FontFace face = TestFont.Create("Times New Roman", weight: 700, italic: true, advance: static g => 400 + g);

        PdfCommonFont font = policy.TryUse(Run(face, "Text"))!;
        Assert.IsFalse(objects.IsWritten(font.ObjectNumber));
        queue.WriteAll();
        string text = ReadAll(objects, stream);

        Assert.IsTrue(objects.IsWritten(font.ObjectNumber));
        Assert.IsTrue(policy.IsWritten);
        StringAssert.Matches(text, new Regex(@"/Type\s*/Font\b"));
        StringAssert.Matches(text, new Regex(@"/Subtype\s*/Type1\b"));
        StringAssert.Matches(text, new Regex(@"/BaseFont\s*/Times-BoldItalic\b"));
        StringAssert.Matches(text, new Regex(@"/Encoding\s*/WinAnsiEncoding\b"));
        StringAssert.Matches(text, new Regex(@"/FirstChar\s+32\b"));
        StringAssert.Matches(text, new Regex(@"/LastChar\s+126\b"));
        Assert.DoesNotContain("FontDescriptor", text, StringComparison.Ordinal);
        Assert.AreEqual(string.Join(' ', Enumerable.Range(32, 95).Select(static c => (400 + (c - 31)).ToString(CultureInfo.InvariantCulture))), WidthsOf(text));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void AdditionalFont_IsWrittenAsTrueType_WithADescriptor()
    {
        using MemoryStream stream = new();
        PdfObjectWriter objects = NewObjects(stream);
        CommonFontPolicy policy = new(Enabled("Calibri"), objects);
        DeferredObjectQueue queue = new();
        policy.Schedule(queue);

        // 1000 units per em, hhea ascender 905 and descender -212, post italic angle -12 and fixed pitch.
        FontFace face = TestFont.Create("Calibri", weight: 700, italic: true, postScriptName: "Calibri-BoldItalic", ascender: 905, descender: -212, italicAngle: -12, fixedPitch: true);
        PdfCommonFont font = policy.TryUse(Run(face, "Text"))!;
        queue.WriteAll();
        string text = ReadAll(objects, stream);

        Assert.AreEqual(FirstObjectNumber, font.ObjectNumber);
        StringAssert.Matches(text, new Regex(@"/Subtype\s*/TrueType\b"));
        StringAssert.Matches(text, new Regex(@"/BaseFont\s*/Calibri-BoldItalic\b"));
        StringAssert.Matches(text, new Regex(@"/Encoding\s*/WinAnsiEncoding\b"));
        StringAssert.Matches(text, new Regex(@"/FirstChar\s+32\b"));
        StringAssert.Matches(text, new Regex(@"/LastChar\s+126\b"));
        StringAssert.Matches(text, new Regex(@"/FontDescriptor\s+" + (FirstObjectNumber + 1).ToString(CultureInfo.InvariantCulture) + @"\s+0\s+R"));
        StringAssert.Matches(text, new Regex(@"(?s)\b" + (FirstObjectNumber + 1).ToString(CultureInfo.InvariantCulture) + @"\s+0\s+obj.*?/Type\s*/FontDescriptor"));
        StringAssert.Matches(text, new Regex(@"/FontName\s*/Calibri-BoldItalic\b"));

        // Flags: nonsymbolic 32, fixed pitch 1 and italic 64.
        StringAssert.Matches(text, new Regex(@"/Flags\s+97\b"));
        StringAssert.Matches(text, new Regex(@"/FontBBox\s*\[\s*0\s+-212\s+1000\s+905\s*\]"));
        StringAssert.Matches(text, new Regex(@"/ItalicAngle\s+-12\b"));
        StringAssert.Matches(text, new Regex(@"/Ascent\s+905\b"));
        StringAssert.Matches(text, new Regex(@"/Descent\s+-212\b"));
        StringAssert.Matches(text, new Regex(@"/StemV\s+160\b"));
        Assert.DoesNotContain("FontFile", text, StringComparison.Ordinal);
    }

    // Interning, numbering and lifetime ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-200")]
    [Requirement("FR-PDF-212")]
    public void OneFacePerFont_AndObjectNumbersFollowTheFirstUse()
    {
        PdfObjectWriter objects = NewObjects();
        CommonFontPolicy policy = new(Enabled(), objects);
        FontFace regular = TestFont.Create("Arial");
        FontFace bold = TestFont.Create("Arial", weight: 700);

        PdfCommonFont first = policy.TryUse(Run(regular, "one"))!;
        PdfCommonFont second = policy.TryUse(Run(bold, "two"))!;
        PdfCommonFont again = policy.TryUse(Run(regular, "three"))!;
        PdfCommonFont sameFileAgain = policy.TryUse(Run(TestFont.Create("Arial"), "four"))!;

        Assert.AreSame(first, again);
        Assert.AreSame(first, sameFileAgain);
        Assert.AreNotSame(first, second);
        Assert.AreEqual(2, policy.FontCount);
        Assert.AreEqual((0, FirstObjectNumber), (first.Index, first.ObjectNumber));
        Assert.AreEqual((1, FirstObjectNumber + 1), (second.Index, second.ObjectNumber));
        CollectionAssert.AreEqual(new[] { first, second }, policy.Fonts.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void ResourceName_ListsTheFontOnItsFirstUse()
    {
        CommonFontPolicy policy = new(Enabled(), NewObjects());
        PdfCommonFont font = policy.TryUse(Run(TestFont.Create("Arial"), "Text"))!;
        PdfResourceScope scope = new();

        string name = CommonFontPolicy.NameIn(scope, font);

        Assert.AreEqual("F1", name);
        Assert.AreEqual(name, CommonFontPolicy.NameIn(scope, font));
        Assert.AreEqual(1, scope.GetCount(PdfResourceKind.Font));
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void AfterTheBodiesAreWritten_NoFontCanBeUsed_AndTheyAreNotWrittenTwice()
    {
        CommonFontPolicy policy = new(Enabled(), NewObjects());
        GlyphRun run = Run(TestFont.Create("Arial"), "Text");
        _ = policy.TryUse(run);

        policy.WriteBodies();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => policy.TryUse(run));
        _ = Assert.ThrowsExactly<InvalidOperationException>(policy.WriteBodies);
    }

    [TestMethod]
    [Requirement("FR-PDF-200")]
    public void Constructor_RejectsMissingArguments_AndBlankFamilyNames()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new CommonFontPolicy(null!, NewObjects()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new CommonFontPolicy(Enabled(), null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new CommonFontPolicy(Enabled("Calibri", "  "), NewObjects()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new CommonFontPolicy(new CommonFontSettings { AdditionalCommonFamilies = [null!] }, NewObjects()));
    }

    // Profiles that require embedding ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-201")]
    public void ProfileRequiringEmbedding_OverridesTheOption_AndReportsPS2702Once()
    {
        CollectingDiagnosticsSink sink = new();
        DiagnosticsReporter reporter = new(sink);
        CommonFontPolicy policy = new(
            new CommonFontSettings { EmbedCommonFontsForAscii = false, RequiresEmbedding = true, AdditionalCommonFamilies = ["Calibri"], Diagnostics = reporter },
            NewObjects());

        GlyphRun arial = Run(TestFont.Create("Arial"), "Text");
        GlyphRun calibri = Run(TestFont.Create("Calibri"), "Text");

        Assert.IsFalse(policy.UsesNonEmbeddedFonts);
        Assert.AreEqual(CommonFontRejection.Disabled, policy.Evaluate(arial));
        Assert.AreEqual(CommonFontRejection.Disabled, policy.Evaluate(calibri));
        Assert.IsNull(policy.TryUse(arial));
        Assert.AreEqual(0, policy.FontCount);

        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS2702", diagnostic.Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Contains(new KeyValuePair<string, string>("setting", "EmbedCommonFontsForAscii"), diagnostic.Arguments);
        Assert.Contains(new KeyValuePair<string, string>("value", "true"), diagnostic.Arguments);
    }

    [TestMethod]
    [Requirement("FR-PDF-201")]
    public void ProfileRequiringEmbedding_WithTheOptionAlreadyTrue_ReportsNothing()
    {
        CollectingDiagnosticsSink sink = new();
        CommonFontPolicy policy = new(
            new CommonFontSettings { EmbedCommonFontsForAscii = true, RequiresEmbedding = true, Diagnostics = new DiagnosticsReporter(sink) },
            NewObjects());

        Assert.IsFalse(policy.UsesNonEmbeddedFonts);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-201")]
    public void ProfileThatAllowsNonEmbeddedFonts_ReportsNothing()
    {
        CollectingDiagnosticsSink sink = new();
        CommonFontPolicy policy = new(
            new CommonFontSettings { EmbedCommonFontsForAscii = false, Diagnostics = new DiagnosticsReporter(sink) },
            NewObjects());

        Assert.IsTrue(policy.UsesNonEmbeddedFonts);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-201")]
    public void ProfileRequiringEmbedding_WithoutAReporter_StillOverrides()
    {
        CommonFontPolicy policy = new(new CommonFontSettings { EmbedCommonFontsForAscii = false, RequiresEmbedding = true }, NewObjects());

        Assert.IsFalse(policy.UsesNonEmbeddedFonts);
    }

    // Helpers ----------------------------------------------------------------------------------------------------------------------------------

    private static string ReadAll(PdfObjectWriter objects, MemoryStream stream)
    {
        objects.Output.Flush();
        return Encoding.Latin1.GetString(stream.ToArray());
    }

    private static string WidthsOf(string text)
    {
        Match match = Regex.Match(text, @"/Widths\s*\[([^\]]*)\]");
        Assert.IsTrue(match.Success, "no /Widths array");
        return string.Join(' ', match.Groups[1].Value.Split([' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries));
    }

    // A TrueType font assembled byte by byte: 98 glyphs (0 .notdef, 1 to 95 the ASCII characters 0x20 to 0x7E, 96 the glyph of U+00E9, 97 a ligature
    // that no character maps to), with the advances and names asked for.
    private static class TestFont
    {
        private static readonly string[] s_tags = ["OS/2", "cmap", "glyf", "head", "hhea", "hmtx", "loca", "maxp", "name", "post"];

        public static FontFace Create(
            string family,
            int weight = 400,
            bool italic = false,
            int widthClass = 5,
            int unitsPerEm = 1000,
            Func<int, int>? advance = null,
            string? postScriptName = null,
            bool mapTilde = true,
            bool symbolCmap = false,
            int ascender = 800,
            int descender = -200,
            int italicAngle = 0,
            bool fixedPitch = false)
        {
            advance ??= static g => 400 + g;
            const int glyphCount = 98;
            Dictionary<string, byte[]> tables = new()
            {
                ["OS/2"] = Os2(weight, widthClass, italic),
                ["cmap"] = Cmap(mapTilde, symbolCmap),
                ["glyf"] = new byte[4],
                ["head"] = Head(unitsPerEm, weight >= 600, italic),
                ["hhea"] = Hhea(ascender, descender, glyphCount),
                ["hmtx"] = Hmtx(glyphCount, advance),
                ["loca"] = new byte[(glyphCount + 1) * 2],
                ["maxp"] = Maxp(glyphCount),
                ["name"] = Name(family, postScriptName, weight, italic),
                ["post"] = Post(italicAngle, fixedPitch),
            };
            IReadOnlyList<FontFace> faces = FontFace.Load(Sfnt(tables));
            Assert.HasCount(1, faces);
            return faces[0];
        }

        private static byte[] Os2(int weight, int widthClass, bool italic)
        {
            byte[] table = new byte[78];
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(4), (ushort)weight);
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(6), (ushort)widthClass);
            ushort selection = (ushort)((italic ? 1 : 0) | (weight >= 600 ? 1 << 5 : 0));
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(62), selection);
            return table;
        }

        private static byte[] Head(int unitsPerEm, bool bold, bool italic)
        {
            Writer w = new();
            w.U16(1, 0);
            w.U32(0x00010000);
            w.U32(0);
            w.U32(0x5F0F3CF5);
            w.U16(0, unitsPerEm);
            w.U32(0);
            w.U32(0);
            w.U32(0);
            w.U32(0);
            w.U16(0, 0, 0, 0);
            w.U16((bold ? 1 : 0) | (italic ? 2 : 0), 8, 2);
            w.U16(0, 0);
            return w.ToArray();
        }

        private static byte[] Hhea(int ascender, int descender, int numberOfMetrics)
        {
            Writer w = new();
            w.U32(0x00010000);
            w.U16(ascender & 0xFFFF, descender & 0xFFFF, 0, 1000, 0, 0, 1000, 1, 0, 0);
            w.U16(0, 0, 0, 0);
            w.U16(0, numberOfMetrics);
            return w.ToArray();
        }

        private static byte[] Hmtx(int glyphCount, Func<int, int> advance)
        {
            Writer w = new();
            for (int g = 0; g < glyphCount; g++)
            {
                w.U16(advance(g), 0);
            }

            return w.ToArray();
        }

        private static byte[] Maxp(int glyphCount)
        {
            Writer w = new();
            w.U32(0x00005000);
            w.U16(glyphCount);
            return w.ToArray();
        }

        private static byte[] Post(int italicAngle, bool fixedPitch)
        {
            Writer w = new();
            w.U32(0x00030000);
            w.U32(unchecked((uint)(italicAngle * 65536)));
            w.U16(0xFF9C, 50);
            w.U32(fixedPitch ? 1u : 0u);
            w.U32(0);
            w.U32(0);
            w.U32(0);
            w.U32(0);
            return w.ToArray();
        }

        private static byte[] Name(string family, string? postScriptName, int weight, bool italic)
        {
            string style = (weight >= 600, italic) switch
            {
                (false, false) => "Regular",
                (true, false) => "Bold",
                (false, true) => "Italic",
                _ => "Bold Italic",
            };
            List<(int Id, string Value)> records = [(1, family), (2, style), (4, family + " " + style)];
            if (postScriptName is not null)
            {
                records.Add((6, postScriptName));
            }

            Writer w = new();
            w.U16(0, records.Count, 6 + (12 * records.Count));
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

        // Format 4 subtable: U+0020 to U+007E (or to U+007D without the tilde) to glyphs 1 to 95, and U+00E9 to glyph 96; a symbol subtable (3, 0) holds the
        // same characters at U+F020 to U+F07E.
        private static byte[] Cmap(bool mapTilde, bool symbol)
        {
            int last = mapTilde ? 0x7E : 0x7D;
            int shift = symbol ? 0xF000 : 0;
            (int Start, int End, int Glyph)[] segments = symbol
                ? [(shift + 0x20, shift + last, 1)]
                : [(0x20, last, 1), (0xE9, 0xE9, AccentGlyph)];

            int segCount = segments.Length + 1;
            Writer sub = new();
            sub.U16(4, 16 + (8 * segCount), 0, segCount * 2, 4, 1, (segCount * 2) - 4);
            foreach ((_, int end, _) in segments)
            {
                sub.U16(end);
            }

            sub.U16(0xFFFF, 0);
            foreach ((int start, _, _) in segments)
            {
                sub.U16(start);
            }

            sub.U16(0xFFFF);
            foreach ((int start, _, int glyph) in segments)
            {
                sub.U16((glyph - start) & 0xFFFF);
            }

            sub.U16(1);
            for (int i = 0; i < segCount; i++)
            {
                sub.U16(0);
            }

            Writer w = new();
            w.U16(0, 1, 3, symbol ? 0 : 1);
            w.U32(12);
            w.Bytes(sub.ToArray());
            return w.ToArray();
        }

        private static byte[] Sfnt(Dictionary<string, byte[]> tables)
        {
            string[] tags = [.. s_tags.OrderBy(static t => t, StringComparer.Ordinal)];
            int count = tags.Length;
            int dataStart = 12 + (16 * count);
            List<byte> body = [];
            Writer directory = new();
            directory.U32(0x00010000);
            int searchRange = 16;
            int entrySelector = 4;
            while (searchRange * 2 <= count * 16)
            {
                searchRange *= 2;
                entrySelector++;
            }

            directory.U16(count, searchRange, entrySelector, (count * 16) - searchRange);
            foreach (string tag in tags)
            {
                byte[] data = tables[tag];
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

            return [.. directory.ToArray(), .. body];
        }

        private static uint Checksum(byte[] data)
        {
            uint sum = 0;
            for (int i = 0; i < data.Length; i += 4)
            {
                uint word = 0;
                for (int j = 0; j < 4; j++)
                {
                    word = (word << 8) | (i + j < data.Length ? data[i + j] : (byte)0);
                }

                sum = unchecked(sum + word);
            }

            return sum;
        }

        private sealed class Writer
        {
            private readonly List<byte> _bytes = [];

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
                U16((int)(value >> 16), (int)(value & 0xFFFF));
            }

            public void Bytes(byte[] data)
            {
                _bytes.AddRange(data);
            }

            public byte[] ToArray()
            {
                return [.. _bytes];
            }
        }
    }
}
