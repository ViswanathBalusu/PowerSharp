// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Export.Pdf.Tests.Fonts;
using PowerSharp.Export.Xps.Fonts;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;
using XpsPartNames = PowerSharp.Export.Xps.Writer.XpsPartNames;

namespace PowerSharp.Export.Xps.Tests.Fonts;

/// <summary>
/// Tests of the font registry of the XPS exporter (T28.07.01, FR-XPS-068, FR-XPS-072, FR-XPS-073, FR-XPS-077): fonts are interned per face and mode,
/// subset with glyph IDs kept or embedded in full, CFF stays OpenType CFF, collections and variable faces are reduced to the face or instance that is
/// used, the parts are named by name-based UUIDs, and a failed subset becomes the complete face with PS2810.
/// </summary>
/// <remarks>
/// <para>
/// The faces are <see cref="SyntheticTrueTypeFont"/> (TrueType, whole glyph set known by construction, optional <c>wght</c> axis) and
/// <see cref="VariableCff2TestFont"/> (<c>CFF2</c> outlines), shared with the tests of the PDF exporter. The expected GUIDs are worked out here with a
/// separate SHA-1 implementation from the bytes that section 6.4 and RFC 9562 define; every program is read back as a font and its outlines are
/// compared with the outlines of the source face.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsFontRegistryTests
{
    private const string FontsFolder = "/Documents/1/Resources/Fonts/";
    private const int One = VariationCoordinates.One;

    private static readonly VariationCoordinates s_halfWeight = VariationCoordinates.FromNormalized([One / 2]);
    private static readonly VariationCoordinates s_fullWeight = VariationCoordinates.FromNormalized([One]);

    private static FontFace Face(byte[]? bytes = null)
    {
        return FontFace.Load(bytes ?? SyntheticTrueTypeFont.Build()).Single();
    }

    private static XpsFontRegistry Registry(bool obfuscate = true, RecordingDiagnosticsSink? sink = null, Func<FontFace, SubsetRequest, FontSubset>? subsetter = null, Func<FontFace, VariationCoordinates, FontFace>? instancer = null)
    {
        return new XpsFontRegistry(new XpsPartNames(), obfuscate, sink is null ? null : new DiagnosticsReporter(sink), subsetter, instancer);
    }

    private static XpsFont Use(XpsFontRegistry registry, IFontFaceRef face, XpsFontMode mode, VariationCoordinates variation = default, params uint[] glyphs)
    {
        Assert.IsTrue(registry.TryUse(face, mode, glyphs, out XpsFont? font, variation), "The face can be embedded.");
        return font;
    }

    // Reads a program back and forces every table to be read, so that a wrong checksum or table fault is reported.
    private static FontFace ReadBack(ReadOnlyMemory<byte> program, RecordingDiagnosticsSink sink)
    {
        FontFace face = FontFace.Load(program.ToArray(), new FontLoadOptions { Diagnostics = sink }).Single();
        for (int glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            _ = face.GetOutline((ushort)glyph);
            _ = face.GetGlyphMetrics((ushort)glyph);
        }

        return face;
    }

    private static void AssertSameOutline(FontFace source, VariationCoordinates coordinates, FontFace embedded, ushort glyph)
    {
        Path expected = source.GetOutline(glyph, coordinates).Path;
        Path actual = embedded.GetOutline(glyph).Path;
        string label = "glyph " + glyph.ToString(CultureInfo.InvariantCulture);
        CollectionAssert.AreEqual(expected.Verbs.ToArray(), actual.Verbs.ToArray(), label);
        System.Numerics.Vector2[] expectedPoints = expected.Points.ToArray();
        System.Numerics.Vector2[] actualPoints = actual.Points.ToArray();
        Assert.HasCount(expectedPoints.Length, actualPoints, label);
        for (int i = 0; i < expectedPoints.Length; i++)
        {
            Assert.AreEqual(expectedPoints[i].X, actualPoints[i].X, 0.5, label + " point " + i.ToString(CultureInfo.InvariantCulture) + " x");
            Assert.AreEqual(expectedPoints[i].Y, actualPoints[i].Y, 0.5, label + " point " + i.ToString(CultureInfo.InvariantCulture) + " y");
        }
    }

    private static void AssertStatic(FontFace program)
    {
        Assert.IsEmpty(program.Axes);
        foreach (string tag in new[] { "fvar", "gvar", "avar", "HVAR", "MVAR", "CFF2" })
        {
            Assert.IsTrue(program.GetTable(OpenTypeTag.Create(tag)).IsEmpty, tag);
        }
    }

    // The CFF2 test font has fsType 0x0104 (preview and print, no subsetting). This copy has fsType 0, with the checksum of the OS/2 table in the directory
    // worked out again, so that the font is free to be subset.
    private static byte[] FreeCff2Font()
    {
        byte[] font = VariableCff2TestFont.Build();
        int tables = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int i = 0; i < tables; i++)
        {
            Span<byte> entry = font.AsSpan(12 + (16 * i), 16);
            if (Encoding.ASCII.GetString(entry[..4]) != "OS/2")
            {
                continue;
            }

            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(entry[8..]);
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(entry[12..]);
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(offset + 8), 0);
            uint sum = 0;
            for (int p = 0; p < length; p += 4)
            {
                uint word = 0;
                for (int k = 0; k < 4; k++)
                {
                    word = (word << 8) | (p + k < length ? font[offset + p + k] : (uint)0);
                }

                sum += word;
            }

            BinaryPrimitives.WriteUInt32BigEndian(entry[4..], sum);
            return font;
        }

        throw new AssertFailedException("The test font has no OS/2 table.");
    }

    // RFC 9562 version 5 computed here: SHA-1 of the 16 namespace bytes (network order) and the name, version and variant bits set.
    private static Guid Uuid5(Guid namespaceId, byte[] name)
    {
        byte[] ns = Convert.FromHexString(namespaceId.ToString("N", CultureInfo.InvariantCulture));
#pragma warning disable CA5350 // RFC 9562 defines UUID version 5 as SHA-1 based; this is an identifier, not a security control.
        byte[] hash = SHA1.HashData([.. ns, .. name]);
#pragma warning restore CA5350
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }

    // The namespace of the font names: version 5 of "xps.powersharp.dev" in the DNS namespace.
    private static Guid FontNamespace()
    {
        return Uuid5(new Guid("6ba7b810-9dad-11d1-80b4-00c04fd430c8"), Encoding.ASCII.GetBytes("xps.powersharp.dev"));
    }

    // The bytes of section 6.4 of the spec for a font name: content hash (32), face index (4), number of coordinates (2) and coordinates (4 each),
    // number of glyphs (4) and glyph IDs (2 each), and the attempt (4), all big-endian.
    private static byte[] NameBytes(byte[] contentHash, int faceIndex, int[] coordinates, ushort[] glyphs)
    {
        List<byte> bytes = [.. contentHash];
        void Add(Action<Span<byte>> write, int length)
        {
            byte[] buffer = new byte[length];
            write(buffer);
            bytes.AddRange(buffer);
        }

        Add(b => BinaryPrimitives.WriteInt32BigEndian(b, faceIndex), 4);
        Add(b => BinaryPrimitives.WriteUInt16BigEndian(b, (ushort)coordinates.Length), 2);
        foreach (int coordinate in coordinates)
        {
            Add(b => BinaryPrimitives.WriteInt32BigEndian(b, coordinate), 4);
        }

        Add(b => BinaryPrimitives.WriteInt32BigEndian(b, glyphs.Length), 4);
        foreach (ushort glyph in glyphs)
        {
            Add(b => BinaryPrimitives.WriteUInt16BigEndian(b, glyph), 2);
        }

        Add(b => BinaryPrimitives.WriteInt32BigEndian(b, 0), 4);
        return [.. bytes];
    }

    private static string PartNameOf(Guid guid, string extension)
    {
        return FontsFolder + guid.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant() + extension;
    }

    private sealed class UnreadableFace : IFontFaceRef
    {
        public FontFaceIdentity Identity { get; } = FontFaceIdentity.ForProgram("Broken", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, FontProgram.Create(FontProgramFormat.TrueType, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));

        public int UnitsPerEm => 1000;

        public int GlyphCount => 10;

        public FontFaceMetrics Metrics => throw new NotSupportedException();

        public FontProgram Program { get; } = FontProgram.Create(FontProgramFormat.TrueType, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        public Path GetOutline(uint glyphId)
        {
            throw new NotSupportedException();
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            throw new NotSupportedException();
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            throw new NotSupportedException();
        }
    }

    // ------------------------------------------------------------------ interning

    [TestMethod]
    [Requirement("FR-XPS-068")]
    public void Use_EqualFaces_AreOneFont_AndTheGlyphsAreMerged()
    {
        XpsFontRegistry registry = Registry();
        FontFace first = Face();
        FontFace second = Face();

        XpsFont a = Use(registry, first, XpsFontMode.Subset, default, 1, 3);
        XpsFont b = Use(registry, second, XpsFontMode.Subset, default, 3, 4);

        Assert.AreNotSame(first, second);
        Assert.AreSame(a, b);
        Assert.AreEqual(1, registry.FontCount);
        Assert.AreEqual(0, a.Index);
        CollectionAssert.AreEqual(new ushort[] { 1, 3, 4 }, a.GetUsedGlyphs());
        Assert.AreEqual(3, a.UsedGlyphCount);
        Assert.IsTrue(a.IsUsed(4));
        Assert.IsFalse(a.IsUsed(2));
    }

    [TestMethod]
    [Requirement("FR-XPS-068")]
    public void Use_DifferentFilesWithTheSameFamily_AreTwoFonts()
    {
        XpsFontRegistry registry = Registry();

        XpsFont a = Use(registry, Face(SyntheticTrueTypeFont.Build("Synth-Regular", "Synth")), XpsFontMode.Subset, default, 1);
        XpsFont b = Use(registry, Face(SyntheticTrueTypeFont.Build("Synth-Regular", "Synth", weight: 700)), XpsFontMode.Subset, default, 1);

        Assert.AreNotSame(a, b);
        Assert.AreEqual(2, registry.FontCount);
        Assert.AreEqual(0, registry.Fonts[0].Index);
        Assert.AreEqual(1, registry.Fonts[1].Index);
    }

    [TestMethod]
    [Requirement("FR-XPS-068")]
    public void Use_SubsetAndFullOfOneFace_AreTwoFonts_WithDifferentNames()
    {
        XpsFontRegistry registry = Registry();
        FontFace face = Face();

        XpsFont subset = Use(registry, face, XpsFontMode.Subset, default, 1, 2);
        XpsFont full = Use(registry, face, XpsFontMode.Full, default, 1, 2);
        registry.Seal();

        Assert.AreNotSame(subset, full);
        Assert.AreEqual(XpsFontMode.Subset, subset.Mode);
        Assert.AreEqual(XpsFontMode.Full, full.Mode);
        Assert.AreNotEqual(subset.PartName, full.PartName);
        Assert.AreNotEqual(subset.Guid, full.Guid);
    }

    [TestMethod]
    [Requirement("FR-XPS-068")]
    public void Use_SubsetOfEveryGlyph_AndFullOfTheFace_NeverShareAName()
    {
        XpsFontRegistry registry = Registry();
        FontFace face = Face();
        uint[] every = [.. Enumerable.Range(0, face.GlyphCount).Select(static g => (uint)g)];

        XpsFont subset = Use(registry, face, XpsFontMode.Subset, default, every);
        XpsFont full = Use(registry, face, XpsFontMode.Full, default);
        registry.Seal();

        Assert.AreNotEqual(subset.PartName, full.PartName, "Two different programs are two parts.");
    }

    [TestMethod]
    [Requirement("FR-XPS-068")]
    public void Use_FaceThatForbidsSubsetting_IsEmbeddedInFull_WhateverTheModeSays()
    {
        XpsFontRegistry registry = Registry();
        FontFace face = Face(SyntheticTrueTypeFont.Build(fsType: 0x0100));

        XpsFont asked = Use(registry, face, XpsFontMode.Subset, default, 1, 3);
        XpsFont full = Use(registry, face, XpsFontMode.Full, default, 4);
        registry.Seal();

        Assert.AreSame(asked, full, "A Subset and a Full request are one font for a face with fsType 0x0100.");
        Assert.AreEqual(XpsFontMode.Full, asked.Mode);
        XpsFontProgram program = registry.Build(asked);
        Assert.IsFalse(program.IsSubset);
        Assert.IsTrue(program.Bytes.Span.SequenceEqual(face.GetFontProgram().Span));
    }

    [TestMethod]
    [Requirement("FR-XPS-068")]
    public void TryUse_GlyphBeyondTheFace_IsRefused_AndNothingIsInterned()
    {
        XpsFontRegistry registry = Registry();
        FontFace face = Face();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.TryUse(face, XpsFontMode.Subset, [1u, (uint)face.GlyphCount], out _));

        Assert.AreEqual(0, registry.FontCount);
    }

    [TestMethod]
    [Requirement("FR-XPS-068")]
    public void TryUse_UndefinedMode_IsRefused()
    {
        XpsFontRegistry registry = Registry();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.TryUse(Face(), (XpsFontMode)7, [1u], out _));
    }

    // ------------------------------------------------------------------ names

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Seal_NamesASubsetByTheUuidOfTheIdentityAndTheSortedGlyphSet()
    {
        byte[] bytes = SyntheticTrueTypeFont.Build();
        XpsFontRegistry registry = Registry();
        XpsFont font = Use(registry, Face(bytes), XpsFontMode.Subset, default, 4, 1, 3, 1);
        registry.Seal();

        Guid expected = Uuid5(FontNamespace(), NameBytes(SHA256.HashData(bytes), 0, [], [1, 3, 4]));

        Assert.AreEqual(expected, font.Guid);
        Assert.AreEqual(PartNameOf(expected, ".odttf"), font.PartName);
        Assert.IsTrue(font.IsNamed);
        Assert.AreEqual(5, (font.Guid.ToString("N", CultureInfo.InvariantCulture)[12] - '0'), "UUID version 5.");
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Seal_NamesAVariableInstanceByItsCoordinates()
    {
        byte[] bytes = SyntheticTrueTypeFont.Build(variable: true);
        XpsFontRegistry registry = Registry();
        XpsFont font = Use(registry, Face(bytes), XpsFontMode.Subset, s_halfWeight, 1);
        registry.Seal();

        Guid expected = Uuid5(FontNamespace(), NameBytes(SHA256.HashData(bytes), 0, [One / 2], [1]));

        Assert.AreEqual(expected, font.Guid);
        Assert.AreEqual(s_halfWeight, font.Variation);
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Seal_NameDoesNotDependOnTheOrderOfUsesOrOnTheRegistry()
    {
        byte[] bytes = SyntheticTrueTypeFont.Build();
        XpsFontRegistry first = Registry();
        XpsFont a = Use(first, Face(bytes), XpsFontMode.Subset, default, 3, 1);
        _ = Use(first, Face(bytes), XpsFontMode.Subset, default, 4);
        first.Seal();
        XpsFontRegistry second = Registry();
        XpsFont b = Use(second, Face(bytes), XpsFontMode.Subset, default, 4, 3);
        _ = Use(second, Face(bytes), XpsFontMode.Subset, default, 1, 4);
        second.Seal();

        Assert.AreEqual(a.PartName, b.PartName);
        Assert.AreEqual(a.Guid, b.Guid);
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Seal_DifferentGlyphSets_GiveDifferentNames()
    {
        byte[] bytes = SyntheticTrueTypeFont.Build();
        XpsFontRegistry first = Registry();
        XpsFont a = Use(first, Face(bytes), XpsFontMode.Subset, default, 1, 3);
        first.Seal();
        XpsFontRegistry second = Registry();
        XpsFont b = Use(second, Face(bytes), XpsFontMode.Subset, default, 1, 4);
        second.Seal();

        Assert.AreNotEqual(a.PartName, b.PartName);
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Seal_AFullFaceIsNamedWithoutTheGlyphsThatWereShown()
    {
        byte[] bytes = SyntheticTrueTypeFont.Build();
        XpsFontRegistry first = Registry();
        XpsFont a = Use(first, Face(bytes), XpsFontMode.Full, default, 1);
        first.Seal();
        XpsFontRegistry second = Registry();
        XpsFont b = Use(second, Face(bytes), XpsFontMode.Full, default, 2, 3);
        second.Seal();

        Assert.AreEqual(a.PartName, b.PartName, "The complete face is the same program whatever the pages show.");
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Seal_NamesFontsInTheOrderOfFirstUse_AndUsesTheExtensionOfTheObfuscation()
    {
        XpsFontRegistry registry = Registry(obfuscate: false);
        XpsFont a = Use(registry, Face(SyntheticTrueTypeFont.Build("A-Regular", "A")), XpsFontMode.Subset, default, 1);
        XpsFont b = Use(registry, Face(SyntheticTrueTypeFont.Build("B-Regular", "B")), XpsFontMode.Subset, default, 1);

        Assert.IsFalse(a.IsNamed);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => a.PartName);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => a.Guid);
        registry.Seal();

        StringAssert.StartsWith(a.PartName, FontsFolder);
        StringAssert.EndsWith(a.PartName, ".ttf");
        StringAssert.EndsWith(b.PartName, ".ttf");
        Assert.AreNotEqual(a.PartName, b.PartName);
        Assert.IsFalse(a.IsObfuscated);
    }

    [TestMethod]
    [Requirement("FR-XPS-069")]
    [Requirement("FR-XPS-072")]
    public void Obfuscation_FollowsTheOptionAndThePreviewAndPrintLicense()
    {
        XpsFontRegistry plain = Registry(obfuscate: false);
        XpsFont free = Use(plain, Face(), XpsFontMode.Subset, default, 1);
        XpsFont previewOnly = Use(plain, Face(SyntheticTrueTypeFont.Build("P-Regular", "P", fsType: 0x0004)), XpsFontMode.Subset, default, 1);
        XpsFont editable = Use(plain, Face(SyntheticTrueTypeFont.Build("E-Regular", "E", fsType: 0x0008 | 0x0004)), XpsFontMode.Subset, default, 1);
        plain.Seal();
        XpsFontRegistry obfuscated = Registry(obfuscate: true);
        XpsFont all = Use(obfuscated, Face(), XpsFontMode.Subset, default, 1);
        obfuscated.Seal();

        Assert.IsFalse(free.IsObfuscated);
        StringAssert.EndsWith(free.PartName, ".ttf");
        Assert.IsTrue(previewOnly.IsObfuscated, "Preview-and-print fonts are always obfuscated.");
        Assert.IsTrue(previewOnly.IsPreviewAndPrint);
        StringAssert.EndsWith(previewOnly.PartName, ".odttf");
        Assert.IsFalse(editable.IsPreviewAndPrint, "The editable bit lifts the restriction.");
        Assert.IsFalse(editable.IsObfuscated);
        Assert.IsTrue(all.IsObfuscated);
        StringAssert.EndsWith(all.PartName, ".odttf");
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Lifecycle_IsEnforced()
    {
        XpsFontRegistry registry = Registry();
        XpsFont font = Use(registry, Face(), XpsFontMode.Subset, default, 1);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => registry.Build(font), "The glyph set is not final before the seal.");
        registry.Seal();
        Assert.IsTrue(registry.IsSealed);
        _ = Assert.ThrowsExactly<InvalidOperationException>(registry.Seal);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => registry.TryUse(Face(), XpsFontMode.Subset, [1u], out _));
        _ = Assert.ThrowsExactly<ArgumentException>(() => registry.Build(Use(Registry(), Face(), XpsFontMode.Subset, default, 1)), "A font of another registry.");
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => registry.Build(null!));
    }

    // ------------------------------------------------------------------ subsetting

    [TestMethod]
    [Requirement("FR-XPS-068")]
    public void Build_Subset_KeepsTheGlyphIds_AndTheUsedOutlines()
    {
        FontFace face = Face();
        XpsFontRegistry registry = Registry();
        XpsFont font = Use(registry, face, XpsFontMode.Subset, default, 1, 4);
        registry.Seal();

        XpsFontProgram program = registry.Build(font);

        Assert.IsTrue(program.IsSubset);
        CollectionAssert.AreEqual(new ushort[] { 0, 1, 4 }, program.KeptGlyphs);
        var sink = new RecordingDiagnosticsSink();
        FontFace embedded = ReadBack(program.Bytes, sink);
        Assert.AreEqual(5, embedded.GlyphCount, "Glyph IDs are kept: the font ends after the highest glyph that is shown (glyph 4).");
        foreach (ushort glyph in new ushort[] { 0, 1, 4 })
        {
            AssertSameOutline(face, default, embedded, glyph);
            Assert.AreEqual(face.GetGlyphMetrics(glyph).Advance, embedded.GetGlyphMetrics(glyph).Advance, 0.001, "advance of glyph " + glyph.ToString(CultureInfo.InvariantCulture));
        }

        foreach (ushort glyph in new ushort[] { 2, 3 })
        {
            Assert.IsTrue(embedded.GetOutline(glyph).Path.IsEmpty, "glyph " + glyph.ToString(CultureInfo.InvariantCulture) + " is an empty placeholder.");
        }

        Assert.AreEqual(FontOutlineFormat.TrueType, embedded.OutlineFormat);
        Assert.IsTrue(embedded.GetTable(OpenTypeTag.Create("GSUB")).IsEmpty && embedded.GetTable(OpenTypeTag.Create("fpgm")).IsEmpty);
        sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-XPS-068")]
    public void Build_Subset_KeepsTheComponentsOfACompositeGlyph()
    {
        FontFace face = Face();
        XpsFontRegistry registry = Registry();
        XpsFont font = Use(registry, face, XpsFontMode.Subset, default, 3);
        registry.Seal();

        XpsFontProgram program = registry.Build(font);

        CollectionAssert.AreEqual(new ushort[] { 0, 1, 2, 3 }, program.KeptGlyphs);
        FontFace embedded = ReadBack(program.Bytes, new RecordingDiagnosticsSink());
        foreach (ushort glyph in new ushort[] { 1, 2, 3 })
        {
            AssertSameOutline(face, default, embedded, glyph);
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-068")]
    public void Build_IsDeterministic_AndTheSubsetIsSmallerThanTheFaceForALargerFont()
    {
        // Twelve glyphs with a few hundred bytes of outline each, of which one is shown.
        SyntheticGlyph[] glyphs = [.. Enumerable.Range(0, 40).Select(static i => new SyntheticGlyph(500, [SyntheticTrueTypeFont.Square(10, 0, 400 + i, 700), SyntheticTrueTypeFont.Square(50, 50, 300, 600)]))];
        byte[] bytes = SyntheticTrueTypeFont.Build(glyphs: glyphs);
        XpsFontRegistry first = Registry();
        XpsFont a = Use(first, Face(bytes), XpsFontMode.Subset, default, 5);
        first.Seal();
        XpsFontRegistry second = Registry();
        XpsFont b = Use(second, Face(bytes), XpsFontMode.Subset, default, 5);
        second.Seal();

        XpsFontProgram one = first.Build(a);
        XpsFontProgram two = second.Build(b);

        Assert.IsTrue(one.Bytes.Span.SequenceEqual(two.Bytes.Span), "Same input, same bytes.");
        Assert.IsLessThan(bytes.Length, one.Bytes.Length, "One glyph of forty is smaller than the face.");
    }

    [TestMethod]
    [Requirement("FR-XPS-068")]
    public void Build_Full_IsTheWholeFace()
    {
        byte[] bytes = SyntheticTrueTypeFont.Build();
        XpsFontRegistry registry = Registry();
        XpsFont font = Use(registry, Face(bytes), XpsFontMode.Full, default, 1);
        registry.Seal();

        XpsFontProgram program = registry.Build(font);

        Assert.IsFalse(program.IsSubset);
        Assert.IsEmpty(program.KeptGlyphs);
        Assert.IsTrue(program.Bytes.Span.SequenceEqual(bytes), "A static single face is embedded byte for byte.");
    }

    // ------------------------------------------------------------------ collections, CFF and variable faces

    [TestMethod]
    [Requirement("FR-XPS-073")]
    public void Collection_IsReducedToTheFaceThatIsUsed_InBothModes()
    {
        byte[] collection = SyntheticTrueTypeFont.Collection(SyntheticTrueTypeFont.Build("Alpha-Regular", "Alpha"), SyntheticTrueTypeFont.Build("Beta-Regular", "Beta"));
        IReadOnlyList<FontFace> faces = FontFace.Load(collection);
        Assert.HasCount(2, faces);
        XpsFontRegistry registry = Registry();

        XpsFont alpha = Use(registry, faces[0], XpsFontMode.Subset, default, 1);
        XpsFont beta = Use(registry, faces[1], XpsFontMode.Subset, default, 1);
        XpsFont betaFull = Use(registry, faces[1], XpsFontMode.Full, default);
        registry.Seal();

        Assert.AreEqual(3, registry.FontCount);
        Assert.AreNotEqual(alpha.PartName, beta.PartName);
        foreach ((XpsFont font, string family) in new[] { (alpha, "Alpha"), (beta, "Beta"), (betaFull, "Beta") })
        {
            XpsFontProgram program = registry.Build(font);
            Assert.AreNotEqual((uint)0x74746366, BinaryPrimitives.ReadUInt32BigEndian(program.Bytes.Span), "Not a collection.");
            FontFace embedded = ReadBack(program.Bytes, new RecordingDiagnosticsSink());
            Assert.AreEqual(family, embedded.FamilyName);
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-073")]
    public void VariableTrueTypeFace_IsEmbeddedAsTheStaticInstance_InBothModes()
    {
        FontFace variable = Face(SyntheticTrueTypeFont.Build(variable: true));
        XpsFontRegistry registry = Registry();

        XpsFont subset = Use(registry, variable, XpsFontMode.Subset, s_halfWeight, 1, 3);
        XpsFont full = Use(registry, variable, XpsFontMode.Full, s_halfWeight);
        registry.Seal();

        Assert.AreNotSame(variable, subset.Face, "The font is the instance.");
        XpsFontProgram subsetProgram = registry.Build(subset);
        FontFace embedded = ReadBack(subsetProgram.Bytes, new RecordingDiagnosticsSink());
        AssertStatic(embedded);
        foreach (ushort glyph in new ushort[] { 1, 2, 3 })
        {
            AssertSameOutline(variable, s_halfWeight, embedded, glyph);
        }

        FontFace embeddedFull = ReadBack(registry.Build(full).Bytes, new RecordingDiagnosticsSink());
        AssertStatic(embeddedFull);
        Assert.AreEqual(variable.GlyphCount, embeddedFull.GlyphCount);
        for (ushort glyph = 0; glyph < variable.GlyphCount; glyph++)
        {
            AssertSameOutline(variable, s_halfWeight, embeddedFull, glyph);
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-073")]
    public void VariableTrueTypeFace_AtItsDefaults_IsTheDefaultInstance_WithoutVariationTables()
    {
        FontFace variable = Face(SyntheticTrueTypeFont.Build(variable: true));
        XpsFontRegistry registry = Registry();

        XpsFont subset = Use(registry, variable, XpsFontMode.Subset, default, 1, 3);
        XpsFont full = Use(registry, variable, XpsFontMode.Full);
        registry.Seal();

        foreach (XpsFont font in new[] { subset, full })
        {
            FontFace embedded = ReadBack(registry.Build(font).Bytes, new RecordingDiagnosticsSink());
            AssertStatic(embedded);
            AssertSameOutline(variable, default, embedded, 1);
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-073")]
    [Requirement("FR-XPS-072")]
    public void VariableFace_DifferentCoordinates_AreDifferentFonts_AndCoordinatesBeyondTheAxesAreIgnored()
    {
        FontFace variable = Face(SyntheticTrueTypeFont.Build(variable: true));
        XpsFontRegistry registry = Registry();

        XpsFont half = Use(registry, variable, XpsFontMode.Subset, s_halfWeight, 1);
        XpsFont full = Use(registry, variable, XpsFontMode.Subset, s_fullWeight, 1);
        XpsFont fullWithExtra = Use(registry, variable, XpsFontMode.Subset, VariationCoordinates.FromNormalized([One, One / 4]), 3);
        XpsFont defaults = Use(registry, variable, XpsFontMode.Subset, VariationCoordinates.FromNormalized([0, One]), 1);
        XpsFont defaultsToo = Use(registry, variable, XpsFontMode.Subset, default, 3);
        registry.Seal();

        Assert.AreNotSame(half, full);
        Assert.AreSame(full, fullWithExtra, "A coordinate for an axis that the face does not have changes nothing.");
        Assert.AreSame(defaults, defaultsToo, "No axis is moved: the default instance.");
        Assert.AreEqual(3, registry.FontCount);
        Assert.AreNotEqual(half.PartName, full.PartName);
        Assert.AreEqual(s_fullWeight, full.Variation);
        CollectionAssert.AreEqual(new ushort[] { 1, 3 }, full.GetUsedGlyphs());
    }

    [TestMethod]
    [Requirement("FR-XPS-073")]
    public void Cff2Face_IsEmbeddedAsOpenTypeCff_AtTheCoordinatesOfTheRun()
    {
        FontFace variable = Face(FreeCff2Font());
        Assert.AreEqual(FontOutlineFormat.Cff2, variable.OutlineFormat);
        var coordinates = VariationCoordinates.FromNormalized([One, 0]);
        XpsFontRegistry registry = Registry();

        XpsFont subset = Use(registry, variable, XpsFontMode.Subset, coordinates, 1, 2, 3);
        XpsFont full = Use(registry, variable, XpsFontMode.Full, coordinates);
        XpsFont atDefault = Use(registry, variable, XpsFontMode.Subset, default, 1);
        registry.Seal();

        foreach ((XpsFont font, VariationCoordinates at, bool isSubset) in new[] { (subset, coordinates, true), (full, coordinates, false), (atDefault, default, true) })
        {
            XpsFontProgram program = registry.Build(font);
            Assert.AreEqual(isSubset, program.IsSubset);
            Assert.AreEqual(0x4F54544Fu, BinaryPrimitives.ReadUInt32BigEndian(program.Bytes.Span), "An OpenType font with CFF outlines (OTTO).");
            FontFace embedded = ReadBack(program.Bytes, new RecordingDiagnosticsSink());
            Assert.AreEqual(FontOutlineFormat.Cff, embedded.OutlineFormat);
            AssertStatic(embedded);
            AssertSameOutline(variable, at, embedded, 1);
        }

        // Worked out from the font: glyph 1 at wght 900 is this triangle (the PDF tests of variable faces pin the same values).
        Assert.AreEqual("M 140 60 L 360 60 L 360 360 Z", ReadBack(registry.Build(subset).Bytes, new RecordingDiagnosticsSink()).GetOutline(1).Path.ToString());
    }

    [TestMethod]
    [Requirement("FR-XPS-068")]
    [Requirement("FR-XPS-073")]
    public void Cff2Face_ThatForbidsSubsetting_IsEmbeddedAsTheCompleteInstance_AndObfuscated()
    {
        // The font as it is has fsType 0x0104: preview and print, and no subsetting.
        FontFace variable = Face(VariableCff2TestFont.Build());
        var coordinates = VariationCoordinates.FromNormalized([One, 0]);
        XpsFontRegistry registry = Registry(obfuscate: false);

        XpsFont font = Use(registry, variable, XpsFontMode.Subset, coordinates, 1, 2);
        registry.Seal();
        XpsFontProgram program = registry.Build(font);

        Assert.AreEqual(XpsFontMode.Full, font.Mode);
        Assert.IsTrue(font.IsPreviewAndPrint);
        Assert.IsTrue(font.IsObfuscated);
        Assert.IsFalse(program.IsSubset);
        FontFace embedded = ReadBack(program.Bytes, new RecordingDiagnosticsSink());
        Assert.AreEqual(variable.GlyphCount, embedded.GlyphCount);
        AssertStatic(embedded);
        Assert.AreEqual(FontOutlineFormat.Cff, embedded.OutlineFormat);
        for (ushort glyph = 1; glyph < variable.GlyphCount; glyph++)
        {
            AssertSameOutline(variable, coordinates, embedded, glyph);
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-073")]
    public void StaticCffFace_StaysOpenTypeCff_WhenSubset()
    {
        // The instance of the CFF2 face is an OpenType font with a CFF table, which is a static CFF face as the font engine reads it.
        FontFace variable = Face(FreeCff2Font());
        byte[] cffFont = StaticInstancer.Instantiate(variable, VariationCoordinates.FromNormalized([One, 0])).FontProgram.ToArray();
        FontFace face = Face(cffFont);
        Assert.AreEqual(FontOutlineFormat.Cff, face.OutlineFormat);
        XpsFontRegistry registry = Registry();

        XpsFont font = Use(registry, face, XpsFontMode.Subset, default, 1, 4);
        registry.Seal();
        XpsFontProgram program = registry.Build(font);

        Assert.IsTrue(program.IsSubset);
        CollectionAssert.AreEqual(new ushort[] { 0, 1, 4 }, program.KeptGlyphs);
        Assert.AreEqual(0x4F54544Fu, BinaryPrimitives.ReadUInt32BigEndian(program.Bytes.Span));
        FontFace embedded = ReadBack(program.Bytes, new RecordingDiagnosticsSink());
        Assert.AreEqual(FontOutlineFormat.Cff, embedded.OutlineFormat);
        Assert.AreEqual(5, embedded.GlyphCount, "The font ends after the highest glyph that is shown (glyph 4).");
        AssertSameOutline(face, default, embedded, 1);
        AssertSameOutline(face, default, embedded, 4);
        Assert.IsTrue(embedded.GetOutline(2).Path.IsEmpty);
    }

    // ------------------------------------------------------------------ failures

    [TestMethod]
    [Requirement("FR-XPS-077")]
    public void Build_WhenTheSubsetterFails_EmbedsTheFace_AndReportsPS2810Once()
    {
        var sink = new RecordingDiagnosticsSink();
        FontFace face = Face();
        XpsFontRegistry registry = Registry(sink: sink, subsetter: static (_, _) => throw new NotSupportedException("injected"));
        XpsFont font = Use(registry, face, XpsFontMode.Subset, default, 1, 3);
        registry.Seal();

        XpsFontProgram first = registry.Build(font);
        XpsFontProgram second = registry.Build(font);

        Assert.IsFalse(first.IsSubset);
        Assert.IsEmpty(first.KeptGlyphs);
        Assert.IsTrue(first.Bytes.Span.SequenceEqual(face.GetFontProgram().Span), "The complete face.");
        Assert.IsTrue(second.Bytes.Span.SequenceEqual(first.Bytes.Span));
        Assert.HasCount(1, sink.Codes);
        Assert.AreEqual("PS2810", sink.Codes[0]);
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics[0].Severity);
        Assert.AreEqual(XpsFontMode.Subset, font.Mode, "The name still says what was asked for.");
    }

    [TestMethod]
    [Requirement("FR-XPS-077")]
    public void Build_WhenTheSubsetterFails_WithoutAReporter_StillFallsBack()
    {
        FontFace face = Face();
        XpsFontRegistry registry = Registry(subsetter: static (_, _) => throw new InvalidOperationException("injected"));
        XpsFont font = Use(registry, face, XpsFontMode.Subset, default, 1);
        registry.Seal();

        Assert.IsFalse(registry.Build(font).IsSubset);
    }

    [TestMethod]
    [Requirement("FR-XPS-077")]
    public void Build_FullMode_NeverCallsTheSubsetter()
    {
        var sink = new RecordingDiagnosticsSink();
        XpsFontRegistry registry = Registry(sink: sink, subsetter: static (_, _) => throw new NotSupportedException("must not be called"));
        XpsFont font = Use(registry, Face(), XpsFontMode.Full, default, 1);
        registry.Seal();

        Assert.IsFalse(registry.Build(font).IsSubset);
        sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-XPS-077")]
    public void TryUse_AProgramThatCannotBeRead_IsRefused_ForTheRunToBeDrawnAsOutlines()
    {
        XpsFontRegistry registry = Registry();

        bool used = registry.TryUse(new UnreadableFace(), XpsFontMode.Subset, [1u], out XpsFont? font);

        Assert.IsFalse(used);
        Assert.IsNull(font);
        Assert.AreEqual(0, registry.FontCount);
    }

    [TestMethod]
    [Requirement("FR-XPS-077")]
    public void TryUse_AVariableFaceThatCannotBeInstanced_IsRefused_AndTheAnswerIsRemembered()
    {
        FontFace variable = Face(SyntheticTrueTypeFont.Build(variable: true));
        int calls = 0;
        XpsFontRegistry registry = Registry(instancer: (_, _) =>
        {
            calls++;
            throw new InvalidOperationException("injected");
        });

        Assert.IsFalse(registry.TryUse(variable, XpsFontMode.Subset, [1u], out XpsFont? first, s_halfWeight));
        Assert.IsFalse(registry.TryUse(variable, XpsFontMode.Subset, [1u], out XpsFont? second, s_halfWeight));
        Assert.IsTrue(registry.TryUse(variable, XpsFontMode.Subset, [1u], out XpsFont? atDefault), "The default instance needs no instancer for a subset.");

        Assert.IsNull(first);
        Assert.IsNull(second);
        Assert.IsNotNull(atDefault);
        Assert.AreEqual(1, calls, "The failure is cached.");
    }

}
