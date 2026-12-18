// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>
/// Tests of the font descriptors (T27.09.04, FR-PDF-188): the flags, the box, the angle, the ascent, the descent, the cap height and
/// <c>StemV</c> of Latin, CJK and symbol faces, as the dictionary that the exporter writes.
/// </summary>
/// <remarks>
/// <para>
/// The faces are written byte by byte by <see cref="SyntheticTrueTypeFont"/>, with the tables patched where a test needs a value that the
/// writer does not offer (the PANOSE bytes, <c>isFixedPitch</c>, the box of <c>head</c>). Every expected number is worked out by hand from the
/// numbers of the font and the rules of section 6.9: ascent 800 and descent -200 are the <c>hhea</c> values of the synthetic font in font units.
/// </para>
/// <para>
/// The 2,048-unit CJK face checks the scaling: 800 * 1000 / 2048 = 390.625 gives 391, -200 * 1000 / 2048 = -97.66 gives -98, the box (60, -240, 1940,
/// 1760) gives (29.3, -117.2, 947.3, 859.4) which is widened to (29, -118, 948, 860), and with no <c>sCapHeight</c> the cap height is 70% of 391 = 273.7, 274.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class FontDescriptorBuilderTests
{
    // Offsets of the fields that the tests patch.
    private const int Os2Panose = 32;
    private const int HeadBox = 36;
    private const int HheaDescender = 6;
    private const int PostIsFixedPitch = 12;

    private static FontFace Load(byte[] font)
    {
        IReadOnlyList<FontFace> faces = FontFace.Load(font);
        Assert.HasCount(1, faces);
        return faces[0];
    }

    // A copy of the font with bytes replaced inside a table.
    private static byte[] Patched(byte[] font, string tag, int offset, params byte[] bytes)
    {
        byte[] copy = (byte[])font.Clone();
        int count = BinaryPrimitives.ReadUInt16BigEndian(copy.AsSpan(4));
        for (int i = 0; i < count; i++)
        {
            Span<byte> entry = copy.AsSpan(12 + (16 * i), 16);
            if (Encoding.ASCII.GetString(entry[..4]) == tag)
            {
                bytes.CopyTo(copy, (int)BinaryPrimitives.ReadUInt32BigEndian(entry[8..]) + offset);
                return copy;
            }
        }

        throw new InvalidOperationException("No table " + tag);
    }

    private static string Render(string name, FontDescriptorValues values, string? fontFileKey = null, int fontFile = 0, bool openDictionary = false)
    {
        using MemoryStream stream = new();
        PdfObjectWriter objects = new(new CountingOutput(stream));
        PdfValueWriter writer = objects.BeginObject(1);
        if (openDictionary)
        {
            writer.BeginDictionary();
            FontDescriptorBuilder.WriteEntries(writer, name, values, fontFileKey is null ? default : Encoding.ASCII.GetBytes(fontFileKey), fontFile);
            writer.WriteName("Extra"u8);
            writer.WriteInteger(7);
            writer.EndDictionary();
        }
        else
        {
            FontDescriptorBuilder.Write(writer, name, values, fontFileKey is null ? default : Encoding.ASCII.GetBytes(fontFileKey), fontFile);
        }

        objects.EndObject();
        objects.Output.Flush();
        string body = Encoding.Latin1.GetString(stream.ToArray());
        string spaced = DelimiterPattern().Replace(body, " $0 ");
        string flat = string.Join(' ', spaced.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));
        int start = flat.IndexOf("<< ", StringComparison.Ordinal) + 3;
        return flat[start..flat.LastIndexOf(" >>", StringComparison.Ordinal)];
    }

    [GeneratedRegex("<<|>>|\\[|\\]|/", RegexOptions.CultureInvariant)]
    private static partial Regex DelimiterPattern();

    // ------------------------------------------------------------------ StemV

    [TestMethod]
    [Requirement("FR-PDF-188")]
    [DataRow(1, 50)]
    [DataRow(100, 50)]
    [DataRow(149, 50)]
    [DataRow(150, 60)]
    [DataRow(200, 60)]
    [DataRow(300, 70)]
    [DataRow(400, 80)]
    [DataRow(449, 80)]
    [DataRow(450, 100)]
    [DataRow(500, 100)]
    [DataRow(600, 120)]
    [DataRow(700, 140)]
    [DataRow(800, 160)]
    [DataRow(900, 180)]
    [DataRow(1000, 180)]
    public void StemV_IsTheTableEntryOfTheNearestWeightClass(int weightClass, int expected)
    {
        Assert.AreEqual(expected, FontDescriptorBuilder.GetStemV(weightClass));
    }

    // ------------------------------------------------------------------ goldens

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void Latin_SansRegular_HasTheSymbolicFlagOnly()
    {
        // hhea 800 and -200, OS/2 cap height 700, sans class, weight 400, head box (0, 0, 900, 750).
        FontFace face = Load(SyntheticTrueTypeFont.Build());

        string text = Render("Synth-Regular", FontDescriptorBuilder.Describe(face, default), "FontFile2", 9);

        Assert.AreEqual(
            "/ Type / FontDescriptor / FontName / Synth-Regular / Flags 4 / FontBBox [ 0 0 900 750 ] / ItalicAngle 0 / Ascent 800 / Descent -200 / CapHeight 700 / StemV 80 / FontFile2 9 0 R",
            text);
    }

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void Latin_BoldItalicSerifFixedPitch_HasAllTheFlags_TheTableStemV_AndTheDefaultCapHeight()
    {
        // Flags 4 + 1 + 2 + 64 = 71; the angle is that of post; weight 700 gives StemV 140; no sCapHeight, so 70% of 800 = 560.
        byte[] font = SyntheticTrueTypeFont.Build("Serif-BoldItalic", "Serif", weight: 700, italicAngle: -12, capHeight: 0, serifClass: 2);
        FontFace face = Load(Patched(font, "post", PostIsFixedPitch, 0, 0, 0, 1));

        string text = Render("Serif-BoldItalic", FontDescriptorBuilder.Describe(face, default), "FontFile3", 12);

        Assert.AreEqual(
            "/ Type / FontDescriptor / FontName / Serif-BoldItalic / Flags 71 / FontBBox [ 0 0 900 750 ] / ItalicAngle -12 / Ascent 800 / Descent -200 / CapHeight 560 / StemV 140 / FontFile3 12 0 R",
            text);
    }

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void Cjk_FaceOf2048Units_IsScaledToThousandthsOfAnEm()
    {
        SyntheticGlyph[] glyphs = [.. Enumerable.Range(0, 3).Select(static _ => new SyntheticGlyph(2048, [SyntheticTrueTypeFont.Square(60, -240, 1940, 1760)]))];
        byte[] font = SyntheticTrueTypeFont.Build("Cjk-Light", "Cjk", weight: 300, capHeight: 0, serifClass: 0, glyphs: glyphs, unitsPerEm: 2048);
        FontFace face = Load(font);

        string text = Render("Cjk-Light", FontDescriptorBuilder.Describe(face, default), "FontFile3", 5);

        Assert.AreEqual(
            "/ Type / FontDescriptor / FontName / Cjk-Light / Flags 4 / FontBBox [ 29 -118 948 860 ] / ItalicAngle 0 / Ascent 391 / Descent -98 / CapHeight 274 / StemV 70 / FontFile3 5 0 R",
            text);
    }

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void Symbol_Face_IsNotSerif_WhateverItsPanoseSays()
    {
        // sFamilyClass 12 is the symbolic class: PANOSE family type 5 (Latin symbol) with a serif style byte of 4 is not consulted.
        byte[] font = SyntheticTrueTypeFont.Build("Symbolish", "Symbolish", serifClass: 12);
        FontFace face = Load(Patched(font, "OS/2", Os2Panose, 5, 4));

        string text = Render("Symbolish", FontDescriptorBuilder.Describe(face, default), "FontFile2", 6);

        Assert.AreEqual(
            "/ Type / FontDescriptor / FontName / Symbolish / Flags 4 / FontBBox [ 0 0 900 750 ] / ItalicAngle 0 / Ascent 800 / Descent -200 / CapHeight 700 / StemV 80 / FontFile2 6 0 R",
            text);
    }

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void SimpleFont_HasTheNonsymbolicFlagInPlaceOfTheSymbolicOne()
    {
        FontFace face = Load(SyntheticTrueTypeFont.Build());

        Assert.AreEqual(32, FontDescriptorBuilder.Describe(face, default, symbolic: false).Flags);
        Assert.AreEqual(4, FontDescriptorBuilder.Describe(face, default, symbolic: true).Flags);
    }

    // ------------------------------------------------------------------ flags

    [TestMethod]
    [Requirement("FR-PDF-188")]
    [DataRow(0, 4)]
    [DataRow(1, 6)]
    [DataRow(2, 6)]
    [DataRow(3, 6)]
    [DataRow(4, 6)]
    [DataRow(5, 6)]
    [DataRow(6, 4)]
    [DataRow(7, 6)]
    [DataRow(8, 4)]
    [DataRow(9, 4)]
    [DataRow(10, 4)]
    [DataRow(12, 4)]
    public void SerifFlag_FollowsTheClassOfSFamilyClass(int familyClass, int expectedFlags)
    {
        FontFace face = Load(SyntheticTrueTypeFont.Build(serifClass: familyClass));

        Assert.AreEqual(expectedFlags, FontDescriptorBuilder.Describe(face, default).Flags);
    }

    [TestMethod]
    [Requirement("FR-PDF-188")]
    [DataRow(2, 2, 6)]
    [DataRow(2, 4, 6)]
    [DataRow(2, 10, 6)]
    [DataRow(2, 1, 4)]
    [DataRow(2, 11, 4)]
    [DataRow(2, 14, 4)]
    [DataRow(5, 4, 4)]
    [DataRow(0, 0, 4)]
    public void SerifFlag_OfAnUnclassifiedFace_FollowsThePanoseSerifStyle(int familyType, int serifStyle, int expectedFlags)
    {
        // Class 0 classifies nothing; PANOSE family type 2 (Latin text) has the serif styles 2 to 10.
        FontFace face = Load(Patched(SyntheticTrueTypeFont.Build(serifClass: 0), "OS/2", Os2Panose, (byte)familyType, (byte)serifStyle));

        Assert.AreEqual(expectedFlags, FontDescriptorBuilder.Describe(face, default).Flags);
    }

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void SerifFlag_ClassOfSFamilyClassWinsOverPanose()
    {
        // Class 8 (sans) with a PANOSE serif style of 4: sans.
        FontFace face = Load(Patched(SyntheticTrueTypeFont.Build(serifClass: 8), "OS/2", Os2Panose, 2, 4));

        Assert.AreEqual(4, FontDescriptorBuilder.Describe(face, default).Flags);
    }

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void ItalicFlag_ComesFromTheFaceOrFromANonZeroAngle()
    {
        // A face that says italic (head and OS/2 bits, and the angle of post).
        Assert.AreEqual(4 | FontDescriptorBuilder.ItalicFlag, FontDescriptorBuilder.Describe(Load(SyntheticTrueTypeFont.Build(italicAngle: -9)), default).Flags);

        // An upright face that has an angle in post only.
        FontFace upright = Load(SyntheticTrueTypeFont.Build());
        FontFace angled = Load(Patched(SyntheticTrueTypeFont.Build(), "post", 4, 0xFF, 0xF4, 0, 0));
        Assert.AreEqual(4, FontDescriptorBuilder.Describe(upright, default).Flags);
        Assert.AreEqual(4 | FontDescriptorBuilder.ItalicFlag, FontDescriptorBuilder.Describe(angled, default).Flags);
        Assert.AreEqual(-12.0, FontDescriptorBuilder.Describe(angled, default).ItalicAngle);
    }

    // ------------------------------------------------------------------ metrics

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void CapHeight_IsTheValueOfOs2_WhenTheTableHasOne()
    {
        FontFace face = Load(SyntheticTrueTypeFont.Build(capHeight: 650));

        Assert.AreEqual(650, FontDescriptorBuilder.Describe(face, default).CapHeight);
    }

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void CapHeight_IsSeventyPercentOfTheAscent_WhenOs2HasNone()
    {
        // 800 * 0.7 = 560.
        FontFace face = Load(SyntheticTrueTypeFont.Build(capHeight: 0));

        Assert.AreEqual(560, FontDescriptorBuilder.Describe(face, default).CapHeight);
    }

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void Box_OfHead_IsReplacedByTheEmBox_WhenItIsEmptyOrInverted()
    {
        byte[] font = SyntheticTrueTypeFont.Build();
        byte[] empty = Patched(font, "head", HeadBox, 0, 0, 0, 0, 0, 0, 0, 0);
        byte[] inverted = Patched(font, "head", HeadBox, 0x03, 0xE8, 0, 0, 0, 0, 0, 0);

        FontDescriptorValues emptyBox = FontDescriptorBuilder.Describe(Load(empty), default);
        FontDescriptorValues invertedBox = FontDescriptorBuilder.Describe(Load(inverted), default);

        Assert.AreEqual((0, -200, 1000, 800), (emptyBox.XMin, emptyBox.YMin, emptyBox.XMax, emptyBox.YMax));
        Assert.AreEqual((0, -200, 1000, 800), (invertedBox.XMin, invertedBox.YMin, invertedBox.XMax, invertedBox.YMax));
    }

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void Descent_IsNeverPositive()
    {
        // hhea descender patched to +200.
        FontFace face = Load(Patched(SyntheticTrueTypeFont.Build(), "hhea", HheaDescender, 0, 200));

        Assert.AreEqual(0, FontDescriptorBuilder.Describe(face, default).Descent);
    }

    // ------------------------------------------------------------------ writing

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void Write_WithoutAFontFile_HasNoFontFileKey()
    {
        FontFace face = Load(SyntheticTrueTypeFont.Build());

        string text = Render("Synth-Regular", FontDescriptorBuilder.Describe(face, default, symbolic: false));

        Assert.AreEqual(
            "/ Type / FontDescriptor / FontName / Synth-Regular / Flags 32 / FontBBox [ 0 0 900 750 ] / ItalicAngle 0 / Ascent 800 / Descent -200 / CapHeight 700 / StemV 80",
            text);
    }

    [TestMethod]
    [Requirement("FR-PDF-188")]
    public void WriteEntries_LeavesTheDictionaryOpenForFurtherEntries()
    {
        FontFace face = Load(SyntheticTrueTypeFont.Build());

        string text = Render("Synth-Regular", FontDescriptorBuilder.Describe(face, default), "FontFile2", 9, openDictionary: true);

        StringAssert.EndsWith(text, "/ StemV 80 / FontFile2 9 0 R / Extra 7");
    }
}
