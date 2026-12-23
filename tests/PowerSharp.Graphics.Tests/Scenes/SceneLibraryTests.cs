// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Scenes;

// The conformance-scene library (T03.12.01, TR-DLS-002): the manifest reader and the loader of tests/PowerSharp.Graphics.Testing, checked on small
// hand-made scene folders, and the real library under tests/scenes, whose every scene must exist, parse, be canonical and be listed.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DLS-002")]
public sealed class SceneLibraryTests
{
    // SHA-256 of the three bytes "abc" (FIPS 180-4 appendix B.1).
    private const string AbcDigest = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    private const string CatalogPath = "docs/testing/conformance-scenes.md";

    private static readonly byte[] s_abc = [0x61, 0x62, 0x63];

    private static readonly int[] s_allDpis = [72, 96, 300];

    private static readonly int[] s_outerDpis = [72, 300];

    private static readonly string[] s_unlistedPaths = ["assets/odd.dl.txt", "fill/other.dl.txt", "glyph/hello.received.dl.txt", "glyph/stray.dl.txt"];

    // ------------------------------------------------------------------ the real library
    [TestMethod]
    public void RealLibrary_EveryListedScene_ExistsParsesAndReserializesIdentically()
    {
        string directory = ConformanceScenes.SceneDirectory;
        foreach (ConformanceSceneInfo info in ConformanceScenes.ReadManifest(directory))
        {
            string path = ConformanceScenes.GetScenePath(directory, info);
            Assert.IsTrue(File.Exists(path), $"The scene file '{info.File}' of \"{info.Name}\" does not exist.");

            ConformanceScene scene = ConformanceScenes.Load(info.Name);
            Assert.AreEqual(info.Name, scene.Info.Name);

            // The committed file is the canonical text of the list that it parses to (update mode rewrites it), so writing the list
            // again gives the same text, and so the same hash on every load.
            DisplayListSnapshot.AssertMatches(scene.List, path);
            Assert.AreEqual(scene.List.ContentHash, ConformanceScenes.Load(info.Name).List.ContentHash, $"The hash of \"{info.Name}\" is not stable.");
        }
    }

    [TestMethod]
    public void RealLibrary_EveryFile_IsListed()
    {
        IReadOnlyList<string> unlisted = ConformanceScenes.FindUnlistedFiles(ConformanceScenes.SceneDirectory);

        Assert.IsEmpty(unlisted, "Scene files that scenes.json does not list: " + string.Join(", ", unlisted));
    }

    [TestMethod]
    public void RealLibrary_Manifest_IsValidAndNamesAreUnique()
    {
        IReadOnlyList<ConformanceSceneInfo> scenes = ConformanceScenes.All;

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (ConformanceSceneInfo info in scenes)
        {
            Assert.IsTrue(names.Add(info.Name), $"The scene name \"{info.Name}\" is listed twice.");
            Assert.AreEqual(info.Name, ConformanceScenes.Find(info.Name).Name);
        }
    }

