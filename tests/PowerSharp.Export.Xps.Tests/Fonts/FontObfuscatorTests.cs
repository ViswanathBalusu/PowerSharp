// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Export.Pdf.Tests.Fonts;
using PowerSharp.Export.Xps.Fonts;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Xps.Tests.Fonts;

/// <summary>
/// Tests of the font obfuscation of the XPS exporter (T28.07.02, FR-XPS-069, spec 28 section 6.4): the key made from the GUID, the exclusive or of
/// the first 32 bytes, the inverse, the part name and media type of an obfuscated part, and the plain part of a font that is not obfuscated.
/// </summary>
/// <remarks>
/// <para>
/// The reference vectors come from real packages: two XPS files that the WPF XPS writer of Windows (<c>System.Windows.Xps.Packaging.XpsDocument</c>)
/// made, one with Arial and one with Times New Roman. The 32 obfuscated bytes of the <c>.odttf</c> part, the GUID in its name and the 32 bytes that
/// the font file starts with (the sfnt header and the first two table records, whose <c>GDEF</c> and <c>GPOS</c> tags and offsets are checkable by
/// eye) were read from those packages; in the whole of the second font the <c>head</c> table also had its magic number <c>5F0F3CF5</c> after
/// de-obfuscation. Nothing here is computed by the code under test.
/// </para>
/// <para>
/// The key is the 16 bytes of the GUID text in reverse order. Section 6.4 of the chapter lists the order <c>15, 14, 13, 12, 11, 10, 9, 8, 6, 7, 4,
/// 5, 0, 1, 2, 3</c>, which turns both real fonts into garbage; <see cref="Vectors_OrderOfSection64Text_DoesNotReadRealPackages"/> keeps that
/// finding in the tests.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontObfuscatorTests
{
    private const string FontsFolder = "/Documents/1/Resources/Fonts/";

    // Arial, from a WPF package: Resources/daa6b59f-1a21-49ae-aea1-f5630d6387f2.ODTTF.
    private static readonly Guid s_arialGuid = new("DAA6B59F-1A21-49AE-AEA1-F5630D6387F2");

    private static readonly byte[] s_arialObfuscated = Convert.FromHexString("F286630D63EDA0AEAE4D219AD8F1E39CEA617FC263F17EB6AE492242D8E5E989");

    private static readonly byte[] s_arialPlain = Convert.FromHexString("0001000000180100000400804744454618E61CCF0004DF180000035847504F53");

    // Times New Roman, from a WPF package: Resources/844d94e2-1896-4a71-8bc5-020eee7e97af.ODTTF.
    private static readonly Guid s_timesGuid = new("844D94E2-1896-4A71-8BC5-020EEE7E97AF");

    private static readonly byte[] s_timesObfuscated = Convert.FromHexString("AF967EEE0E1AC48B714E9698A5D008C28B9957CA0E063E63714A9558A5C402D7");

    private static readonly byte[] s_timesPlain = Convert.FromHexString("00010000001801000004008047444546240E29240004FBE80000034047504F53");

    private static XpsFontRegistry Registry(bool obfuscate)
    {
        return new XpsFontRegistry(new XpsPartNames(), obfuscate, null, null, null);
    }

    private static XpsFont Use(XpsFontRegistry registry, byte[] fontBytes)
    {
        FontFace face = FontFace.Load(fontBytes).Single();
        Assert.IsTrue(registry.TryUse(face, XpsFontMode.Subset, [1u, 2u], out XpsFont? font));
        return font;
    }

    // A package with one page and the fonts that the callback writes, read back as a ZIP archive: entry name to content.
    private static Dictionary<string, byte[]> Package(Action<XpsPackageWriter> fonts)
    {
        using var memory = new MemoryStream();
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink())))
        using (var writer = new XpsPackageWriter(memory, XpsVariant.MsXps, scope))
        {
            using (Stream page = writer.BeginPage(1))
            {
                page.Write("<FixedPage/>"u8);
            }

            _ = writer.WritePageRelationships(1, []);
            fonts(writer);
            using (Stream document = writer.BeginFixedDocument())
            {
                document.Write("<FixedDocument/>"u8);
            }

            _ = writer.WriteFixedDocumentRelationships(false, []);
            using (Stream sequence = writer.BeginFixedDocumentSequence())
            {
                sequence.Write("<FixedDocumentSequence/>"u8);
            }

            writer.WritePackageRelationships();
            writer.WriteContentTypes();
            writer.Finish();
        }

        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using var archive = new ZipArchive(new MemoryStream(memory.ToArray()), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            entries[entry.FullName] = copy.ToArray();
        }

        return entries;
    }

    // ---------------------------------------------------------------- the key and the exclusive or

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void GetKey_IsTheBytesOfTheGuidText_InReverse()
    {
        // The text 00112233-4455-6677-8899-AABBCCDDEEFF holds the bytes 00 11 22 ... FF in that order.
        byte[] key = new byte[FontObfuscator.KeyLength];

        FontObfuscator.GetKey(new Guid("00112233-4455-6677-8899-AABBCCDDEEFF"), key);

        CollectionAssert.AreEqual(Convert.FromHexString("FFEEDDCCBBAA99887766554433221100"), key);
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void GetKey_OfTheArialPackage_IsTheNameReversed()
    {
        byte[] key = new byte[FontObfuscator.KeyLength];

        FontObfuscator.GetKey(s_arialGuid, key);

        // The name daa6b59f-1a21-49ae-aea1-f5630d6387f2 read backwards in pairs.
        CollectionAssert.AreEqual(Convert.FromHexString("F287630D63F5A1AEAE49211A9FB5A6DA"), key);
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void Transform_TheArialPackage_GivesTheFontHeader()
    {
        CollectionAssert.AreEqual(s_arialPlain, FontObfuscator.Transform(s_arialObfuscated, s_arialGuid));
        CollectionAssert.AreEqual(s_arialObfuscated, FontObfuscator.Transform(s_arialPlain, s_arialGuid));
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void Transform_TheTimesNewRomanPackage_GivesTheFontHeader()
    {
        CollectionAssert.AreEqual(s_timesPlain, FontObfuscator.Transform(s_timesObfuscated, s_timesGuid));
        CollectionAssert.AreEqual(s_timesObfuscated, FontObfuscator.Transform(s_timesPlain, s_timesGuid));
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void Vectors_OrderOfSection64Text_DoesNotReadRealPackages()
    {
        // The order of the chapter text, applied by hand: it swaps bytes 4 and 5 and bytes 6 and 7 of the reversed key.
        int[] order = [15, 14, 13, 12, 11, 10, 9, 8, 6, 7, 4, 5, 0, 1, 2, 3];
        byte[] text = Convert.FromHexString("844D94E21896" + "4A71" + "8BC5020EEE7E97AF");
        byte[] plain = [.. s_timesObfuscated];
        for (int j = 0; j < 32; j++)
        {
            plain[j] ^= text[order[j % 16]];
        }

        Assert.AreNotEqual(Convert.ToHexString(s_timesPlain), Convert.ToHexString(plain), "The order of the text does not give the header of a real font.");
        Assert.AreEqual(s_timesPlain[7], plain[7], "The first eight key bytes are the same in both orders.");
        Assert.AreNotEqual(s_timesPlain[8], plain[8], "The ninth differs: the text order takes byte 6 of the GUID where the real key takes byte 7.");
    }
    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void Apply_ChangesTheFirst32BytesOnly()
    {
        byte[] font = new byte[100];
        for (int i = 0; i < font.Length; i++)
        {
            font[i] = (byte)(i * 7);
        }

        byte[] original = [.. font];
        FontObfuscator.Apply(font, s_timesGuid);

        // The text of the GUID without dashes, as bytes, reversed: worked out here from the string, not with the code under test.
        byte[] key = Convert.FromHexString(s_timesGuid.ToString("N", System.Globalization.CultureInfo.InvariantCulture));
        Array.Reverse(key);
        for (int i = 0; i < 32; i++)
        {
            Assert.AreEqual((byte)(original[i] ^ key[i % 16]), font[i], "byte " + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        CollectionAssert.AreEqual(original[32..], font[32..], "Everything after byte 31 stays as it was.");
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void Apply_TwiceWithTheSameGuid_RestoresTheFont()
    {
        byte[] font = SyntheticTrueTypeFont.Build();
        byte[] original = [.. font];

        FontObfuscator.Apply(font, s_arialGuid);
        CollectionAssert.AreNotEqual(original[..32], font[..32], "The head of the font changes.");
        FontObfuscator.Apply(font, s_arialGuid);

        CollectionAssert.AreEqual(original, font);
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void Apply_WithAnotherGuid_DoesNotRestoreTheFont()
    {
        byte[] font = SyntheticTrueTypeFont.Build();
        byte[] original = [.. font];

        FontObfuscator.Apply(font, s_arialGuid);
        FontObfuscator.Apply(font, s_timesGuid);

        CollectionAssert.AreNotEqual(original, font);
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void Apply_FontShorterThan32Bytes_ChangesWhatThereIs()
    {
        byte[] font = [1, 2, 3, 4, 5];
        byte[] key = Convert.FromHexString("F287630D63F5A1AEAE49211A9FB5A6DA");

        FontObfuscator.Apply(font, s_arialGuid);

        CollectionAssert.AreEqual(new byte[] { (byte)(1 ^ key[0]), (byte)(2 ^ key[1]), (byte)(3 ^ key[2]), (byte)(4 ^ key[3]), (byte)(5 ^ key[4]) }, font);
        FontObfuscator.Apply([], s_arialGuid);
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void Transform_DoesNotChangeItsSource()
    {
        byte[] plain = SyntheticTrueTypeFont.Build();
        byte[] original = [.. plain];

        byte[] obfuscated = FontObfuscator.Transform(plain, s_timesGuid);

        CollectionAssert.AreEqual(original, plain);
        Assert.HasCount(plain.Length, obfuscated);
        CollectionAssert.AreEqual(plain[32..], obfuscated[32..]);
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void RoundTrip_OfARealFont_ReadsBackAsTheSameFont()
    {
        byte[] plain = SyntheticTrueTypeFont.Build();

        byte[] obfuscated = FontObfuscator.Transform(plain, s_arialGuid);
        CollectionAssert.AreNotEqual(plain[..4], obfuscated[..4], "The sfnt version at the start of the font is hidden.");

        byte[] restored = FontObfuscator.Transform(obfuscated, s_arialGuid);
        CollectionAssert.AreEqual(plain, restored);
        Assert.AreEqual(FontFace.Load(plain).Single().GlyphCount, FontFace.Load(restored).Single().GlyphCount);
    }
    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void GetKey_ShortSpan_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => FontObfuscator.GetKey(s_arialGuid, new byte[15]));
    }

    // ---------------------------------------------------------------- the stream

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void WriteObfuscated_GivesTheSameBytesAsTransform_AndKeepsTheStreamOpen()
    {
        byte[] plain = SyntheticTrueTypeFont.Build();
        using var output = new MemoryStream();

        FontObfuscator.WriteObfuscated(output, plain, s_timesGuid);

        CollectionAssert.AreEqual(FontObfuscator.Transform(plain, s_timesGuid), output.ToArray());
        Assert.IsTrue(output.CanWrite, "The stream is not closed.");
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void WriteObfuscated_ShortAndEmptyFonts()
    {
        using var shorter = new MemoryStream();
        FontObfuscator.WriteObfuscated(shorter, new byte[] { 9, 8, 7 }, s_timesGuid);
        CollectionAssert.AreEqual(FontObfuscator.Transform(new byte[] { 9, 8, 7 }, s_timesGuid), shorter.ToArray());

        using var empty = new MemoryStream();
        FontObfuscator.WriteObfuscated(empty, [], s_timesGuid);
        Assert.AreEqual(0, empty.Length);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => FontObfuscator.WriteObfuscated(null!, [1], s_timesGuid));
    }

    // ---------------------------------------------------------------- the part name

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void TryGetGuid_ReadsTheGuidOfAnObfuscatedPartName()
    {
        Assert.IsTrue(FontObfuscator.TryGetGuid(FontsFolder + "0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf", out Guid upper));
        Assert.AreEqual(new Guid("0a1b2c3d-4e5f-5a6b-8c7d-8e9fa0b1c2d3"), upper);

        Assert.IsTrue(FontObfuscator.TryGetGuid("/x/0a1b2c3d-4e5f-5a6b-8c7d-8e9fa0b1c2d3.ODTTF", out Guid lower), "A lower-case GUID and extension are read.");
        Assert.AreEqual(upper, lower);

        Assert.IsTrue(FontObfuscator.TryGetGuid("0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf", out _), "A name without a folder is read.");
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void TryGetGuid_RefusesNamesWithoutAKey()
    {
        Assert.IsFalse(FontObfuscator.TryGetGuid(FontsFolder + "0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.ttf", out Guid plain), "A plain font has no key.");
        Assert.AreEqual(Guid.Empty, plain);
        Assert.IsFalse(FontObfuscator.TryGetGuid(FontsFolder + "font.odttf", out _));
        Assert.IsFalse(FontObfuscator.TryGetGuid(FontsFolder + "{0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3}.odttf", out _), "Braces are not part of the name.");
        Assert.IsFalse(FontObfuscator.TryGetGuid(FontsFolder + "0A1B2C3D4E5F5A6B8C7D8E9FA0B1C2D3.odttf", out _), "The dashes are required.");
        Assert.IsFalse(FontObfuscator.TryGetGuid(".odttf", out _));
        Assert.IsFalse(FontObfuscator.TryGetGuid(string.Empty, out _));
        Assert.IsFalse(FontObfuscator.TryGetGuid(null, out _));
    }

    // ---------------------------------------------------------------- the part of a package

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void WritePart_ObfuscatedFont_IsAnOdttfPartWithTheObfuscatedBytes()
    {
        XpsFontRegistry registry = Registry(obfuscate: true);
        byte[] source = SyntheticTrueTypeFont.Build();
        XpsFont font = Use(registry, source);
        registry.Seal();
        XpsFontProgram program = registry.Build(font);

        Dictionary<string, byte[]> entries = Package(writer => FontObfuscator.WritePart(writer, font, program));

        string entryName = font.PartName[1..];
        StringAssert.EndsWith(entryName, ".odttf");
        StringAssert.StartsWith(entryName, "Documents/1/Resources/Fonts/");
        Assert.IsTrue(entries.ContainsKey(entryName), "The part is in the package under its name.");
        byte[] stored = entries[entryName];
        Assert.HasCount(program.Bytes.Length, stored);
        CollectionAssert.AreNotEqual(program.Bytes.Span[..32].ToArray(), stored[..32], "The first 32 bytes are obfuscated.");
        CollectionAssert.AreEqual(program.Bytes.Span[32..].ToArray(), stored[32..], "The rest is the plain program.");

        // Read it back the way a consumer does: the GUID from the name, the key from the GUID.
        Assert.IsTrue(FontObfuscator.TryGetGuid(entryName, out Guid named));
        Assert.AreEqual(font.Guid, named);
        CollectionAssert.AreEqual(program.Bytes.ToArray(), FontObfuscator.Transform(stored, named));

        string types = Encoding.UTF8.GetString(entries["[Content_Types].xml"]);
        StringAssert.Contains(types, "<Default Extension=\"odttf\" ContentType=\"application/vnd.ms-package.obfuscated-opentype\"");
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void WritePart_PlainFont_IsATtfPartWithTheProgramAsItIs()
    {
        XpsFontRegistry registry = Registry(obfuscate: false);
        XpsFont font = Use(registry, SyntheticTrueTypeFont.Build());
        registry.Seal();
        XpsFontProgram program = registry.Build(font);

        Dictionary<string, byte[]> entries = Package(writer => FontObfuscator.WritePart(writer, font, program));

        string entryName = font.PartName[1..];
        StringAssert.EndsWith(entryName, ".ttf");
        CollectionAssert.AreEqual(program.Bytes.ToArray(), entries[entryName]);
        string types = Encoding.UTF8.GetString(entries["[Content_Types].xml"]);
        StringAssert.Contains(types, "<Default Extension=\"ttf\" ContentType=\"application/vnd.ms-opentype\"");
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void WritePart_PreviewAndPrintFont_IsObfuscatedWhateverTheOptionSays()
    {
        XpsFontRegistry registry = Registry(obfuscate: false);
        XpsFont font = Use(registry, SyntheticTrueTypeFont.Build("P-Regular", "P", fsType: 0x0004));
        registry.Seal();
        XpsFontProgram program = registry.Build(font);

        Dictionary<string, byte[]> entries = Package(writer => FontObfuscator.WritePart(writer, font, program));

        string entryName = font.PartName[1..];
        StringAssert.EndsWith(entryName, ".odttf");
        CollectionAssert.AreEqual(FontObfuscator.Transform(program.Bytes.Span, font.Guid), entries[entryName]);
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void WritePart_BeforeTheRegistryIsSealed_Throws()
    {
        XpsFontRegistry registry = Registry(obfuscate: true);
        XpsFont font = Use(registry, SyntheticTrueTypeFont.Build());

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => Package(writer => FontObfuscator.WritePart(writer, font, default)));
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void WritePart_NameThatDoesNotCarryTheGuid_Throws()
    {
        XpsFontRegistry registry = Registry(obfuscate: true);
        XpsFont font = Use(registry, SyntheticTrueTypeFont.Build());
        registry.Seal();
        XpsFontProgram program = registry.Build(font);
        font.Name(FontsFolder + "0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf", s_arialGuid);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => Package(writer => FontObfuscator.WritePart(writer, font, program)));
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    public void WritePart_NullArguments_Throw()
    {
        XpsFontRegistry registry = Registry(obfuscate: true);
        XpsFont font = Use(registry, SyntheticTrueTypeFont.Build());
        registry.Seal();
        XpsFontProgram program = registry.Build(font);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => Package(writer => FontObfuscator.WritePart(null!, font, program)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => Package(writer => FontObfuscator.WritePart(writer, null!, program)));
    }
}
