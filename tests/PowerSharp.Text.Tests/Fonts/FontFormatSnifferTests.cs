// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Tests.Embedding;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// The format sniffer (T12.06.06, SR-LYT-005, FR-LYT-029): signatures read from the bundled fonts, the files of every codec,
/// obfuscated parts, data that is none of these, and the promise that data detected as WOFF, WOFF 2.0 or EOT loads through
/// <see cref="FontFace.Load(ReadOnlyMemory{byte}, FontLoadOptions?)"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontFormatSnifferTests
{
    private const string NotoSans = "Noto Sans";
    private const string Hebrew = "Noto Sans Hebrew";
    private const string Thai = "Noto Sans Thai";
    private const string Cjk = "Noto Sans CJK SC";
    private const string ObfuscatedType = "application/vnd.openxmlformats-officedocument.obfuscatedFont";
    private const string PartName = "/Resources/Fonts/01234567-89AB-CDEF-FEDC-BA9876543210.odttf";

    private static readonly Guid s_key = new("01234567-89AB-CDEF-FEDC-BA9876543210");

    [TestMethod]
    [Requirement("SR-LYT-005")]
    public void Detect_Sfnt_ByItsSignature()
    {
        byte[] trueType = TestFontFiles.Get(NotoSans).ReadAllBytes();
        byte[] cff = TestFontFiles.Get(Cjk).ReadAllBytes();
        byte[] collection = Woff2Codec.Decode(Woff2TestEncoder.EncodeCollection([
            Woff2TestEncoder.ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes()),
            Woff2TestEncoder.ReadTables(TestFontFiles.Get(Thai).ReadAllBytes()),
        ]));

        Assert.AreEqual(FontDataFormat.TrueType, FontFormatSniffer.Detect(trueType));
        Assert.AreEqual(FontDataFormat.OpenTypeCff, FontFormatSniffer.Detect(cff));
        Assert.AreEqual(FontDataFormat.Collection, FontFormatSniffer.Detect(collection));

        byte[] apple = (byte[])trueType.Clone();
        "true"u8.CopyTo(apple);
        Assert.AreEqual(FontDataFormat.TrueType, FontFormatSniffer.Detect(apple), "The Apple signature 'true' is TrueType.");
    }

    [TestMethod]
    [Requirement("SR-LYT-005")]
    [Requirement("FR-LYT-029")]
    public void Detect_ContainersOfTheCodecs()
    {
        byte[] sfnt = TestFontFiles.Get(Thai).ReadAllBytes();

        Assert.AreEqual(FontDataFormat.Woff, FontFormatSniffer.Detect(WoffCodec.Encode(sfnt)));
        Assert.AreEqual(FontDataFormat.Woff2, FontFormatSniffer.Detect(Woff2Codec.Encode(sfnt, new Woff2EncodeOptions { Quality = 1 })));
        Assert.AreEqual(FontDataFormat.Eot, FontFormatSniffer.Detect(EotCodec.Encode(sfnt)));
    }

    [TestMethod]
    [Requirement("SR-LYT-005")]
    public void Detect_Eot_ByTheMagicNumberAtOffset34_AlsoWhenCompressedOrObfuscated()
    {
        byte[] eot = EotCodec.Encode(TestFontFiles.Get(Hebrew).ReadAllBytes());
        BinaryPrimitives.WriteUInt32LittleEndian(eot.AsSpan(12), 0x10000004);

        Assert.AreEqual(FontDataFormat.Eot, FontFormatSniffer.Detect(eot), "The flags do not matter, the magic number does.");
        Assert.AreEqual(FontDataFormat.Eot, FontFormatSniffer.Detect(eot.AsSpan(0, 36)), "36 bytes are enough.");
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect(eot.AsSpan(0, 35)), "The magic number is not complete.");

        eot[34] = 0x50;
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect(eot), "Without 0x504C at offset 34 it is not EOT.");
    }

    [TestMethod]
    [Requirement("SR-LYT-005")]
    public void Detect_SfntWithTheEotMagicInsideItsDirectory_IsStillSfnt()
    {
        byte[] data = new byte[64];
        data[1] = 1;
        data[34] = 0x4C;
        data[35] = 0x50;

        Assert.AreEqual(FontDataFormat.TrueType, FontFormatSniffer.Detect(data));
    }

    [TestMethod]
    [Requirement("SR-LYT-005")]
    public void Detect_DataThatIsNoFont_IsUnknown()
    {
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect([]));
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect(new byte[] { 0, 1, 0 }));
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect(new byte[200]));
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect("%!PS-AdobeFont-1.0: Sample 1.0"u8));
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect("STARTFONT 2.1\nFONT sample\n"u8));
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect("\u0089PNG\r\n\u001a\n and then some more bytes to pass 36"u8));
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect(Encoding.UTF8.GetBytes("<html>not a font at all, just text</html>")));
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect("wOF"u8), "Three bytes of a signature are not a signature.");
    }

    // ------------------------------------------------------------------ obfuscated parts

    [TestMethod]
    [Requirement("SR-LYT-005")]
    [Requirement("SR-LYT-015")]
    [DataRow(NotoSans, FontDataFormat.Obfuscated)]
    [DataRow(Cjk, FontDataFormat.Obfuscated)]
    public void Detect_ObfuscatedPart_NeedsTheContentTypeAndAGuidName(string family, FontDataFormat expected)
    {
        byte[] data = TestFontFiles.Get(family).ReadAllBytes();
        OdttfObfuscation.Apply(data, s_key);

        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect(data), "The content alone does not show it.");
        Assert.AreEqual(expected, FontFormatSniffer.Detect(data, ObfuscatedType, PartName));
        Assert.AreEqual(expected, FontFormatSniffer.Detect(data, "Application/Vnd.OpenXmlFormats-OfficeDocument.ObfuscatedFont; charset=x", PartName), "Case and parameters of the content type do not matter.");
        Assert.AreEqual(expected, FontFormatSniffer.Detect(data, ObfuscatedType, "{01234567-89ab-cdef-fedc-ba9876543210}.odttf"));
    }

    [TestMethod]
    [Requirement("SR-LYT-005")]
    public void Detect_ObfuscatedPart_ThatIsMissingARule_IsUnknown()
    {
        byte[] data = TestFontFiles.Get(NotoSans).ReadAllBytes();
        OdttfObfuscation.Apply(data, s_key);

        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect(data, null, PartName), "No content type.");
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect(data, "application/x-fontdata", PartName), "Another content type.");
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect(data, ObfuscatedType, null), "No part name.");
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect(data, ObfuscatedType, "/word/fonts/font1.odttf"), "The name has no GUID.");
        Assert.AreEqual(
            FontDataFormat.Unknown,
            FontFormatSniffer.Detect(data, ObfuscatedType, "/Resources/Fonts/01234567-89AB-CDEF-FEDC-BA9876543211.odttf"),
            "The GUID of the name is not the key of the data.");
    }

    [TestMethod]
    [Requirement("SR-LYT-005")]
    public void Detect_ObfuscatedContentType_WithPlainOrUndecodableData()
    {
        byte[] plain = TestFontFiles.Get(NotoSans).ReadAllBytes();

        Assert.AreEqual(FontDataFormat.TrueType, FontFormatSniffer.Detect(plain, ObfuscatedType, PartName), "A font that was not obfuscated is what it is.");
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect(new byte[100], ObfuscatedType, PartName));
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect([], ObfuscatedType, PartName));
        Assert.AreEqual(FontDataFormat.Unknown, FontFormatSniffer.Detect(new byte[3], ObfuscatedType, PartName));
    }

    [TestMethod]
    [Requirement("SR-LYT-005")]
    public void Detect_ObfuscatedFontShorterThan32Bytes_IsStillRecognizedFromItsSignature()
    {
        byte[] data = [0x00, 0x01, 0x00, 0x00, 0x00, 0x00];
        OdttfObfuscation.Apply(data, s_key);

        Assert.AreEqual(FontDataFormat.Obfuscated, FontFormatSniffer.Detect(data, ObfuscatedType, PartName));
    }

    [TestMethod]
    [Requirement("SR-LYT-004")]
    [DataRow(ObfuscatedType, true)]
    [DataRow("APPLICATION/VND.OPENXMLFORMATS-OFFICEDOCUMENT.OBFUSCATEDFONT", true)]
    [DataRow(" " + ObfuscatedType + " ; q=1", true)]
    [DataRow("application/x-fontdata", false)]
    [DataRow("application/vnd.openxmlformats-officedocument.obfuscatedFontX", false)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void IsObfuscatedContentType_ComparesTheTypeOnly(string? contentType, bool expected)
    {
        Assert.AreEqual(expected, FontFormatSniffer.IsObfuscatedContentType(contentType));
    }

    // ------------------------------------------------------------------ FR-LYT-029: what is detected loads

    [TestMethod]
    [Requirement("FR-LYT-029")]
    [DataRow(FontDataFormat.Woff)]
    [DataRow(FontDataFormat.Woff2)]
    [DataRow(FontDataFormat.Eot)]
    public void DecodedFormats_LoadLikeTheSfntTheyHold(FontDataFormat format)
    {
        byte[] sfnt = TestFontFiles.Get(Thai).ReadAllBytes();
        byte[] container = format switch
        {
            FontDataFormat.Woff => WoffCodec.Encode(sfnt),
            FontDataFormat.Woff2 => Woff2Codec.Encode(sfnt, new Woff2EncodeOptions { Quality = 1 }),
            _ => EotCodec.Encode(sfnt),
        };
        var sink = new CollectingDiagnosticsSink();

        Assert.AreEqual(format, FontFormatSniffer.Detect(container));
        IReadOnlyList<FontFace> faces = FontFace.Load(container, new FontLoadOptions { Diagnostics = sink, SourceName = "font." + format });

        Assert.HasCount(1, faces);
        FontFace reference = FontFace.Load(sfnt)[0];
        Assert.AreEqual(reference.FullName, faces[0].FullName);
        Assert.AreEqual(reference.GlyphCount, faces[0].GlyphCount);
        Assert.AreEqual(reference.UnitsPerEm, faces[0].UnitsPerEm);
        Assert.AreEqual(0, sink.Diagnostics.Count, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
    }

    [TestMethod]
    [Requirement("FR-LYT-029")]
    public void ObfuscatedFont_LoadsAfterTheObfuscationIsUndone()
    {
        byte[] sfnt = TestFontFiles.Get(Hebrew).ReadAllBytes();
        byte[] part = (byte[])sfnt.Clone();
        OdttfObfuscation.Apply(part, s_key);
        Assert.AreEqual(FontDataFormat.Obfuscated, FontFormatSniffer.Detect(part, ObfuscatedType, PartName));
        Assert.IsTrue(OdttfObfuscation.TryGetKey(PartName, out Guid key));

        OdttfObfuscation.Apply(part, key);

        CollectionAssert.AreEqual(sfnt, part);
        Assert.AreEqual(FontFace.Load(sfnt)[0].FullName, FontFace.Load(part)[0].FullName);
    }
}