    // ------------------------------------------------------------------ manifest
    [TestMethod]
    public void Manifest_ReadsEveryFieldOfEveryScene()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", Manifest(
            Entry("star-nonzero", "fill", pageSize: "[960, 540]", tolerance: "integer-exact", purpose: "Fills a star."),
            Entry("far-corner", "fill", pageSize: "[4032, 4032.5]", dpis: "[72, 300]", purpose: "A page of 56 inches.")));

        IReadOnlyList<ConformanceSceneInfo> scenes = ConformanceScenes.ReadManifest(directory.Path);

        Assert.HasCount(2, scenes);
        ConformanceSceneInfo first = scenes[0];
        Assert.AreEqual("star-nonzero", first.Name);
        Assert.AreEqual("fill", first.Category);
        Assert.AreEqual("fill/star-nonzero.dl.txt", first.File);
        Assert.AreEqual(960f, first.PageWidth);
        Assert.AreEqual(540f, first.PageHeight);
        CollectionAssert.AreEqual(s_allDpis, new List<int>(first.Dpis), "Omitted dpis are all three.");
        Assert.AreEqual(ConformanceTolerance.IntegerExact, first.Tolerance);
        Assert.AreEqual("Fills a star.", first.Purpose);

        ConformanceSceneInfo second = scenes[1];
        Assert.AreEqual(4032f, second.PageWidth);
        Assert.AreEqual(4032.5f, second.PageHeight);
        CollectionAssert.AreEqual(s_outerDpis, new List<int>(second.Dpis));
        Assert.AreEqual(ConformanceTolerance.Parity, second.Tolerance);
    }

    [TestMethod]
    public void Dpis_AreThe72_96And300()
    {
        CollectionAssert.AreEqual(s_allDpis, new List<int>(ConformanceScenes.Dpis));
    }

    [TestMethod]
    public void Manifest_WithoutScenes_IsEmpty()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", Manifest());

        Assert.IsEmpty(ConformanceScenes.ReadManifest(directory.Path));
    }

    [TestMethod]
    public void Manifest_MissingFile_IsReported()
    {
        using TestTempDirectory directory = new();

        _ = Assert.ThrowsExactly<FileNotFoundException>(() => ConformanceScenes.ReadManifest(directory.Path));
    }

    [TestMethod]
    [DataRow("{ \"format\": \"other\", \"version\": 1, \"description\": \"d\", \"scenes\": [] }", "format")]
    [DataRow("{ \"format\": \"powersharp-conformance-scenes\", \"version\": 2, \"description\": \"d\", \"scenes\": [] }", "version")]
    [DataRow("{ \"format\": \"powersharp-conformance-scenes\", \"version\": 1, \"scenes\": [] }", "description")]
    [DataRow("{ \"format\": \"powersharp-conformance-scenes\", \"version\": 1, \"description\": \"d\" }", "scenes")]
    [DataRow("{ \"format\": \"powersharp-conformance-scenes\", \"version\": 1, \"description\": \"d\", \"scenes\": [], \"extra\": 1 }", "extra")]
    [DataRow("{ \"format\": \"powersharp-conformance-scenes\", \"version\": 1, \"description\": \"d\", \"scenes\": [], }", "trailing comma")]
    [DataRow("[]", "(value)")]
    public void Manifest_WithABadRoot_IsRejected(string json, string mentioned)
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", json);

        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => ConformanceScenes.ReadManifest(directory.Path));

        StringAssert.Contains(error.Message, mentioned == "trailing comma" ? "scenes.json" : mentioned);
    }

    [TestMethod]
    [DataRow("name", "\"Upper-case\"", "name")]
    [DataRow("name", "\"under_score\"", "name")]
    [DataRow("name", "\"-leading\"", "name")]
    [DataRow("name", "\"double--hyphen\"", "name")]
    [DataRow("name", "\"trailing-\"", "name")]
    [DataRow("name", "\"\"", "name")]
    [DataRow("category", "\"Fill\"", "category")]
    [DataRow("file", "\"other/star.dl.txt\"", "file")]
    [DataRow("file", "\"fill/star.txt\"", "file")]
    [DataRow("file", "\"../fill/star.dl.txt\"", "file")]
    [DataRow("pageSize", "[960]", "pageSize")]
    [DataRow("pageSize", "[960, 0]", "pageSize")]
    [DataRow("pageSize", "[-1, 5]", "pageSize")]
    [DataRow("pageSize", "[960, \"540\"]", "pageSize")]
    [DataRow("pageSize", "960", "pageSize")]
    [DataRow("dpis", "[]", "dpis")]
    [DataRow("dpis", "[150]", "dpis")]
    [DataRow("dpis", "[96, 72]", "dpis")]
    [DataRow("dpis", "[72, 72]", "dpis")]
    [DataRow("dpis", "[72.5]", "dpis")]
    [DataRow("tolerance", "\"exact\"", "tolerance")]
    [DataRow("tolerance", "1", "tolerance")]
    [DataRow("purpose", "\"  \"", "purpose")]
    [DataRow("purpose", "7", "purpose")]
    [DataRow("surprise", "true", "surprise")]
    public void Manifest_WithABadSceneProperty_NamesThatProperty(string property, string value, string mentioned)
    {
        string entry = ReplaceProperty(Entry("star", "fill"), property, value);
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", Manifest(entry));

        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => ConformanceScenes.ReadManifest(directory.Path));

        StringAssert.Contains(error.Message, "\"" + mentioned + "\"");
    }

    [TestMethod]
    public void Manifest_WithAMissingSceneProperty_NamesThatProperty()
    {
        string entry = "{ \"name\": \"star\", \"category\": \"fill\", \"file\": \"fill/star.dl.txt\", \"pageSize\": [10, 10], \"purpose\": \"p\" }";
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", Manifest(entry));

        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => ConformanceScenes.ReadManifest(directory.Path));

        StringAssert.Contains(error.Message, "\"tolerance\" is missing");
    }

    [TestMethod]
    public void Manifest_WithTheSameNameTwice_IsRejected()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", Manifest(Entry("star", "fill"), Entry("star", "fill")));

        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => ConformanceScenes.ReadManifest(directory.Path));

        StringAssert.Contains(error.Message, "\"star\" twice");
    }

    // ------------------------------------------------------------------ loading
    [TestMethod]
    public void Load_ReadsTheSceneFile_ResolvesTheBoxFaceAndTheNamedImage()
    {
        using TestTempDirectory directory = new();
        string faceHash = Convert.ToHexStringLower(BoxGlyphFontFace.Default.Identity.ContentHash);
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph", pageSize: "[200, 100]")));
        directory.WriteAllText("glyph/hello.dl.txt", GlyphScene(faceHash, "@swatch"));
        directory.WriteAllBytes("assets/swatch.png", s_abc);

        ConformanceScene scene = ConformanceScenes.Load(directory.Path, "hello");

        Assert.AreEqual("hello", scene.Info.Name);
        Assert.AreEqual(200f, scene.List.PageSize.Width);
        Assert.AreEqual(100f, scene.List.PageSize.Height);
        Assert.HasCount(1, scene.Assets);
        var expected = BlobId.Parse(AbcDigest, null);
        Assert.IsTrue(scene.Assets.TryGetValue(expected, out ReadOnlyMemory<byte> bytes), "The assets are keyed by the SHA-256 of the file.");
        CollectionAssert.AreEqual(s_abc, bytes.ToArray());

        // The canonical text carries the digest of the image and the identity of the face, which are all that the list knows of them.
        string text = PowerSharp.Graphics.Debug.DisplayListTextWriter.ToText(scene.List);
        StringAssert.Contains(text, "blob sha256:" + AbcDigest);
        StringAssert.Contains(text, "Face \"PowerSharp Box Glyph\"");
        StringAssert.Contains(text, "hash sha256:" + faceHash);
    }

    [TestMethod]
    public void Load_ADigestInTheScene_ResolvesToTheAssetWithThatHash()
    {
        using TestTempDirectory directory = new();
        string faceHash = Convert.ToHexStringLower(BoxGlyphFontFace.Default.Identity.ContentHash);
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph", pageSize: "[200, 100]")));
        directory.WriteAllText("glyph/hello.dl.txt", GlyphScene(faceHash, "sha256:" + AbcDigest));
        directory.WriteAllBytes("assets/any_name.png", s_abc);
        directory.WriteAllBytes("assets/other.png", [1, 2, 3]);

        ConformanceScene scene = ConformanceScenes.Load(directory.Path, "hello");

        Assert.HasCount(1, scene.Assets);
        CollectionAssert.AreEqual(s_abc, scene.Assets[BlobId.Parse(AbcDigest, null)].ToArray());
    }

    [TestMethod]
    public void Load_ADigestWithoutAssetFile_IsReported()
    {
        using TestTempDirectory directory = new();
        string faceHash = Convert.ToHexStringLower(BoxGlyphFontFace.Default.Identity.ContentHash);
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph", pageSize: "[200, 100]")));
        directory.WriteAllText("glyph/hello.dl.txt", GlyphScene(faceHash, "sha256:" + AbcDigest));
        directory.WriteAllBytes("assets/other.png", [1, 2, 3]);

        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => ConformanceScenes.Load(directory.Path, "hello"));

        StringAssert.Contains(error.Message, "glyph/hello.dl.txt");
        StringAssert.Contains(error.Message, AbcDigest);
    }

    [TestMethod]
    public void EveryImageOfTheLibrary_HasItsFile()
    {
        int images = 0;
        foreach (ConformanceSceneInfo info in ConformanceScenes.All)
        {
            images += ConformanceScenes.Load(info.Name).Assets.Count;
        }

        Assert.IsGreaterThanOrEqualTo(14, images);
    }

    [TestMethod]
    public void Load_AFaceOfAnotherFamilyWeightAndStyle_IsResolvedWhenItsHashIsRight()
    {
        using TestTempDirectory directory = new();
        string hash = Convert.ToHexStringLower(new BoxGlyphFontFace("Other Family", 700, PowerSharp.Graphics.Text.FontFaceStyle.Italic, 1).Identity.ContentHash);
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph", pageSize: "[200, 100]")));
        directory.WriteAllText(
            "glyph/hello.dl.txt",
            GlyphScene(hash, "sha256:" + AbcDigest).Replace("\"PowerSharp Box Glyph\" weight 400 stretch Normal style Normal index 0", "\"Other Family\" weight 700 stretch Normal style Italic index 1", StringComparison.Ordinal));
        directory.WriteAllBytes("assets/swatch.png", s_abc);

        ConformanceScene scene = ConformanceScenes.Load(directory.Path, "hello");

        StringAssert.Contains(PowerSharp.Graphics.Debug.DisplayListTextWriter.ToText(scene.List), "Face \"Other Family\" weight 700 stretch Normal style Italic index 1 hash sha256:" + hash);
    }

    [TestMethod]
    public void Load_AFaceWhoseHashIsNotThatOfTheBoxFace_IsReportedWithTheFileAndLine()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph", pageSize: "[200, 100]")));
        directory.WriteAllText("glyph/hello.dl.txt", GlyphScene(new string('0', 64), "sha256:" + AbcDigest));

        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => ConformanceScenes.Load(directory.Path, "hello"));

        StringAssert.Contains(error.Message, "glyph/hello.dl.txt");
        StringAssert.Contains(error.Message, "line 6, column 9");
    }

    [TestMethod]
    public void Load_ANameThatHasNoAssetFile_IsReported()
    {
        using TestTempDirectory directory = new();
        string faceHash = Convert.ToHexStringLower(BoxGlyphFontFace.Default.Identity.ContentHash);
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph", pageSize: "[200, 100]")));
        directory.WriteAllText("glyph/hello.dl.txt", GlyphScene(faceHash, "@missing"));
        directory.WriteAllBytes("assets/swatch.png", s_abc);

        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => ConformanceScenes.Load(directory.Path, "hello"));

        StringAssert.Contains(error.Message, "glyph/hello.dl.txt");
        StringAssert.Contains(error.Message, "missing");
    }

    [TestMethod]
    public void Load_AssetNameMatchesTheWholeNameAndNotAPrefix()
    {
        using TestTempDirectory directory = new();
        string faceHash = Convert.ToHexStringLower(BoxGlyphFontFace.Default.Identity.ContentHash);
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph", pageSize: "[200, 100]")));
        directory.WriteAllText("glyph/hello.dl.txt", GlyphScene(faceHash, "@swatch"));
        directory.WriteAllBytes("assets/swatch2.png", s_abc);
        directory.WriteAllBytes("assets/swatch.v2.png", s_abc);

        _ = Assert.ThrowsExactly<InvalidDataException>(() => ConformanceScenes.Load(directory.Path, "hello"));
    }

    [TestMethod]
    public void Load_TwoAssetFilesWithOneName_AreAmbiguous()
    {
        using TestTempDirectory directory = new();
        string faceHash = Convert.ToHexStringLower(BoxGlyphFontFace.Default.Identity.ContentHash);
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph", pageSize: "[200, 100]")));
        directory.WriteAllText("glyph/hello.dl.txt", GlyphScene(faceHash, "@swatch"));
        directory.WriteAllBytes("assets/swatch.png", s_abc);
        directory.WriteAllBytes("assets/swatch.jpg", s_abc);

        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => ConformanceScenes.Load(directory.Path, "hello"));

        StringAssert.Contains(error.Message, "ambiguous");
    }

    [TestMethod]
    public void Load_APageThatDiffersFromTheManifest_IsReported()
    {
        using TestTempDirectory directory = new();
        string faceHash = Convert.ToHexStringLower(BoxGlyphFontFace.Default.Identity.ContentHash);
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph", pageSize: "[200, 101]")));
        directory.WriteAllText("glyph/hello.dl.txt", GlyphScene(faceHash, "sha256:" + AbcDigest));

        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => ConformanceScenes.Load(directory.Path, "hello"));

        StringAssert.Contains(error.Message, "200 x 100");
        StringAssert.Contains(error.Message, "200 x 101");
    }

    [TestMethod]
    public void Load_AListedSceneWithoutAFile_IsReported()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph")));

        FileNotFoundException error = Assert.ThrowsExactly<FileNotFoundException>(() => ConformanceScenes.Load(directory.Path, "hello"));

        StringAssert.Contains(error.Message, "glyph/hello.dl.txt");
    }

    [TestMethod]
    public void Load_AnUnknownName_IsReported()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph")));

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => ConformanceScenes.Load(directory.Path, "nothing"));

        StringAssert.Contains(error.Message, "nothing");
    }

    [TestMethod]
    public void Load_ATextError_NamesTheFileTheLineAndTheColumn()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph", pageSize: "[10, 10]")));
        directory.WriteAllText("glyph/hello.dl.txt", "psdl-text 1\npage Slide 0 \"\"\nsize 10 10\nbackground none\nFillPath nowhere nothing NonZero\n");

        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => ConformanceScenes.Load(directory.Path, "hello"));

        StringAssert.Contains(error.Message, "glyph/hello.dl.txt");
        Assert.IsInstanceOfType<PowerSharp.Graphics.Debug.DisplayListTextException>(error.InnerException);
    }

    // ------------------------------------------------------------------ unlisted files
    [TestMethod]
    public void FindUnlistedFiles_ReportsEveryDlTxtFileThatTheManifestDoesNotName()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph")));
        directory.WriteAllText("glyph/hello.dl.txt", "x");
        directory.WriteAllText("glyph/stray.dl.txt", "x");
        directory.WriteAllText("glyph/hello.received.dl.txt", "x");
        directory.WriteAllText("fill/other.dl.txt", "x");
        directory.WriteAllText("fill/notes.md", "x");
        directory.WriteAllText("assets/odd.dl.txt", "x");

        IReadOnlyList<string> unlisted = ConformanceScenes.FindUnlistedFiles(directory.Path);

        CollectionAssert.AreEqual(
            s_unlistedPaths,
            new List<string>(unlisted));
    }

    [TestMethod]
    public void FindUnlistedFiles_WhenEveryFileIsListed_IsEmpty()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", Manifest(Entry("hello", "glyph"), Entry("star", "fill")));
        directory.WriteAllText("glyph/hello.dl.txt", "x");
        directory.WriteAllText("fill/star.dl.txt", "x");

        Assert.IsEmpty(ConformanceScenes.FindUnlistedFiles(directory.Path));
    }

    // ------------------------------------------------------------------ catalog (T03.12.08)
    [TestMethod]
    [Requirement("RR-DLS-002")]
    public void RealLibrary_Catalog_ListsEveryScene_WithItsPageSizeToleranceAndResolutions()
    {
        string catalog = File.ReadAllText(System.IO.Path.Combine(ConformanceScenes.SceneDirectory, "..", "..", CatalogPath));

        List<string> problems = CheckCatalog(ConformanceScenes.All, catalog);

        Assert.IsEmpty(problems, CatalogPath + " disagrees with the manifest: " + string.Join("; ", problems));
    }

    [TestMethod]
    public void Catalog_ThatMatchesTheManifest_HasNoProblems()
    {
        List<string> problems = CheckCatalog(CatalogScenes(), CatalogText());

        Assert.IsEmpty(problems);
    }

    [TestMethod]
    public void Catalog_WithoutARowForAScene_NamesTheScene()
    {
        string catalog = CatalogText().Replace("| `far-corner` | 4032 x 4032.5 | DPIs 72, 300 | Far. |\n", string.Empty, StringComparison.Ordinal);

        List<string> problems = CheckCatalog(CatalogScenes(), catalog);

        AssertOneProblem("\"far-corner\" has no row", problems);
    }

    [TestMethod]
    public void Catalog_WithARowForAnUnknownScene_NamesTheRow()
    {
        string catalog = CatalogText() + "| `ghost` | 10 x 10 | A scene that the manifest does not list. | 6.1 |\n";

        List<string> problems = CheckCatalog(CatalogScenes(), catalog);

        AssertOneProblem("\"ghost\" is not in the manifest", problems);
    }

    [TestMethod]
    public void Catalog_WithTheSameSceneTwice_ReportsTheSecondRow()
    {
        string catalog = CatalogText() + "| `star` | 120 x 120 | integer-exact again. | 6.1 |\n";

        List<string> problems = CheckCatalog(CatalogScenes(), catalog);

        AssertOneProblem("\"star\" has two rows", problems);
    }

    [TestMethod]
    public void Catalog_WithAWrongPageSize_ReportsThePage()
    {
        string catalog = CatalogText().Replace("4032 x 4032.5", "4032 x 4032", StringComparison.Ordinal);

        List<string> problems = CheckCatalog(CatalogScenes(), catalog);

        AssertOneProblem("\"far-corner\" lists the page 4032 x 4032, the manifest says 4032 x 4032.5", problems);
    }

    [TestMethod]
    public void Catalog_WithoutAPageSize_ReportsTheRow()
    {
        string catalog = CatalogText().Replace("| `far-corner` | 4032 x 4032.5 |", "| `far-corner` | wide |", StringComparison.Ordinal);

        List<string> problems = CheckCatalog(CatalogScenes(), catalog);

        AssertOneProblem("\"far-corner\" has no page size in its second cell", problems);
    }

    [TestMethod]
    public void Catalog_ThatForgetsOrInventsTheIntegerExactClass_ReportsIt()
    {
        string forgotten = CatalogText().Replace("integer-exact. | 6.1", "Exact. | 6.1", StringComparison.Ordinal);
        string invented = CatalogText().Replace("| Far. |", "| Far, integer-exact. |", StringComparison.Ordinal);

        AssertOneProblem("\"star\" is integer-exact in the manifest and its row does not say so", CheckCatalog(CatalogScenes(), forgotten));
        AssertOneProblem("\"far-corner\" says integer-exact and the manifest does not", CheckCatalog(CatalogScenes(), invented));
    }

    [TestMethod]
    public void Catalog_ThatForgetsOrInventsTheReducedResolutions_ReportsIt()
    {
        string forgotten = CatalogText().Replace("DPIs 72, 300 | Far.", "Far.", StringComparison.Ordinal);
        string invented = CatalogText().Replace("A star, integer-exact.", "A star, DPIs 72, 96, 300, integer-exact.", StringComparison.Ordinal);

        AssertOneProblem("\"far-corner\" renders at 72, 300 DPI in the manifest and its row does not say \"DPIs 72, 300\"", CheckCatalog(CatalogScenes(), forgotten));
        AssertOneProblem("\"star\" renders at every DPI in the manifest and its row names DPIs", CheckCatalog(CatalogScenes(), invented));
    }

    [TestMethod]
    public void Catalog_RowsOfTheOperatorTables_NeedNoPageSize()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("scenes.json", Manifest(Entry("composite-operator-xor", "composite", pageSize: "[138, 72]")));
        IReadOnlyList<ConformanceSceneInfo> scenes = ConformanceScenes.ReadManifest(directory.Path);

        Assert.IsEmpty(CheckCatalog(scenes, "| `composite-operator-xor` | `Xor` | The source where there is no backdrop. |\n"));
    }

    [TestMethod]
    public void Catalog_ProseAndHeaderLines_AreNotRows()
    {
        string catalog = "# Catalog\n\n| Scene | Page (pt) | What | Rule |\n|---|---|---|---|\n| 6.1 | Coverage. |\n" + CatalogText();

        Assert.IsEmpty(CheckCatalog(CatalogScenes(), catalog));
    }

    // ------------------------------------------------------------------ helpers
    private static void AssertOneProblem(string expected, List<string> problems)
    {
        Assert.HasCount(1, problems, string.Join("; ", problems));
        Assert.AreEqual(expected, problems[0]);
    }

    // The two scenes of the hand-made catalog tests: one integer-exact, one with the reduced resolutions and a fractional page height.
    private static IReadOnlyList<ConformanceSceneInfo> CatalogScenes()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText(
            "scenes.json",
            Manifest(
                Entry("star", "fill", pageSize: "[120, 120]", tolerance: "integer-exact"),
                Entry("far-corner", "fill", pageSize: "[4032, 4032.5]", dpis: "[72, 300]")));
        return ConformanceScenes.ReadManifest(directory.Path);
    }

    private static string CatalogText()
    {
        return "# Catalog\n\n| Scene | Page (pt) | What it checks | Rule |\n|---|---|---|---|\n"
            + "| `star` | 120 x 120 | A star, integer-exact. | 6.1 |\n"
            + "| `far-corner` | 4032 x 4032.5 | DPIs 72, 300 | Far. |\n";
    }

    // The rows of the catalog are the lines whose first cell is a scene name in backticks. Every scene of the manifest must have exactly one row,
    // every row must name a scene of the manifest, the page size cell (the second cell, except in the operator tables) must be the page of the
    // manifest, and the row must say "integer-exact" and "DPIs a, b" exactly when the manifest entry is integer-exact or lists fewer resolutions.
    private static List<string> CheckCatalog(IReadOnlyList<ConformanceSceneInfo> scenes, string catalog)
    {
        var problems = new List<string>();
        var rows = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (string line in catalog.Split('\n'))
        {
            string[] cells = line.TrimEnd('\r').Split('|');
            if (cells.Length < 3 || cells[0].Length != 0)
            {
                continue;
            }

            string first = cells[1].Trim();
            if (first.Length < 3 || first[0] != '`' || first[^1] != '`')
            {
                continue;
            }

            string name = first[1..^1];
            if (!rows.TryAdd(name, cells))
            {
                problems.Add($"\"{name}\" has two rows");
            }
        }

        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (ConformanceSceneInfo info in scenes)
        {
            _ = known.Add(info.Name);
            if (!rows.TryGetValue(info.Name, out string[]? cells))
            {
                problems.Add($"\"{info.Name}\" has no row");
                continue;
            }

            string page = FormattableString.Invariant($"{info.PageWidth:R} x {info.PageHeight:R}");
            string listed = cells[2].Trim();
            if (listed.Length > 0 && char.IsAsciiDigit(listed[0]))
            {
                if (!string.Equals(listed, page, StringComparison.Ordinal))
                {
                    problems.Add($"\"{info.Name}\" lists the page {listed}, the manifest says {page}");
                }
            }
            else if (!info.Name.StartsWith("composite-operator-", StringComparison.Ordinal))
            {
                problems.Add($"\"{info.Name}\" has no page size in its second cell");
            }

            string row = string.Join("|", cells);
            bool integerExact = info.Tolerance == ConformanceTolerance.IntegerExact;
            if (integerExact && !row.Contains("integer-exact", StringComparison.Ordinal))
            {
                problems.Add($"\"{info.Name}\" is integer-exact in the manifest and its row does not say so");
            }
            else if (!integerExact && row.Contains("integer-exact", StringComparison.Ordinal))
            {
                problems.Add($"\"{info.Name}\" says integer-exact and the manifest does not");
            }

            if (info.Dpis.Count == ConformanceScenes.Dpis.Count)
            {
                if (row.Contains("DPIs ", StringComparison.Ordinal))
                {
                    problems.Add($"\"{info.Name}\" renders at every DPI in the manifest and its row names DPIs");
                }
            }
            else
            {
                string dpis = string.Join(", ", info.Dpis);
                if (!row.Contains("DPIs " + dpis, StringComparison.Ordinal))
                {
                    problems.Add($"\"{info.Name}\" renders at {dpis} DPI in the manifest and its row does not say \"DPIs {dpis}\"");
                }
            }
        }

        foreach (string name in rows.Keys)
        {
            if (!known.Contains(name))
            {
                problems.Add($"\"{name}\" is not in the manifest");
            }
        }

        return problems;
    }

    // A glyph scene in non-canonical form (a comment, indentation, an @name blob), with the hash of the face and the blob reference as parameters.
    private static string GlyphScene(string faceHash, string blob)
    {
        var text = new StringBuilder();
        _ = text.Append("psdl-text 1\n");
        _ = text.Append("page Slide 0 \"\"\n");
        _ = text.Append("size 200 100\n");
        _ = text.Append("background none\n");
        _ = text.Append("// a face, a run of two glyphs and an image\n");
        _ = text.Append("face1 = Face \"PowerSharp Box Glyph\" weight 400 stretch Normal style Normal index 0 hash sha256:").Append(faceHash).Append('\n');
        _ = text.Append("run1 = GlyphRun {\n  face face1\n  em 24\n  origin (10 50)\n  text \"Hi\"\n  glyph 43 14.4 (0 0) 0 1\n  glyph 44 14.4 (0 0) 1 1\n}\n");
        _ = text.Append("paint1 = Solid rgba(0 0 0 1)\n");
        _ = text.Append("DrawGlyphRun run1 fill paint1\n");
        _ = text.Append("img1 = Raster blob ").Append(blob).Append(" format Png size 1 1\n");
        _ = text.Append("DrawImage img1 [20 0 0 20 100 10] interpolation HighQuality opacity 1\n");
        return text.ToString();
    }

    private static string Entry(string name, string category, string pageSize = "[200, 100]", string? dpis = null, string tolerance = "parity", string purpose = "A purpose.")
    {
        string dpiProperty = dpis is null ? string.Empty : ", \"dpis\": " + dpis;
        return $"{{ \"name\": \"{name}\", \"category\": \"{category}\", \"file\": \"{category}/{name}.dl.txt\", \"pageSize\": {pageSize}{dpiProperty}, \"tolerance\": \"{tolerance}\", \"purpose\": \"{purpose}\" }}";
    }

    // Replaces the value of a property of an entry made by Entry, or adds the property when the entry has none of that name.
    private static string ReplaceProperty(string entry, string property, string value)
    {
        string key = "\"" + property + "\": ";
        int start = entry.IndexOf(key, StringComparison.Ordinal);
        if (start < 0)
        {
            return entry.Insert(entry.Length - 2, ", " + key + value);
        }

        int valueStart = start + key.Length;
        int depth = 0;
        int end = valueStart;
        while (end < entry.Length)
        {
            char c = entry[end];
            if (c == '[' || c == '{')
            {
                depth++;
            }
            else if (c == ']' || c == '}')
            {
                if (depth == 0)
                {
                    break;
                }

                depth--;
            }
            else if (c == ',' && depth == 0)
            {
                break;
            }
            else if (c == '"')
            {
                end = entry.IndexOf('"', end + 1);
            }

            end++;
        }

        return string.Concat(entry.AsSpan(0, valueStart), value, entry.AsSpan(end).TrimStart());
    }

    private static string Manifest(params string[] scenes)
    {
        return "{ \"format\": \"powersharp-conformance-scenes\", \"version\": 1, \"description\": \"Test library.\", \"scenes\": [" + string.Join(", ", scenes) + "] }";
    }
}
