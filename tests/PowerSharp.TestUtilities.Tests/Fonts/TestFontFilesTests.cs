// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Testing.Tests.Fonts;

/// <summary>
/// Tests of the bundled test font set (T36.28.02, FR-TST-023, FR-TST-040). Part one checks the description in
/// <c>corpus/fonts/test-font-set.json</c> against the corpus manifest and the notices; it needs no font file. Part two
/// reads the fonts of the cache: the hashes, and for every script that a font covers it (a minimal cmap reader that is
/// written in this file and shares no code with the product); a run without the fetched fonts marks these tests
/// inconclusive with the fetch command. Part three tests the reader and the loading of the set on fixtures.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-023")]
public sealed class TestFontFilesTests
{
    private static readonly string[] s_requiredScripts = ["arabic", "cjk", "cyrillic", "devanagari", "emoji", "greek", "hebrew", "latin", "thai"];

    // ---- The description (no font file needed) ----

    [TestMethod]
    public void Description_ListsEveryScriptOfTheRequirement()
    {
        string[] names = [.. TestFontFiles.Scripts.Select(static s => s.Name).Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual(s_requiredScripts, names);
        foreach (TestFontScript script in TestFontFiles.Scripts)
        {
            Assert.IsNotEmpty(script.CodePoints, script.Name);
        }
    }

    [TestMethod]
    public void Description_EveryScriptHasAFontThatDeclaresIt_AndEveryFontDeclaresKnownScripts()
    {
        foreach (TestFontScript script in TestFontFiles.Scripts)
        {
            Assert.IsNotEmpty(TestFontFiles.ForScript(script.Name), "no font declares the script " + script.Name);
        }

        foreach (TestFontFile font in TestFontFiles.Fonts)
        {
            Assert.IsNotEmpty(font.Scripts, font.Id);
            foreach (string script in font.Scripts)
            {
                Assert.Contains(script, s_requiredScripts, font.Id + " declares an unknown script");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-TST-040")]
    public void Description_AgreesWithTheCorpusManifest_ForEveryFontAndLicenseFile()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(TestFontFiles.Default.RepositoryRoot, "corpus", "manifest", "public-web.json")));
        var entries = manifest.RootElement.GetProperty("entries").EnumerateArray().ToDictionary(static e => e.GetProperty("id").GetString()!, StringComparer.Ordinal);

        foreach (TestFontFile font in TestFontFiles.Fonts)
        {
            JsonElement entry = AssertEntry(entries, font.Id);
            Assert.AreEqual(font.Sha256, entry.GetProperty("sha256").GetString(), font.Id);
            Assert.AreEqual(font.Size, entry.GetProperty("size").GetInt64(), font.Id);
            Assert.AreEqual(font.Source, entry.GetProperty("source").GetString(), font.Id);
            Assert.AreEqual(font.License, entry.GetProperty("license").GetString(), font.Id);
            Assert.AreEqual(font.Copyright, entry.GetProperty("attribution").GetString(), font.Id);
            Assert.AreEqual("OFL-1.1", font.License, font.Id);
            Assert.IsTrue(entry.GetProperty("redistributable").GetBoolean(), font.Id);
            Assert.Contains("test-font-set", entry.GetProperty("manualTags").EnumerateArray().Select(static t => t.GetString()!).ToArray(), font.Id);
            foreach (string script in font.Scripts)
            {
                Assert.Contains("script:" + script, entry.GetProperty("manualTags").EnumerateArray().Select(static t => t.GetString()!).ToArray(), font.Id);
            }

            AssertSha256(font.Sha256, font.Id);
            Assert.StartsWith("https://", font.Source, font.Id);
            TestFontLicenseFile license = font.LicenseFile;
            JsonElement licenseEntry = AssertEntry(entries, license.Id);
            Assert.AreEqual(license.Sha256, licenseEntry.GetProperty("sha256").GetString(), license.Id);
            Assert.AreEqual(license.Size, licenseEntry.GetProperty("size").GetInt64(), license.Id);
            Assert.AreEqual(license.Source, licenseEntry.GetProperty("source").GetString(), license.Id);
            Assert.AreEqual("OFL-1.1", licenseEntry.GetProperty("license").GetString(), license.Id);
            AssertSha256(license.Sha256, license.Id);
            Assert.StartsWith("https://", license.Source, license.Id);
        }
    }

    [TestMethod]
    public void Description_FontsAreOneFilePerFamily_AndLicenseFilesAreNotShared()
    {
        CollectionAssert.AllItemsAreUnique(TestFontFiles.Fonts.Select(static f => f.Id).ToArray());
        CollectionAssert.AllItemsAreUnique(TestFontFiles.Fonts.Select(static f => f.Sha256).ToArray());
        CollectionAssert.AllItemsAreUnique(TestFontFiles.Fonts.Select(static f => f.Family).ToArray());
        CollectionAssert.AllItemsAreUnique(TestFontFiles.Fonts.Select(static f => f.LicenseFile.Id).ToArray());
    }

    [TestMethod]
    public void Notices_NameEveryFontItsCopyrightAndTheLicenseText()
    {
        string notices = File.ReadAllText(Path.Combine(TestFontFiles.Default.RepositoryRoot, "THIRD-PARTY-NOTICES.md"));

        Assert.Contains("SIL OPEN FONT LICENSE Version 1.1", notices);
        foreach (TestFontFile font in TestFontFiles.Fonts)
        {
            Assert.Contains(font.Copyright, notices, font.Id + ": the copyright notice is missing from THIRD-PARTY-NOTICES.md");
            Assert.Contains("`" + font.Id + "`", notices, font.Id + ": the generated corpus notices ('notices' command) do not list the font");
        }
    }

    // ---- The font files (fetched corpus cache) ----

    [TestMethod]
    [Requirement("FR-TST-040")]
    public void FontFiles_HaveTheSha256AndSizeOfTheDescription_AndAreSfntFonts()
    {
        foreach (TestFontFile font in TestFontFiles.Fonts)
        {
            byte[] content = File.ReadAllBytes(font.Path);

            Assert.AreEqual(font.Size, content.LongLength, font.Id);
            Assert.AreEqual(font.Sha256, Convert.ToHexStringLower(SHA256.HashData(content)), font.Id);
            Assert.IsTrue(CmapReader.IsSfnt(content), font.Id + " is not a TrueType, OpenType or collection file");
        }
    }

    [TestMethod]
    [Requirement("FR-TST-040")]
    public void LicenseFiles_HaveTheSha256AndSizeOfTheDescription_AndStateTheOpenFontLicense()
    {
        foreach (TestFontFile font in TestFontFiles.Fonts)
        {
            byte[] content = File.ReadAllBytes(font.LicenseFile.Path);

            Assert.AreEqual(font.LicenseFile.Size, content.LongLength, font.LicenseFile.Id);
            Assert.AreEqual(font.LicenseFile.Sha256, Convert.ToHexStringLower(SHA256.HashData(content)), font.LicenseFile.Id);
            Assert.Contains("SIL OPEN FONT LICENSE Version 1.1", Encoding.UTF8.GetString(content), font.LicenseFile.Id);
        }
    }

    [TestMethod]
    public void EveryScript_IsCoveredByTheFontsThatDeclareIt_ForEveryProbeCodePoint()
    {
        foreach (TestFontScript script in TestFontFiles.Scripts)
        {
            byte[][] fonts = [.. TestFontFiles.ForScript(script.Name).Select(static f => f.ReadAllBytes())];
            Assert.IsNotEmpty(fonts, script.Name);

            foreach (int codePoint in script.CodePoints)
            {
                Assert.IsTrue(
                    fonts.Any(font => CmapReader.Covers(font, codePoint)),
                    string.Create(CultureInfo.InvariantCulture, $"no font of the script '{script.Name}' has a glyph for U+{codePoint:X4}"));
            }
        }
    }

    [TestMethod]
    public void EveryFont_CoversAtLeastOneProbeOfEachScriptItDeclares()
    {
        foreach (TestFontFile font in TestFontFiles.Fonts)
        {
            byte[] bytes = font.ReadAllBytes();
            foreach (string name in font.Scripts)
            {
                TestFontScript script = TestFontFiles.Scripts.Single(s => s.Name == name);

                Assert.IsTrue(script.CodePoints.Any(cp => CmapReader.Covers(bytes, cp)), font.Id + " declares '" + name + "' but covers none of its probe code points");
            }
        }
    }

    [TestMethod]
    public void CjkFont_CoversHanKanaAndHangul()
    {
        TestFontFile font = TestFontFiles.Get("Noto Sans CJK SC");
        byte[] bytes = font.ReadAllBytes();

        Assert.IsTrue(CmapReader.Covers(bytes, 0x4E2D), "Han U+4E2D");
        Assert.IsTrue(CmapReader.Covers(bytes, 0x3042), "Hiragana U+3042");
        Assert.IsTrue(CmapReader.Covers(bytes, 0x30AB), "Katakana U+30AB");
        Assert.IsTrue(CmapReader.Covers(bytes, 0xAC00), "Hangul U+AC00");
    }

    [TestMethod]
    public void FontFiles_HaveTheOutlineAndColorTablesTheDescriptionNames()
    {
        foreach (TestFontFile font in TestFontFiles.Fonts)
        {
            string[] tables = [.. CmapReader.TableTags(font.ReadAllBytes())];

            Assert.IsTrue(
                font.Outlines == "truetype" ? tables.Contains("glyf") : tables.Contains("CFF ") || tables.Contains("CFF2"),
                font.Id + " has no " + font.Outlines + " outlines");
            foreach (string color in font.ColorTables)
            {
                Assert.Contains(color, tables, font.Id + " has no " + color + " table");
            }
        }
    }

    [TestMethod]
    public void Paths_AreTheVerifiedCacheFiles()
    {
        IReadOnlyList<string> paths = TestFontFiles.Paths;

        Assert.HasCount(TestFontFiles.Fonts.Count, paths);
        Assert.IsTrue(TestFontFiles.IsFetched);
        foreach (string path in paths)
        {
            Assert.IsTrue(File.Exists(path), path);
            Assert.AreEqual(Path.GetFullPath(Path.Combine(TestFontFiles.Default.RepositoryRoot, "corpus", ".cache")), Path.GetFullPath(Path.GetDirectoryName(Path.GetDirectoryName(path)!)!));
        }
    }

    // ---- Lookup ----

    [TestMethod]
    public void Get_FindsAFontByFamilyOrId_AndNamesTheFamiliesOtherwise()
    {
        TestFontFile byFamily = TestFontFiles.Get("Noto Sans Thai");
        TestFontFile byId = TestFontFiles.Get(byFamily.Id);

        Assert.AreSame(byFamily, byId);
        CorpusException ex = Assert.Throws<CorpusException>(() => TestFontFiles.Get("Comic Sans"));
        Assert.Contains("Noto Sans Arabic", ex.Message);
    }

    [TestMethod]
    public void ForScript_ReturnsTheFontsOfAScript_AndNothingForAnUnknownScript()
    {
        Assert.AreEqual("Noto Sans", TestFontFiles.ForScript("greek").Single().Family);
        Assert.AreEqual("Noto Color Emoji", TestFontFiles.ForScript("emoji").Single().Family);
        Assert.IsEmpty(TestFontFiles.ForScript("klingon"));
    }

    // ---- Loading, on a fixture tree ----

    [TestMethod]
    public void Path_FontNotInTheCache_IsInconclusiveWithTheFetchCommand()
    {
        using Fixture fixture = new();
        TestFontFile font = fixture.Open().Fonts.Single();

        AssertInconclusiveException ex = Assert.Throws<AssertInconclusiveException>(() => _ = font.Path);

        Assert.Contains(CorpusApi.FetchCommand, ex.Message);
        Assert.Contains(font.Id, ex.Message);
        Assert.IsFalse(font.IsFetched);
        Assert.IsFalse(fixture.Open().IsFetched);
    }

    [TestMethod]
    public void Path_FontInTheCache_IsItsCachePath()
    {
        using Fixture fixture = new();
        fixture.PutInCache(Fixture.FontContent);
        fixture.PutInCache(Fixture.LicenseContent);
        TestFontSet set = fixture.Open();

        TestFontFile font = set.Fonts.Single();

        Assert.IsTrue(set.IsFetched);
        Assert.AreEqual(font.CachePath, font.Path);
        CollectionAssert.AreEqual(new[] { font.CachePath }, set.Paths.ToArray());
        Assert.AreEqual(font.LicenseFile.Path, Path.Combine(fixture.Root, "corpus", ".cache", font.LicenseFile.Sha256[..2], font.LicenseFile.Sha256));
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Fixture.FontContent), font.ReadAllBytes());
    }

    [TestMethod]
    public void Path_CachedFontWithAnotherContent_Fails()
    {
        using Fixture fixture = new();
        fixture.PutInCache(Fixture.Hash(Fixture.FontContent), "damaged!" + Fixture.FontContent[8..]);
        TestFontFile font = fixture.Open().Fonts.Single();

        AssertFailedException ex = Assert.Throws<AssertFailedException>(() => _ = font.Path);

        Assert.Contains("SHA-256", ex.Message);
        Assert.Contains(font.Id, ex.Message);
    }

    [TestMethod]
    public void Open_DescriptionAndManifestDisagree_IsACorpusError()
    {
        using Fixture fixture = new();
        fixture.WriteDescription(Fixture.Hash("another font"));

        CorpusException ex = Assert.Throws<CorpusException>(() => fixture.Open());

        Assert.Contains("corpus/manifest says", ex.Message);
        Assert.Contains(Fixture.FontId, ex.Message);
    }

    [TestMethod]
    public void Open_FontMissingFromTheManifest_IsACorpusError()
    {
        using Fixture fixture = new();
        fixture.WriteFile("corpus/manifest/public-web.json", """{"group": "public-web", "entries": []}""");

        CorpusException ex = Assert.Throws<CorpusException>(() => fixture.Open());

        Assert.Contains("public-web/test-font.", ex.Message);
        Assert.Contains("is not an id in the corpus manifests", ex.Message);
    }

    [TestMethod]
    public void Open_NoDescription_IsACorpusError()
    {
        using TestTempDirectory directory = new();

        CorpusException ex = Assert.Throws<CorpusException>(() => TestFontFiles.Open(directory.Path));

        Assert.Contains("test-font-set.json", ex.Message);
    }

    [TestMethod]
    public void Open_CodePointThatIsNotHexadecimal_IsACorpusError()
    {
        using Fixture fixture = new();
        fixture.WriteFile("corpus/fonts/test-font-set.json", Fixture.Description().Replace("U+0041", "U+00ZZ", StringComparison.Ordinal));

        CorpusException ex = Assert.Throws<CorpusException>(() => fixture.Open());

        Assert.Contains("U+00ZZ", ex.Message);
    }

    // ---- The cmap reader ----

    [TestMethod]
    public void CmapReader_Format4_FindsDeltaSegmentsAndGlyphIdArrayEntries()
    {
        byte[] font = CmapFont.Single(0x00010000, 3, 1, CmapFont.Format4());

        Assert.IsTrue(CmapReader.Covers(font, 'A'));
        Assert.IsTrue(CmapReader.Covers(font, 'Z'));
        Assert.IsFalse(CmapReader.Covers(font, '@'));
        Assert.IsFalse(CmapReader.Covers(font, '['));
        Assert.IsTrue(CmapReader.Covers(font, 0x3B1), "glyph id array entry 5");
        Assert.IsFalse(CmapReader.Covers(font, 0x3B2), "glyph id array entry 0 is .notdef");
        Assert.IsTrue(CmapReader.Covers(font, 0x3B3), "glyph id array entry 7");
        Assert.IsFalse(CmapReader.Covers(font, 0xFFFF), "the terminating segment");
        Assert.IsFalse(CmapReader.Covers(font, 0x1F600), "beyond the BMP");
    }

    [TestMethod]
    public void CmapReader_Format12_FindsGroupsAndIgnoresGlyphZero()
    {
        byte[] font = CmapFont.Single(0x4F54544F, 3, 10, CmapFont.Format12());

        Assert.IsTrue(CmapReader.Covers(font, 0x1F600));
        Assert.IsTrue(CmapReader.Covers(font, 0x1F64F));
        Assert.IsFalse(CmapReader.Covers(font, 0x1F650));
        Assert.IsTrue(CmapReader.Covers(font, 0x4E00));
        Assert.IsTrue(CmapReader.Covers(font, 0x4E10));
        Assert.IsFalse(CmapReader.Covers(font, 0x4E11));
        Assert.IsFalse(CmapReader.Covers(font, 0x10FFFF));
        Assert.IsFalse(CmapReader.Covers(font, 0x1F5FF), "just before the first group");
        Assert.IsFalse(CmapReader.Covers(font, 0x3000), "gap between groups: start glyph 0 maps the first code point to .notdef");
    }

    [TestMethod]
    public void CmapReader_Collection_CoversWhatAnyFaceCovers()
    {
        byte[] collection = CmapFont.Collection(CmapFont.Single(0x00010000, 0, 3, CmapFont.Format4()), CmapFont.Single(0x4F54544F, 0, 4, CmapFont.Format12()));

        Assert.IsTrue(CmapReader.IsSfnt(collection));
        Assert.IsTrue(CmapReader.Covers(collection, 'M'), "first face, format 4");
        Assert.IsTrue(CmapReader.Covers(collection, 0x1F610), "second face, format 12");
        Assert.IsFalse(CmapReader.Covers(collection, 0x20AC));
        Assert.AreEqual("cmap", CmapReader.TableTags(collection).Single());
    }

    [TestMethod]
    public void CmapReader_SubtablesThatAreNotUnicode_AreIgnored()
    {
        byte[] font = CmapFont.Single(0x00010000, 1, 0, CmapFont.Format4());

        Assert.IsFalse(CmapReader.Covers(font, 'A'));
    }

    [TestMethod]
    public void CmapReader_NotAFont_IsRejected()
    {
        byte[] text = Encoding.ASCII.GetBytes("Copyright 2022 The Noto Project Authors");

        Assert.IsFalse(CmapReader.IsSfnt(text));
        Assert.Throws<InvalidDataException>(() => CmapReader.Covers(text, 'A'));
        Assert.Throws<InvalidDataException>(() => CmapReader.Covers([0, 1, 0, 0, 0, 1], 'A'));
    }

    private static JsonElement AssertEntry(Dictionary<string, JsonElement> entries, string id)
    {
        Assert.IsTrue(entries.TryGetValue(id, out JsonElement entry), id + " is not an entry of corpus/manifest/public-web.json");
        return entry;
    }

    private static void AssertSha256(string value, string name)
    {
        Assert.AreEqual(64, value.Length, name);
        Assert.IsTrue(value.All(static c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')), name + ": not 64 lower-case hexadecimal digits");
    }

    /// <summary>
    /// A minimal, independent reader of the one thing the test needs from a font file: whether the Unicode cmap maps a code
    /// point to a glyph other than .notdef. It reads the sfnt table directory (also of a collection, every face), then the
    /// cmap subtables of formats 4 and 12 of the Unicode platforms (0, and 3 with encodings 1 and 10).
    /// </summary>
    private static class CmapReader
    {
        public static bool IsSfnt(byte[] data)
        {
            return data.Length >= 12 && Signature(U32(data, 0)) != Kind.None;
        }

        public static bool Covers(byte[] data, int codePoint)
        {
            foreach (int face in Faces(data))
            {
                if (TableOffset(data, face, "cmap") is int cmap && CoversInCmap(data, cmap, codePoint))
                {
                    return true;
                }
            }

            return false;
        }

        public static IEnumerable<string> TableTags(byte[] data)
        {
            int face = Faces(data).First();
            int tableCount = U16(data, face + 4);
            for (int i = 0; i < tableCount; i++)
            {
                yield return Encoding.Latin1.GetString(data, face + 12 + (16 * i), 4);
            }
        }

        private static IEnumerable<int> Faces(byte[] data)
        {
            if (data.Length < 12)
            {
                throw new InvalidDataException("The file is too short for a font.");
            }

            switch (Signature(U32(data, 0)))
            {
                case Kind.Collection:
                    uint count = U32(data, 8);
                    for (uint i = 0; i < count; i++)
                    {
                        yield return checked((int)U32(data, 12 + (4 * (int)i)));
                    }

                    break;
                case Kind.Font:
                    yield return 0;
                    break;
                default:
                    throw new InvalidDataException("The file has no TrueType, OpenType or collection signature.");
            }
        }

        private static Kind Signature(uint value)
        {
            return value switch
            {
                0x74746366 => Kind.Collection, // 'ttcf'
                0x00010000 or 0x4F54544F or 0x74727565 => Kind.Font, // 1.0, 'OTTO', 'true'
                _ => Kind.None,
            };
        }

        private static int? TableOffset(byte[] data, int face, string tag)
        {
            int tableCount = U16(data, face + 4);
            for (int i = 0; i < tableCount; i++)
            {
                int record = face + 12 + (16 * i);
                if (string.Equals(Encoding.Latin1.GetString(data, record, 4), tag, StringComparison.Ordinal))
                {
                    return checked((int)U32(data, record + 8));
                }
            }

            return null;
        }

        private static bool CoversInCmap(byte[] data, int cmap, int codePoint)
        {
            int subtableCount = U16(data, cmap + 2);
            for (int i = 0; i < subtableCount; i++)
            {
                int record = cmap + 4 + (8 * i);
                int platform = U16(data, record);
                int encoding = U16(data, record + 2);
                bool unicode = platform == 0 || (platform == 3 && encoding is 1 or 10);
                if (!unicode)
                {
                    continue;
                }

                int subtable = cmap + checked((int)U32(data, record + 4));
                bool covered = U16(data, subtable) switch
                {
                    4 => codePoint <= 0xFFFF && CoversInFormat4(data, subtable, codePoint),
                    12 => CoversInFormat12(data, subtable, codePoint),
                    _ => false,
                };
                if (covered)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool CoversInFormat4(byte[] data, int subtable, int codePoint)
        {
            int segmentCount = U16(data, subtable + 6) / 2;
            int endCodes = subtable + 14;
            int startCodes = endCodes + (2 * segmentCount) + 2;
            int deltas = startCodes + (2 * segmentCount);
            int rangeOffsets = deltas + (2 * segmentCount);
            for (int i = 0; i < segmentCount; i++)
            {
                if (U16(data, endCodes + (2 * i)) < codePoint)
                {
                    continue;
                }

                int start = U16(data, startCodes + (2 * i));
                if (start > codePoint)
                {
                    return false;
                }

                int delta = U16(data, deltas + (2 * i));
                int rangeOffset = U16(data, rangeOffsets + (2 * i));
                int glyph;
                if (rangeOffset == 0)
                {
                    glyph = (codePoint + delta) & 0xFFFF;
                }
                else
                {
                    int raw = U16(data, rangeOffsets + (2 * i) + rangeOffset + (2 * (codePoint - start)));
                    glyph = raw == 0 ? 0 : (raw + delta) & 0xFFFF;
                }

                return glyph != 0;
            }

            return false;
        }

        private static bool CoversInFormat12(byte[] data, int subtable, int codePoint)
        {
            long low = 0;
            long high = (long)U32(data, subtable + 12) - 1;
            while (low <= high)
            {
                long middle = (low + high) / 2;
                int group = subtable + 16 + checked((int)(12 * middle));
                uint start = U32(data, group);
                uint end = U32(data, group + 4);
                if (codePoint < start)
                {
                    high = middle - 1;
                }
                else if (codePoint > end)
                {
                    low = middle + 1;
                }
                else
                {
                    return U32(data, group + 8) + (uint)codePoint - start != 0;
                }
            }

            return false;
        }

        private static int U16(byte[] data, int offset)
        {
            return offset < 0 || offset + 2 > data.Length
                ? throw new InvalidDataException("A font table points outside the file.")
                : BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset, 2));
        }

        private static uint U32(byte[] data, int offset)
        {
            return offset < 0 || offset + 4 > data.Length
                ? throw new InvalidDataException("A font table points outside the file.")
                : BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset, 4));
        }

        private enum Kind
        {
            None,
            Font,
            Collection,
        }
    }

    /// <summary>Builds tiny sfnt files that have only a cmap table, to test <see cref="CmapReader"/> without a real font.</summary>
    private static class CmapFont
    {
        private const int FaceHeaderLength = 12 + 16;

        public static byte[] Single(uint signature, ushort platform, ushort encoding, byte[] subtable)
        {
            byte[] cmap = Cmap(platform, encoding, subtable);
            byte[] file = new byte[FaceHeaderLength + cmap.Length];
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(0), signature);
            BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(4), 1);
            Encoding.ASCII.GetBytes("cmap").CopyTo(file, 12);
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(20), FaceHeaderLength);
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(24), (uint)cmap.Length);
            cmap.CopyTo(file, FaceHeaderLength);
            return file;
        }

        public static byte[] Collection(byte[] first, byte[] second)
        {
            int headerLength = 12 + 8;
            byte[] file = new byte[headerLength + first.Length + second.Length];
            Encoding.ASCII.GetBytes("ttcf").CopyTo(file, 0);
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(4), 0x00010000);
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(8), 2);
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(12), (uint)headerLength);
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(16), (uint)(headerLength + first.Length));
            first.CopyTo(file, headerLength);
            second.CopyTo(file, headerLength + first.Length);

            // The table offsets of a face in a collection are relative to the start of the file: move them by the face position.
            Rebase(file, headerLength);
            Rebase(file, headerLength + first.Length);
            return file;
        }

        // Segments: 'A'..'Z' by delta (glyph 1 for 'A'); U+03B1..U+03B3 through the glyph id array (5, 0, 7); the terminator.
        public static byte[] Format4()
        {
            ushort[] ends = [0x5A, 0x3B3, 0xFFFF];
            ushort[] starts = [0x41, 0x3B1, 0xFFFF];
            ushort[] deltas = [unchecked((ushort)(1 - 0x41)), 0, 1];
            ushort[] rangeOffsets = [0, 4, 0]; // from the idRangeOffset word of segment 1 to the glyph id array that follows the three words
            ushort[] glyphIds = [5, 0, 7];
            int length = 16 + (8 * 3) + (2 * glyphIds.Length);
            using MemoryStream stream = new();
            WriteU16(stream, 4);
            WriteU16(stream, (ushort)length);
            WriteU16(stream, 0);
            WriteU16(stream, 6);
            WriteU16(stream, 4);
            WriteU16(stream, 1);
            WriteU16(stream, 2);
            foreach (ushort value in ends)
            {
                WriteU16(stream, value);
            }

            WriteU16(stream, 0);
            foreach (ushort value in starts)
            {
                WriteU16(stream, value);
            }

            foreach (ushort value in deltas)
            {
                WriteU16(stream, value);
            }

            foreach (ushort value in rangeOffsets)
            {
                WriteU16(stream, value);
            }

            foreach (ushort value in glyphIds)
            {
                WriteU16(stream, value);
            }

            return stream.ToArray();
        }

        // Groups: U+1F600..U+1F64F from glyph 100; U+3000..U+3005 from glyph 0 (the first is .notdef); U+4E00..U+4E10 from glyph 10.
        public static byte[] Format12()
        {
            (uint Start, uint End, uint Glyph)[] groups = [(0x3000, 0x3005, 0), (0x4E00, 0x4E10, 10), (0x1F600, 0x1F64F, 100)];
            using MemoryStream stream = new();
            WriteU16(stream, 12);
            WriteU16(stream, 0);
            WriteU32(stream, (uint)(16 + (12 * groups.Length)));
            WriteU32(stream, 0);
            WriteU32(stream, (uint)groups.Length);
            foreach ((uint start, uint end, uint glyph) in groups)
            {
                WriteU32(stream, start);
                WriteU32(stream, end);
                WriteU32(stream, glyph);
            }

            return stream.ToArray();
        }

        private static byte[] Cmap(ushort platform, ushort encoding, byte[] subtable)
        {
            using MemoryStream stream = new();
            WriteU16(stream, 0);
            WriteU16(stream, 1);
            WriteU16(stream, platform);
            WriteU16(stream, encoding);
            WriteU32(stream, 12);
            stream.Write(subtable);
            return stream.ToArray();
        }

        private static void Rebase(byte[] file, int faceOffset)
        {
            // A single-table face made by Single(...): its cmap offset is 28 from the face start.
            int offsetField = faceOffset + 20;
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(offsetField), (uint)(faceOffset + FaceHeaderLength));
        }

        private static void WriteU16(Stream stream, ushort value)
        {
            Span<byte> bytes = stackalloc byte[2];
            BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
            stream.Write(bytes);
        }

        private static void WriteU32(Stream stream, uint value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
            stream.Write(bytes);
        }
    }

    /// <summary>A repository tree with one font and its license file in the manifest, and a description that lists the font.</summary>
    private sealed class Fixture : IDisposable
    {
        public const string FontId = "public-web/test-font.ttf";
        public const string FontContent = "font bytes of the fixture, not a real font";
        public const string LicenseContent = "SIL OPEN FONT LICENSE Version 1.1 (fixture)";

        private const string LicenseId = "public-web/test-font.ofl.txt";

        private readonly TestTempDirectory _directory = new();

        public Fixture()
        {
            WriteFile(
                "corpus/manifest/public-web.json",
                "{\"group\": \"public-web\", \"entries\": [" + Entry(FontId, FontContent) + "," + Entry(LicenseId, LicenseContent) + "]}");
            WriteDescription(Hash(FontContent));
        }

        public string Root => _directory.Path;

        public static string Hash(string content)
        {
            return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        }

        public TestFontSet Open()
        {
            return TestFontFiles.Open(Root);
        }

        public static string Description(string fontSha256 = "")
        {
            string sha256 = fontSha256.Length == 0 ? Hash(FontContent) : fontSha256;
            return "{\"scripts\": [{\"name\": \"latin\", \"codePoints\": [\"U+0041\"]}], \"fonts\": [{"
                + "\"id\": \"" + FontId + "\", \"family\": \"Test\", \"style\": \"Regular\", \"outlines\": \"truetype\", \"colorTables\": [], \"scripts\": [\"latin\"],"
                + "\"sha256\": \"" + sha256 + "\", \"size\": " + Encoding.UTF8.GetByteCount(FontContent).ToString(CultureInfo.InvariantCulture) + ", \"source\": \"https://example.com/test.ttf\", \"license\": \"OFL-1.1\", \"copyright\": \"Copyright test\","
                + "\"licenseFile\": {\"id\": \"" + LicenseId + "\", \"sha256\": \"" + Hash(LicenseContent) + "\", \"size\": " + Encoding.UTF8.GetByteCount(LicenseContent).ToString(CultureInfo.InvariantCulture) + ", \"source\": \"https://example.com/OFL.txt\"}}]}";
        }

        public void WriteDescription(string fontSha256)
        {
            WriteFile("corpus/fonts/test-font-set.json", Description(fontSha256));
        }

        public void WriteFile(string relativePath, string text)
        {
            _directory.WriteAllText(relativePath, text);
        }

        public void PutInCache(string content)
        {
            PutInCache(Hash(content), content);
        }

        public void PutInCache(string sha256, string content)
        {
            _directory.WriteAllBytes(Path.Combine("corpus", ".cache", sha256[..2], sha256), Encoding.UTF8.GetBytes(content));
        }

        public void Dispose()
        {
            _directory.Dispose();
        }

        private static string Entry(string id, string content)
        {
            return "{\"id\": \"" + id + "\", \"sha256\": \"" + Hash(content) + "\", \"size\": " + Encoding.UTF8.GetByteCount(content).ToString(CultureInfo.InvariantCulture)
                + ", \"format\": \"unknown\", \"tags\": [], \"manualTags\": [], \"privacyReview\": {\"reviewer\": null, \"date\": null}}";
        }
    }
}
