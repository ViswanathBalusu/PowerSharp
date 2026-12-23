// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>Font names, font descriptors and the kinds of fonts (T31.11.01).</summary>
[TestClass]
[Requirement("FR-IMP-181")]
[Requirement("FR-IMP-200")]
public sealed class FontNamesTests
{
    [TestMethod]
    [DataRow("ABCDEF+Arial,Bold", "Arial,Bold", "Arial", 700, false, true)]
    [DataRow("TimesNewRomanPS-BoldItalicMT", "TimesNewRomanPS-BoldItalicMT", "TimesNewRoman", 700, true, false)]
    [DataRow("ArialMT", "ArialMT", "Arial", 0, false, false)]
    [DataRow("Helvetica-Oblique", "Helvetica-Oblique", "Helvetica", 0, true, false)]
    [DataRow("Times-Roman", "Times-Roman", "Times", 400, false, false)]
    [DataRow("XYZABC+MyriadPro-SemiboldIt", "MyriadPro-SemiboldIt", "MyriadPro", 600, true, true)]
    [DataRow("MS-Gothic", "MS-Gothic", "MS-Gothic", 0, false, false)]
    [DataRow("KozMinPro-Regular", "KozMinPro-Regular", "KozMinPro", 400, false, false)]
    [DataRow("HiraKakuPro-W3", "HiraKakuPro-W3", "HiraKakuPro", 300, false, false)]
    [DataRow("Avenir-Black", "Avenir-Black", "Avenir", 900, false, false)]
    [DataRow("ArialNarrow-BoldItalic", "ArialNarrow-BoldItalic", "ArialNarrow", 700, true, false)]
    [DataRow("Courier New,Italic", "Courier New,Italic", "Courier New", 0, true, false)]
    [DataRow("MyriadMM_400_600_", "MyriadMM_400_600_", "MyriadMM", 0, false, false)]
    [DataRow("abcdef+Arial", "abcdef+Arial", "abcdef+Arial", 0, false, false)]
    [DataRow("ABCDE+Arial", "ABCDE+Arial", "ABCDE+Arial", 0, false, false)]
    [DataRow("ROMPS", "ROMPS", "ROMPS", 0, false, false)]
    [DataRow("", "", "", 0, false, false)]
    [DataRow("-", "-", "", 0, false, false)]
    public void Parse_SplitsTheName(string name, string postScriptName, string family, int weight, bool isItalic, bool isSubset)
    {
        var names = FontNames.Parse(name);

        Assert.AreEqual(name, names.Original);
        Assert.AreEqual(postScriptName, names.PostScriptName);
        Assert.AreEqual(family, names.Family);
        Assert.AreEqual(weight, names.Weight);
        Assert.AreEqual(isItalic, names.IsItalic);
        Assert.AreEqual(isSubset, names.IsSubset);
        Assert.AreEqual(weight >= 600, names.IsBold);
    }

    [TestMethod]
    [DataRow("/Flags 32", "Plain", 400, false, false)]
    [DataRow("/Flags 262176", "Plain", 700, true, false)]
    [DataRow("/Flags 96", "Plain", 400, false, true)]
    [DataRow("/ItalicAngle -12", "Plain", 400, false, true)]
    [DataRow("/FontWeight 600", "Plain", 600, true, false)]
    [DataRow("/FontWeight 500", "Plain-Bold", 500, true, false)]
    [DataRow("/FontWeight 5000", "Plain", 400, false, false)]
    [DataRow("", "Plain-BoldItalic", 700, true, true)]
    public void Descriptor_GivesTheStyle(string entries, string baseFont, int weight, bool isBold, bool isItalic)
    {
        using var document = PdfTestDocument.Open("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [] /Count 0 >>", $"<< {entries} >>");

        var descriptor = FontDescriptor.Read(document.Store, document.Object(3), baseFont);

        Assert.AreEqual(weight, descriptor.Weight);
        Assert.AreEqual(isBold, descriptor.IsBold);
        Assert.AreEqual(isItalic, descriptor.IsItalic);
    }

    [TestMethod]
    public void Descriptor_ReadsFlagsAndMetrics()
    {
        using var document = PdfTestDocument.Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "<< /FontName /ABCDEF+Name /Flags 196611 /Ascent 900 /Descent 210 /MissingWidth 4 0 R /FontFamily (Family) >>",
            "333");

        var descriptor = FontDescriptor.Read(document.Store, document.Object(3), null);

        Assert.AreEqual("Name", descriptor.Names.PostScriptName);
        Assert.AreEqual("Family", descriptor.FontFamily);
        Assert.AreEqual(PdfFontFlags.FixedPitch | PdfFontFlags.Serif | PdfFontFlags.AllCap | PdfFontFlags.SmallCap, descriptor.Flags);
        Assert.IsTrue(descriptor.IsAllCaps);
        Assert.IsTrue(descriptor.IsSmallCaps);
        Assert.IsFalse(descriptor.IsSymbolic);
        Assert.AreEqual(900, descriptor.Ascent);
        Assert.AreEqual(-210, descriptor.Descent);
        Assert.AreEqual(333, descriptor.MissingWidth);
    }

    [TestMethod]
    [Requirement("FR-IMP-180")]
    [DataRow("/Subtype /Type1", typeof(SimpleFont), 0)]
    [DataRow("/Subtype /MMType1", typeof(SimpleFont), 0)]
    [DataRow("/Subtype /TrueType", typeof(SimpleFont), 0)]
    [DataRow("/Subtype /Type3 /FontMatrix [0.01 0 0 0.01 0 0]", typeof(Type3Font), 0)]
    [DataRow("/Subtype /Type0 /Encoding /Identity-H /DescendantFonts [<< /Subtype /CIDFontType2 /BaseFont /Sans >>]", typeof(PowerSharp.Import.Pdf.Fonts.Cid.Type0Font), 0)]
    [DataRow("/Subtype /Type0 /Encoding /Identity-H", typeof(SimpleFont), 1)]
    [DataRow("/Subtype /Type7", typeof(SimpleFont), 1)]
    [DataRow("", typeof(SimpleFont), 1)]
    public void Factory_MakesAFontOfEverySubtype(string entries, Type type, int substitutions)
    {
        using var fonts = new FontTestDocument(new ListFontProvider(new TrueTypeFontWriter { Family = "Sans" }.Map(3, 1, ('A', 1)).Load()), $"<< /Type /Font /BaseFont /Sans {entries} >>");

        PdfFont font = fonts.Get(3);

        Assert.AreEqual(type, font.GetType());
        Assert.AreSame(font, fonts.Get(3));
        Assert.AreEqual(substitutions, fonts.Document.Count("PS3108"));
        Assert.HasCount(substitutions, fonts.Factory.Substitutions);
    }

    [TestMethod]
    public void Factory_GivesASubstitute_ForAMissingFontAndAboveTheLimit()
    {
        using var fonts = new FontTestDocument(null, new PdfImportLimits { MaxFonts = 1 }, ("<< /Type /Font /Subtype /Type1 /BaseFont /One >>", null), ("<< /Type /Font /Subtype /Type1 /BaseFont /Two >>", null));

        PdfFont missing = fonts.Factory.Get(null);
        PdfFont first = fonts.Get(3);
        PdfFont second = fonts.Get(4);

        Assert.AreEqual("One", first.Names.Family);
        Assert.AreSame(missing, second);
        Assert.AreEqual(1, fonts.Document.Count("PS3119"));
        Assert.AreEqual("A", missing.GetGlyph(new('A', 1)).Text);
    }
}
