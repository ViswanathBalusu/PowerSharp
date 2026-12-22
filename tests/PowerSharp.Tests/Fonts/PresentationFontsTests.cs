// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Blobs;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Fonts;

/// <summary>The font data model of a presentation (T12.18.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-391")]
public sealed class PresentationFontsTests
{
    // An EOT header: 36 bytes with the flags at 12 (1 = subset) and the magic number 0x504C at 34.
    private static Blob Eot(byte flags)
    {
        byte[] data = new byte[40];
        data[12] = flags;
        data[34] = 0x4C;
        data[35] = 0x50;
        return new Blob(data);
    }

    [TestMethod]
    public void ANewPresentation_EmbedsNothing()
    {
        using var presentation = Presentation.Create();

        Assert.IsEmpty(presentation.Fonts.EmbeddedFonts);
        Assert.IsFalse(presentation.Fonts.EmbedTrueTypeFonts);
        // The default template declares saveSubsetFonts.
        Assert.AreEqual(FontEmbeddingScope.UsedCharacters, presentation.Fonts.EmbedScope);
        presentation.Settings.SaveSubsetFonts = null;
        Assert.AreEqual(FontEmbeddingScope.AllCharacters, presentation.Fonts.EmbedScope);
        PresentationFonts fonts = presentation.Fonts;
        Assert.AreSame(fonts, presentation.Fonts);
    }

    [TestMethod]
    public void TheEmbeddingSettings_AreThoseOfTheDocument()
    {
        using var presentation = Presentation.Create();

        presentation.Fonts.EmbedTrueTypeFonts = true;
        presentation.Fonts.EmbedScope = FontEmbeddingScope.UsedCharacters;

        Assert.AreEqual(true, presentation.Settings.EmbedTrueTypeFonts);
        Assert.AreEqual(true, presentation.Settings.SaveSubsetFonts);
        Assert.AreEqual(FontEmbeddingScope.UsedCharacters, presentation.Fonts.EmbedScope);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Fonts.EmbedScope = (FontEmbeddingScope)7);
    }

    [TestMethod]
    public void AnEntry_ExposesItsFontStylesFormatAndSubsetFlag()
    {
        using var presentation = Presentation.Create();
        Blob regular = Eot(0);
        Blob bold = Eot(1);

        presentation.Fonts.AttachEmbeddedFont(new EmbeddedFont(new TextFont("Lato", "020F0502020204030204", 34, 0), regular, bold));
        EmbeddedFont font = presentation.Fonts.EmbeddedFonts[0];

        Assert.AreEqual(("Lato", "020F0502020204030204", (byte?)34, (byte?)0), (font.Typeface, font.Panose, font.PitchFamily, font.Charset));
        Assert.AreSame(regular, font.Regular);
        Assert.AreSame(bold, font.Bold);
        Assert.IsNull(font.Italic);
        Assert.IsNull(font.BoldItalic);
        Assert.AreEqual(EmbeddedFontFormat.Eot, font.Format);
        Assert.IsTrue(font.IsSubset);
    }

    [TestMethod]
    [DataRow(new byte[] { 0, 1, 0, 0, 0 }, EmbeddedFontFormat.Sfnt)]
    [DataRow(new byte[] { 0x4F, 0x54, 0x54, 0x4F }, EmbeddedFontFormat.Sfnt)]
    [DataRow(new byte[] { 0x77, 0x4F, 0x46, 0x46 }, EmbeddedFontFormat.Woff)]
    [DataRow(new byte[] { 0x77, 0x4F, 0x46, 0x32 }, EmbeddedFontFormat.Woff2)]
    [DataRow(new byte[] { 1, 2 }, EmbeddedFontFormat.Unknown)]
    public void TheFormat_IsToldFromTheData(byte[] data, EmbeddedFontFormat format)
    {
        var font = new EmbeddedFont(new TextFont("A"), null, italic: new Blob(data));

        Assert.AreEqual(format, font.Format);
        Assert.IsFalse(font.IsSubset);
        Assert.AreEqual(EmbeddedFontFormat.Obfuscated, new EmbeddedFont(new TextFont("A"), new Blob(data), obfuscated: true).Format);
    }

    [TestMethod]
    public void TextSettings_HoldTheKinsokuOfThePresentation()
    {
        using var presentation = Presentation.Create();
        var kinsoku = new KinsokuSettings { Language = "ja-JP", InvalidLineStartChars = ")" };

        presentation.TextSettings.Kinsoku = kinsoku;

        Assert.AreSame(kinsoku, presentation.Kinsoku);
        Assert.AreSame(kinsoku, presentation.TextSettings.Kinsoku);
    }

    private sealed class Blob(byte[] data) : IBlobSource
    {
        public long Length => data.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(data, writable: false);
        }
    }
}
