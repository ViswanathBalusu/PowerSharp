// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>
/// The metric, naming and mapping tables of real fonts: the bundled open-licensed test fonts (spec 36 FR-TST-023) and, when present,
/// the system fonts of Windows. Every test is inconclusive when its fonts are not available (T12.01.02, T12.01.03).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RealFontTableTests
{
    private sealed record Loaded(SfntDirectory Directory, HeadTable Head, MaxpTable Maxp, HheaTable? Hhea, HmtxTable? Hmtx, Os2Table Os2, PostTable? Post, NameTable? Name, CmapTable? Cmap);

    private static Loaded Load(string path, int faceIndex, CollectingDiagnosticsSink sink, DiagnosticsReporter reporter)
    {
        byte[] bytes = File.ReadAllBytes(path);
        var directory = SfntDirectory.Open(TableSource.FromMemory(bytes, reporter, Path.GetFileName(path)), faceIndex, reporter);
        HeadTable head = HeadTable.Load(directory, reporter)!;
        MaxpTable maxp = MaxpTable.Load(directory, reporter)!;
        var hhea = HheaTable.Load(directory, reporter);
        var hmtx = HmtxTable.Load(directory, reporter, hhea, maxp.GlyphCount);
        var os2 = Os2Table.Load(directory, reporter, head, hhea);
        var post = PostTable.Load(directory, reporter);
        var name = NameTable.Load(directory, reporter);
        var cmap = CmapTable.Load(directory, reporter, maxp.GlyphCount);
        Assert.AreEqual(0, sink.Diagnostics.Count, "A well-formed font reports nothing: " + string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
        return new Loaded(directory, head, maxp, hhea, hmtx, os2, post, name, cmap);
    }

    private static Loaded LoadTestFont(string family, int faceIndex = 0)
    {
        string path = TestFontFiles.Get(family).Path;
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        return Load(path, faceIndex, sink, reporter);
    }

    private static Loaded? TryLoadSystemFont(string fileName, int faceIndex = 0)
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), fileName);
        if (!File.Exists(path))
        {
            Assert.Inconclusive("The system font " + fileName + " is not installed.");
            return null;
        }

        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        return Load(path, faceIndex, sink, reporter);
    }

    [TestMethod]
    [Requirement("FR-LYT-004")]
    [Requirement("FR-LYT-005")]
    [Requirement("FR-LYT-006")]
    [Requirement("FR-LYT-007")]
    [Requirement("FR-LYT-008")]
    [Requirement("FR-LYT-009")]
    [Requirement("FR-LYT-010")]
    public void BundledTestFonts_ParseWithoutAnyFault()
    {
        foreach (TestFontFile font in TestFontFiles.Fonts)
        {
            if (font.Family == "Noto Color Emoji")
            {
                continue;
            }

            Loaded loaded = LoadTestFont(font.Family);

            Assert.IsTrue(loaded.Head.UnitsPerEm is >= 16 and <= 16384, font.Family);
            Assert.IsTrue(loaded.Head.HasValidMagicNumber, font.Family);
            Assert.IsGreaterThan(1, loaded.Maxp.GlyphCount, font.Family);
            Assert.AreEqual(font.Outlines == "truetype", !loaded.Directory.IsCffFlavor, font.Family);
            Assert.AreEqual(font.Outlines == "truetype" ? 0x00010000u : 0x00005000u, loaded.Maxp.Version, font.Family);
            Assert.IsNotNull(loaded.Hhea, font.Family);
            Assert.IsNotNull(loaded.Hmtx, font.Family);
            Assert.IsGreaterThan(0, loaded.Hhea.Ascender, font.Family);
            Assert.IsLessThan(0, loaded.Hhea.Descender, font.Family);
            Assert.AreEqual(loaded.Maxp.GlyphCount, loaded.Hmtx.GlyphCount, font.Family);
            Assert.IsFalse(loaded.Os2.IsSynthesized, font.Family);
            Assert.AreEqual(font.Style == "Regular" ? 400 : loaded.Os2.WeightClass, loaded.Os2.WeightClass, font.Family);
            Assert.IsNotNull(loaded.Name, font.Family);
            Assert.AreEqual(font.Family, loaded.Name.TypographicFamilyName ?? loaded.Name.FamilyName, font.Family);
            Assert.IsNotNull(loaded.Cmap, font.Family);

            // Every glyph has an advance that the header allows, and the code points that the manifest lists for the font's scripts are mapped.
            for (int glyph = 0; glyph < loaded.Maxp.GlyphCount; glyph++)
            {
                Assert.IsLessThanOrEqualTo(loaded.Hhea.AdvanceMax, loaded.Hmtx.GetAdvance(glyph), font.Family + " glyph " + glyph);
            }

            foreach (string script in font.Scripts)
            {
                TestFontScript? proof = TestFontFiles.Scripts.FirstOrDefault(s => s.Name == script);
                foreach (int codePoint in proof?.CodePoints ?? [])
                {
                    Assert.IsTrue(loaded.Cmap.TryGetGlyph(codePoint, out ushort glyph), font.Family + " U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
                    Assert.IsLessThan(loaded.Maxp.GlyphCount, glyph);
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-009")]
    [Requirement("FR-LYT-010")]
    public void NotoSans_PostNamesAndCmapAgree()
    {
        Loaded loaded = LoadTestFont("Noto Sans");

        Assert.IsNotNull(loaded.Post);
        Assert.IsNotNull(loaded.Cmap);
        Assert.IsTrue(loaded.Post.HasGlyphNames);
        for (char c = 'A'; c <= 'Z'; c++)
        {
            Assert.IsTrue(loaded.Cmap.TryGetGlyph(c, out ushort glyph));
            Assert.IsTrue(loaded.Post.TryGetGlyphName(glyph, out string? name));
            Assert.AreEqual(c.ToString(), name);
            Assert.IsTrue(loaded.Post.TryGetGlyphId(name, out ushort back));
            Assert.AreEqual(glyph, back);
        }

        Assert.IsTrue(loaded.Post.TryGetGlyphName(0, out string? notdef));
        Assert.AreEqual(".notdef", notdef);
        Assert.AreEqual(0, loaded.Post.ItalicAngleFixed);
        Assert.IsFalse(loaded.Post.IsFixedPitch);
        Assert.IsGreaterThan(0, loaded.Post.UnderlineThickness);
        Assert.IsLessThan(0, loaded.Post.UnderlinePosition);
        Assert.AreEqual(1000, loaded.Head.UnitsPerEm);
        Assert.IsTrue(loaded.Os2.HasHeights);
        Assert.IsGreaterThan(0, loaded.Os2.XHeight);
        Assert.IsGreaterThan(loaded.Os2.XHeight, loaded.Os2.CapHeight);
        Assert.IsTrue(loaded.Cmap.TryGetGlyph('W', out ushort w));
        Assert.IsTrue(loaded.Cmap.TryGetGlyph('i', out ushort i));
        Assert.IsGreaterThan(loaded.Hmtx!.GetAdvance(i), loaded.Hmtx.GetAdvance(w));
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void NotoSans_NameTableHasNamesInSeveralLanguagesOrPlatforms()
    {
        Loaded loaded = LoadTestFont("Noto Sans");

        NameTable name = loaded.Name!;
        Assert.AreEqual("Noto Sans", name.FamilyName);
        Assert.AreEqual("Regular", name.SubfamilyName);
        Assert.IsNotNull(name.FullName);
        Assert.IsNotNull(name.PostScriptName);
        Assert.IsTrue(name.Records.All(static r => r.Value.Length > 0 || r.NameId > 100));
        Assert.IsTrue(name.Records.Any(static r => r.PlatformId == 3 && r.LanguageId == 0x0409));
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void NotoSansCjk_MapsWithFormat12AndVariationSequences()
    {
        Loaded loaded = LoadTestFont("Noto Sans CJK SC");

        CmapTable cmap = loaded.Cmap!;
        Assert.IsTrue(loaded.Directory.IsCffFlavor);
        Assert.AreEqual(12, cmap.SelectedFormat);
        Assert.IsTrue(cmap.TryGetGlyph(0x4E2D, out ushort glyph));
        Assert.IsGreaterThan(1000, glyph);
        Assert.IsFalse(cmap.TryGetGlyph(0x0378, out _), "U+0378 is unassigned.");
        if (cmap.HasVariationSequences)
        {
            // A base character with a default sequence maps through the normal glyph.
            Assert.AreEqual(CmapVariationResult.NotFound, cmap.TryGetVariation(0x41, 0xFE00, out _));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-004")]
    public void NotoColorEmoji_Parses()
    {
        Loaded loaded = LoadTestFont("Noto Color Emoji");

        Assert.IsTrue(loaded.Cmap!.TryGetGlyph(0x1F600, out ushort glyph));
        Assert.IsGreaterThan(0, glyph);
        Assert.IsGreaterThan(1000, loaded.Maxp.GlyphCount);
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    [Requirement("FR-LYT-009")]
    [Requirement("FR-LYT-007")]
    public void Arial_HasMacintoshAndWindowsSubtablesAndStandardPostNames()
    {
        Loaded? loaded = TryLoadSystemFont("arial.ttf");

        CmapTable cmap = loaded!.Cmap!;
        Assert.IsTrue(cmap.Records.Any(static r => r.PlatformId == 1 && r.EncodingId == 0));
        Assert.IsTrue(cmap.Records.Any(static r => r.PlatformId == 3 && r.EncodingId == 1));
        Assert.AreEqual((ushort)3, cmap.SelectedRecord!.Value.PlatformId);
        Assert.IsTrue(cmap.SelectedFormat is 4 or 12);
        Assert.IsTrue(cmap.TryGetGlyph('A', out ushort glyph));
        Assert.AreEqual(0x00030000u, loaded.Post!.Version, "Arial has no glyph names.");
        Assert.IsFalse(loaded.Post.HasGlyphNames);
        Assert.AreEqual(2048, loaded.Head.UnitsPerEm);
        Assert.AreEqual("Arial", loaded.Name!.FamilyName);
        Assert.AreEqual("Regular", loaded.Name.SubfamilyName);
        Assert.AreEqual("ArialMT", loaded.Name.PostScriptName);
        Assert.AreEqual(400, loaded.Os2.WeightClass);
        Assert.AreEqual(5, loaded.Os2.WidthClass);
        Assert.AreEqual(1366, loaded.Hmtx!.GetAdvance(glyph), "The advance of Arial A is 1366 font units.");
    }

    [TestMethod]
    [Requirement("FR-LYT-011")]
    public void Symbol_UsesTheSymbolSubtable()
    {
        Loaded? loaded = TryLoadSystemFont("symbol.ttf");

        CmapTable cmap = loaded!.Cmap!;
        Assert.IsTrue(cmap.HasSymbolSubtable);
        Assert.IsTrue(cmap.UsesSymbolMapping);
        Assert.IsTrue(cmap.TryGetGlyph(0x61, out ushort alpha), "Symbol maps a to alpha through U+F061.");
        Assert.IsTrue(cmap.TryGetGlyph(0xF061, out ushort sameAlpha));
        Assert.AreEqual(alpha, sameAlpha);
    }

    [TestMethod]
    [Requirement("FR-LYT-011")]
    public void Wingdings_UsesTheSymbolSubtable()
    {
        Loaded? loaded = TryLoadSystemFont("wingding.ttf");

        CmapTable cmap = loaded!.Cmap!;
        Assert.IsTrue(cmap.HasSymbolSubtable);
        Assert.IsTrue(cmap.TryGetGlyph(0x41, out ushort glyph));
        Assert.IsGreaterThan(0, glyph);
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    [Requirement("FR-LYT-008")]
    public void SystemCollection_ExposesEveryFaceWithItsOwnNames()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "msgothic.ttc");
        if (!File.Exists(path))
        {
            Assert.Inconclusive("msgothic.ttc is not installed.");
            return;
        }

        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        int faces = SfntDirectory.CountFaces(TableSource.FromMemory(File.ReadAllBytes(path), reporter, "msgothic.ttc"), reporter);
        var families = new List<string?>();
        for (int face = 0; face < faces; face++)
        {
            Loaded loaded = Load(path, face, sink, reporter);
            families.Add(loaded.Name!.FamilyName);
            Assert.IsNotNull(loaded.Cmap);
        }

        Assert.IsGreaterThan(1, faces);
        Assert.AreEqual(faces, families.Distinct().Count(), string.Join(", ", families));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void SystemFonts_AllParseWithoutUnexpectedExceptions()
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        if (!Directory.Exists(folder))
        {
            Assert.Inconclusive("The system font folder does not exist.");
            return;
        }

        string[] files = [.. Directory.EnumerateFiles(folder).Where(static p => p.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".otf", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).Take(400)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("No system fonts were found.");
            return;
        }

        int faces = 0;
        int namedByPost = 0;
        var faults = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string path in files)
        {
            (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
            byte[] bytes = File.ReadAllBytes(path);
            var source = TableSource.FromMemory(bytes, reporter, Path.GetFileName(path));
            int count = SfntDirectory.CountFaces(source, reporter);
            for (int face = 0; face < Math.Min(count, 4); face++)
            {
                var directory = SfntDirectory.Open(source, face, reporter);
                var head = HeadTable.Load(directory, reporter);
                var maxp = MaxpTable.Load(directory, reporter);
                if (head is null || maxp is null)
                {
                    continue;
                }

                var hhea = HheaTable.Load(directory, reporter);
                var hmtx = HmtxTable.Load(directory, reporter, hhea, maxp.GlyphCount);
                var os2 = Os2Table.Load(directory, reporter, head, hhea);
                var post = PostTable.Load(directory, reporter);
                var name = NameTable.Load(directory, reporter);
                var cmap = CmapTable.Load(directory, reporter, maxp.GlyphCount);
                faces++;
                Assert.IsGreaterThan(0, os2.WeightClass);
                if (cmap is not null && cmap.TryGetGlyph('A', out ushort glyph))
                {
                    Assert.IsLessThan(maxp.GlyphCount, glyph, path);

                    if (post is not null && post.TryGetGlyphName(glyph, out string? glyphName))
                    {
                        namedByPost++;
                        Assert.IsTrue(post.TryGetGlyphId(glyphName, out ushort back), path);
                        Assert.IsLessThanOrEqualTo(glyph, back, path);
                    }
                }

                _ = name?.FamilyName;
            }

            foreach (Diagnostic diagnostic in sink.Diagnostics)
            {
                string key = diagnostic.Code.Value + " " + string.Join(", ", diagnostic.Arguments.Select(static a => a.Value)) + " @" + diagnostic.Location?.PartName;
                faults[key] = faults.GetValueOrDefault(key) + 1;
            }
        }

        Assert.IsGreaterThan(0, faces);

        // Well-formed system fonts may only report skipped name records in encodings that are not decoded (legacy CJK code pages).
        Assert.IsTrue(faults.Keys.All(static key => key.Contains("Name records in encodings", StringComparison.Ordinal)), string.Join(" | ", faults.Keys));
        Assert.IsGreaterThan(0, namedByPost);
    }
}
