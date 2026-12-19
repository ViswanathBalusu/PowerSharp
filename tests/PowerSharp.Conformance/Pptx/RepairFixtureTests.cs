// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// The fixture suite of the repair catalog (T21.11.04, FR-PPTX-241, TR-PPTX-010, spec 21 section 6.10): <c>corpus/fixtures/repairs/manifest.json</c> describes one damaged PPTX package
/// for each row of the catalog (and one per kind of damage where a row names several) with its size, SHA-256, license, provenance and the repairs that a load must report, under the
/// repair policy and under <see cref="RepairPolicy.Strict"/>. The packages are not committed (FR-TST-040, as for <c>corpus/damaged</c> and <c>corpus/bombs</c>): <c>RepairFixturePackages</c>
/// builds them in memory, and this project compiles that generator (and <c>RepairDeck</c>, which it uses) from <c>tests/PowerSharp.Tests</c>, as T10.03.07 does with its deck source. Both
/// use only the independent OPC builder of the test utilities, so neither needs an internal of the library.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this class checks.</b> That the catalog of the manifest is the table of the chapter (read from <c>docs/spec/21-pptx-io.md</c>, not from the code), that every row has a fixture
/// or is on the explicit list of rows without one, that the generated packages are the ones the manifest describes (size and SHA-256) and stay small, that each package holds the damage that its description names (read
/// with <see cref="ZipArchive"/>, never with the code under test), and, once the loader exists, that <see cref="Presentation.Load(ReadOnlyMemory{byte}, LoadOptions?)"/> reports the repairs
/// and fails under the strict policy as the manifest says.
/// </para>
/// <para>
/// <b>What is checked elsewhere.</b> The stages of the reader are internal, and no assembly grants <c>InternalsVisibleTo</c> to this project (FR-TST-010), so the repairs themselves are
/// checked by <c>RepairFixtureSuiteTests</c> in <c>tests/PowerSharp.Tests</c>, which drives each of these packages through the real stages in the documented order.
/// While <c>PptxFormat.Read</c> throws <see cref="FeatureNotSupportedException"/> (the loader of S21.04), the end-to-end test of each fixture here ends as inconclusive, with the reason;
/// it is not a pass.
/// </para>
/// </remarks>
[TestClass]
[Requirement("FR-PPTX-240")]
[Requirement("FR-PPTX-241")]
[Requirement("TR-PPTX-010")]
public sealed class RepairFixtureTests
{
    private const string CatalogHeading = "### 6.10 Repair catalog";

    private static readonly Lazy<string> s_root = new(FindRoot);

    private static readonly Lazy<JsonDocument> s_manifest = new(static () => JsonDocument.Parse(File.ReadAllText(Path.Combine(FolderPath(), "manifest.json"))));

    /// <summary>The identifiers of the fixtures of the manifest, one test case each.</summary>
    public static IEnumerable<object[]> FixtureIds => s_manifest.Value.RootElement.GetProperty("fixtures").EnumerateArray().Select(static f => new object[] { f.GetProperty("id").GetString()! });

    // ---- the catalog ------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ManifestRows_AreTheRowsOfTheTableInTheChapter()
    {
        (string Code, string Trigger, bool StrictFails)[] spec = ReadSpecTable();
        (string Code, string Trigger, bool StrictFails)[] manifest =
        [
            .. s_manifest.Value.RootElement.GetProperty("rows").EnumerateArray().Select(static r => (r.GetProperty("code").GetString()!, r.GetProperty("trigger").GetString()!, r.GetProperty("strictFails").GetBoolean())),
        ];

        Assert.IsNotEmpty(spec, "The table of section 6.10 was not found in docs/spec/21-pptx-io.md.");
        CollectionAssert.AreEqual(spec, manifest);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void EveryRow_HasAFixture_OrIsOnTheListOfRowsWithoutOne()
    {
        JsonElement root = s_manifest.Value.RootElement;
        HashSet<string> fixtureIds = [.. root.GetProperty("fixtures").EnumerateArray().Select(static f => f.GetProperty("id").GetString()!)];
        HashSet<string> withoutFixture = [.. root.GetProperty("notExercised").EnumerateArray().SelectMany(static n => n.GetProperty("withoutFixture").EnumerateArray().Select(static c => c.GetString()!))];

        foreach (JsonElement row in root.GetProperty("rows").EnumerateArray())
        {
            string code = row.GetProperty("code").GetString()!;
            string[] ids = [.. row.GetProperty("fixtures").EnumerateArray().Select(static f => f.GetString()!)];
            foreach (string id in ids)
            {
                Assert.Contains(id, fixtureIds, code + " names the fixture " + id + ", which is not in the list of fixtures.");
            }

            if (ids.Length == 0)
            {
                Assert.Contains(code, withoutFixture, "The row " + code + " has no fixture and is not on the list of rows without one.");
            }
            else
            {
                Assert.DoesNotContain(code, withoutFixture, "The row " + code + " has a fixture but is listed as having none.");
            }
        }

        foreach (JsonElement fixture in root.GetProperty("fixtures").EnumerateArray())
        {
            string id = fixture.GetProperty("id").GetString()!;
            string code = fixture.GetProperty("code").GetString()!;
            JsonElement row = root.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("code").GetString() == code);
            Assert.IsTrue(row.GetProperty("fixtures").EnumerateArray().Any(f => f.GetString() == id), id + " is not listed under its row " + code + ".");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void EveryNotExercisedItem_SaysWhyAndWhereItIsTracked()
    {
        JsonElement items = s_manifest.Value.RootElement.GetProperty("notExercised");

        Assert.IsGreaterThan(0, items.GetArrayLength(), "The end-to-end load of the fixtures is not exercised until the loader exists, which the list must say.");
        foreach (JsonElement item in items.EnumerateArray())
        {
            string scope = item.GetProperty("scope").GetString()!;
            Assert.IsFalse(string.IsNullOrWhiteSpace(scope));
            Assert.IsGreaterThan(40, item.GetProperty("reason").GetString()!.Length, scope + ": the reason is too short to be one.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(item.GetProperty("tracked").GetString()), scope + ": where it is tracked.");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void StrictExpectations_FollowTheStrictFailsColumnOfTheTable()
    {
        (string Code, string Trigger, bool StrictFails)[] spec = ReadSpecTable();
        foreach (JsonElement fixture in s_manifest.Value.RootElement.GetProperty("fixtures").EnumerateArray())
        {
            string id = fixture.GetProperty("id").GetString()!;
            string code = fixture.GetProperty("code").GetString()!;
            JsonElement strict = fixture.GetProperty("expected").GetProperty("strict");
            if (spec.Single(r => r.Code == code).StrictFails)
            {
                Assert.AreEqual("fails", strict.GetProperty("outcome").GetString(), id);
                Assert.AreEqual(code, strict.GetProperty("code").GetString(), id);
            }
            else
            {
                Assert.AreEqual("completes", strict.GetProperty("outcome").GetString(), id + ": the row is not marked strict fails.");
                JsonElement repairs = strict.GetProperty("repairs");
                Assert.IsTrue(repairs.EnumerateArray().Any(r => r.GetProperty("code").GetString() == code), id + ": the strict load still reports the repair of its row.");
            }
        }
    }

    // ---- the packages ------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void GeneratedPackages_AreTheOnesTheManifestDescribes_AndSmall()
    {
        JsonElement root = s_manifest.Value.RootElement;
        long maxFixture = root.GetProperty("limits").GetProperty("maxFixtureBytes").GetInt64();
        long maxTotal = root.GetProperty("limits").GetProperty("maxTotalBytes").GetInt64();
        List<string> names = [];
        long total = 0;

        foreach (JsonElement fixture in root.GetProperty("fixtures").EnumerateArray())
        {
            string id = fixture.GetProperty("id").GetString()!;
            string file = fixture.GetProperty("file").GetString()!;
            names.Add(file);
            Assert.AreEqual(id + ".pptx", file, "The file is named after the fixture.");
            byte[] bytes = Package(id);
            CollectionAssert.AreEqual(bytes, RepairFixturePackages.Build(id), id + ": two builds of the package differ.");
            total += bytes.Length;

            Assert.AreEqual(fixture.GetProperty("size").GetInt64(), bytes.Length, id + ": size.");
            Assert.AreEqual(fixture.GetProperty("sha256").GetString(), Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), id + ": SHA-256.");
            Assert.IsLessThanOrEqualTo(maxFixture, bytes.Length, id + " is larger than the limit of the manifest.");
            Assert.AreEqual((byte)'P', bytes[0], id + ": a ZIP package starts with PK.");
            Assert.AreEqual((byte)'K', bytes[1], id + ": a ZIP package starts with PK.");
        }

        Assert.IsLessThanOrEqualTo(maxTotal, total, "The fixtures together are larger than the limit of the manifest.");
        Assert.AreEqual(names.Count, names.Distinct(StringComparer.Ordinal).Count(), "Fixture file names are unique.");
        Assert.AreEqual(0, Directory.GetFiles(FolderPath(), "*.pptx").Length, "A package is generated when the tests run and is not committed (FR-TST-040); delete the exported files.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Manifest_RecordsTheLicenseAndTheProvenanceOfEveryFixture()
    {
        JsonElement root = s_manifest.Value.RootElement;
        JsonElement provenance = root.GetProperty("provenance");

        Assert.AreEqual("team", provenance.GetProperty("source").GetString());
        Assert.AreEqual("MIT", provenance.GetProperty("license").GetString(), "Files the team made are MIT or CC0-1.0 (FR-TST-075).");
        Assert.IsTrue(provenance.GetProperty("redistributable").GetBoolean());
        foreach (string name in new[] { "application", "version", "build" })
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(provenance.GetProperty("producer").GetProperty(name).GetString()), "producer." + name);
        }

        foreach (string name in new[] { "origin", "privacy" })
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(provenance.GetProperty(name).GetString()), name);
        }

        foreach (JsonElement fixture in root.GetProperty("fixtures").EnumerateArray())
        {
            string id = fixture.GetProperty("id").GetString()!;
            Assert.AreEqual("team", fixture.GetProperty("source").GetString(), id);
            Assert.IsTrue(fixture.GetProperty("license").GetString() is "MIT" or "CC0-1.0", id + ": license.");
            Assert.AreEqual("none", fixture.GetProperty("attribution").GetString(), id);
            Assert.AreEqual("pptx", fixture.GetProperty("format").GetString(), id);
            Assert.StartsWith(fixture.GetProperty("code").GetString()!.ToLowerInvariant(), id, "The identifier starts with the code of its row.");
        }

        Assert.DoesNotContain("aspose", provenance.GetProperty("producer").GetProperty("application").GetString()!, StringComparison.OrdinalIgnoreCase, "A file made by that software is never added to the corpus (ADR-0006, FR-TST-074).");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void EveryFixture_HoldsTheDamageItsDescriptionNames()
    {
        // Each check reads the package with System.IO.Compression and looks for the damage in the bytes, so the fixtures are not trusted to be what their name says.
        foreach (JsonElement fixture in s_manifest.Value.RootElement.GetProperty("fixtures").EnumerateArray())
        {
            string id = fixture.GetProperty("id").GetString()!;
            using var stream = new MemoryStream(Package(id), writable: false);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            string contentTypes = Text(zip, "[Content_Types].xml");

            switch (id)
            {
                case "ps2101-part-without-content-type":
                    Assert.DoesNotContain("/ppt/slides/slide2.xml", contentTypes, id);
                    Assert.IsNotNull(zip.GetEntry("ppt/slides/slide2.xml"), id);
                    break;
                case "ps2102-content-type-mismatch":
                    StringAssert.Matches(contentTypes, new System.Text.RegularExpressions.Regex("PartName=\"/ppt/slides/slide2\\.xml\" ContentType=\"application/vnd\\.openxmlformats-officedocument\\.theme\\+xml\""), id);
                    break;
                case "ps2103-slide":
                    AssertNotWellFormed(zip, "ppt/slides/slide1.xml", id);
                    break;
                case "ps2103-notes-slide":
                    AssertNotWellFormed(zip, "ppt/notesSlides/notesSlide1.xml", id);
                    break;
                case "ps2103-layout":
                    AssertNotWellFormed(zip, "ppt/slideLayouts/slideLayout1.xml", id);
                    break;
                case "ps2103-master-unused":
                case "ps2103-master-with-slides":
                    AssertNotWellFormed(zip, id.EndsWith("unused", StringComparison.Ordinal) ? "ppt/slideMasters/slideMaster2.xml" : "ppt/slideMasters/slideMaster1.xml", id);
                    break;
                case "ps2103-theme":
                    AssertNotWellFormed(zip, "ppt/theme/theme1.xml", id);
                    break;
                case "ps2103-other-part":
                    AssertNotWellFormed(zip, "ppt/tags/tag1.xml", id);
                    break;
                case "ps2104-relationship-target-missing":
                    Assert.IsNull(zip.GetEntry("ppt/tags/tag1.xml"), id);
                    StringAssert.Contains(Text(zip, "ppt/slides/_rels/slide2.xml.rels"), "../tags/tag1.xml", StringComparison.Ordinal, id);
                    break;
                case "ps2105-part-names-equal-ignoring-case":
                    Assert.IsNotNull(zip.GetEntry("ppt/slides/slide1.xml"), id);
                    Assert.IsNotNull(zip.GetEntry("ppt/slides/Slide1.xml"), id);
                    Assert.IsLessThan(IndexOf(zip, "ppt/slides/Slide1.xml"), IndexOf(zip, "ppt/slides/slide1.xml"), id + ": the kept part comes first.");
                    break;
                case "ps2106-duplicate-relationship-id":
                    Assert.AreEqual(2, CountOf(Text(zip, "ppt/slides/_rels/slide2.xml.rels"), "Id=\"rId2\""), id);
                    break;
                case "ps2107-relationship-target-invalid":
                    StringAssert.Contains(Text(zip, "ppt/slides/_rels/slide2.xml.rels"), "Target=\"../../../outside.xml\"", StringComparison.Ordinal, id);
                    break;
                case "ps2108-unexpected-root-element":
                    StringAssert.Contains(Text(zip, "ppt/tags/tag1.xml"), "<p:cmLst ", StringComparison.Ordinal, id);
                    break;
                case "ps2108-main-part-not-a-presentation":
                    StringAssert.Contains(Text(zip, "ppt/presentation.xml"), "<p:sld ", StringComparison.Ordinal, id);
                    break;
                case "ps2109-id-list-repeats-a-target":
                    Assert.AreEqual(2, CountOf(Text(zip, "ppt/presentation.xml"), "r:id=\"rId5\""), id);
                    break;
                case "ps2110-non-ignorable-unknown-content":
                    StringAssert.Contains(Text(zip, "ppt/slides/slide2.xml"), "<u:Thing ", StringComparison.Ordinal, id);
                    Assert.DoesNotContain("Ignorable", Text(zip, "ppt/slides/slide2.xml"), id);
                    break;
                case "ps2111-alternate-content-unresolved":
                    string slide = Text(zip, "ppt/slides/slide2.xml");
                    StringAssert.Contains(slide, "<mc:AlternateContent>", StringComparison.Ordinal, id);
                    Assert.DoesNotContain("Fallback", slide, id);
                    break;
                case "ps2113-unreachable-part":
                    Assert.IsNotNull(zip.GetEntry("ppt/orphan.xml"), id);
                    Assert.DoesNotContain("orphan", string.Concat(zip.Entries.Where(static e => e.Name.EndsWith(".rels", StringComparison.Ordinal)).Select(e => Text(zip, e.FullName))), id);
                    break;
                case "ps2114-settings-parts-missing":
                    Assert.IsNull(zip.GetEntry("ppt/presProps.xml"), id);
                    Assert.IsNull(zip.GetEntry("ppt/viewProps.xml"), id);
                    Assert.IsNull(zip.GetEntry("ppt/tableStyles.xml"), id);
                    break;
                case "ps2118-variant-mismatch":
                    StringAssert.Contains(contentTypes, "presentation.macroEnabled.main+xml", StringComparison.Ordinal, id);
                    break;
                case "ps2119-slide-not-listed":
                    StringAssert.Contains(Text(zip, "ppt/_rels/presentation.xml.rels"), "slides/slide3.xml", StringComparison.Ordinal, id);
                    Assert.DoesNotContain("rId10", Text(zip, "ppt/presentation.xml"), id);
                    break;
                case "ps2120-layout-not-listed":
                    StringAssert.Contains(Text(zip, "ppt/slides/_rels/slide2.xml.rels"), "slideLayout4.xml", StringComparison.Ordinal, id);
                    Assert.DoesNotContain("slideLayout4.xml", Text(zip, "ppt/slideMasters/_rels/slideMaster1.xml.rels"), id);
                    break;
                case "ps2121-master-without-layouts":
                    Assert.DoesNotContain("sldLayoutIdLst", Text(zip, "ppt/slideMasters/slideMaster2.xml"), id);
                    break;
                default:
                    Assert.Fail("The fixture " + id + " has no check of its damage in this test; add one.");
                    break;
            }
        }
    }

    // ---- through the public entry point ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DynamicData(nameof(FixtureIds))]
    [TestCategory(TestCategories.Integration)]
    public void Fixture_LoadedThroughPresentationLoad_ReportsTheRepairsOfItsRow(string id)
    {
        JsonElement fixture = FixtureOf(id);
        byte[] package = Package(id);
        JsonElement expected = fixture.GetProperty("expected").GetProperty("repair");

        if (expected.GetProperty("outcome").GetString() == "fails")
        {
            CorruptDocumentException thrown = ThrowsOrInconclusive(() => Presentation.Load(package, new LoadOptions { Format = DocumentFormat.Pptx }), id);
            Assert.AreEqual(expected.GetProperty("code").GetString(), thrown.Code.Value, id);
            return;
        }

        using Presentation presentation = LoadOrInconclusive(package, RepairPolicy.Repair, id);
        (string Code, string Part, int Occurrences)[] repairs = [.. presentation.LoadReport.Repairs.Select(static r => (r.Code.Value, r.PartName, r.Occurrences))];
        (string Code, string Part, int Occurrences)[] wanted =
        [
            .. expected.GetProperty("repairs").EnumerateArray().Select(static r => (r.GetProperty("code").GetString()!, r.GetProperty("part").GetString()!, r.GetProperty("occurrences").GetInt32())),
        ];

        CollectionAssert.AreEqual(wanted, repairs, id + ": the load report lists the repairs of the manifest.");
    }

    [TestMethod]
    [DynamicData(nameof(FixtureIds))]
    [TestCategory(TestCategories.Integration)]
    public void Fixture_LoadedWithTheStrictPolicy_FailsWhereTheRowSaysStrictFails(string id)
    {
        JsonElement fixture = FixtureOf(id);
        byte[] package = Package(id);
        JsonElement expected = fixture.GetProperty("expected").GetProperty("strict");

        if (expected.GetProperty("outcome").GetString() == "fails")
        {
            CorruptDocumentException thrown = ThrowsOrInconclusive(() => Presentation.Load(package, new LoadOptions { Format = DocumentFormat.Pptx, Repair = RepairPolicy.Strict }), id);
            Assert.AreEqual(expected.GetProperty("code").GetString(), thrown.Code.Value, id);
            return;
        }

        using Presentation presentation = LoadOrInconclusive(package, RepairPolicy.Strict, id);
        string[] codes = [.. presentation.LoadReport.Repairs.Select(static r => r.Code.Value)];
        string[] wanted = [.. expected.GetProperty("repairs").EnumerateArray().Select(static r => r.GetProperty("code").GetString()!)];
        CollectionAssert.AreEqual(wanted, codes, id + ": the strict load repairs as the repairing one does.");
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------------------------------------------------

    private static Presentation LoadOrInconclusive(byte[] package, RepairPolicy policy, string id)
    {
        try
        {
            return Presentation.Load(package, new LoadOptions { Format = DocumentFormat.Pptx, Repair = policy });
        }
        catch (FeatureNotSupportedException exception)
        {
            Assert.Inconclusive(NotWired(id, exception));
            throw;
        }
    }

    private static CorruptDocumentException ThrowsOrInconclusive(Action load, string id)
    {
        try
        {
            load();
        }
        catch (FeatureNotSupportedException exception)
        {
            Assert.Inconclusive(NotWired(id, exception));
        }
        catch (CorruptDocumentException exception)
        {
            return exception;
        }

        Assert.Fail(id + ": the load was expected to fail with CorruptDocumentException and did not.");
        throw new InvalidOperationException("Not reached.");
    }

    private static string NotWired(string id, FeatureNotSupportedException exception)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{id}: PPTX load is not wired to the presentation model yet (PptxFormat.Read throws {exception.Code}; the whole-package loader of S21.04). The repairs of this fixture are checked through the real stages by RepairFixtureSuiteTests in tests/PowerSharp.Tests, which is not an end-to-end check. {exception.Message}");
    }

    private static byte[] Package(string id)
    {
        return RepairFixturePackages.Build(id);
    }

    private static JsonElement FixtureOf(string id)
    {
        return s_manifest.Value.RootElement.GetProperty("fixtures").EnumerateArray().Single(f => f.GetProperty("id").GetString() == id);
    }

    private static (string Code, string Trigger, bool StrictFails)[] ReadSpecTable()
    {
        string[] lines = File.ReadAllLines(Path.Combine(s_root.Value, "docs", "spec", "21-pptx-io.md"));
        int heading = Array.FindIndex(lines, static l => l.StartsWith(CatalogHeading, StringComparison.Ordinal));
        Assert.IsGreaterThanOrEqualTo(0, heading, "The heading '" + CatalogHeading + "' was not found.");
        List<(string, string, bool)> rows = [];
        for (int i = heading + 1; i < lines.Length && !lines[i].StartsWith('#'); i++)
        {
            if (!lines[i].StartsWith("| PS", StringComparison.Ordinal))
            {
                continue;
            }

            string[] cells = lines[i].Split('|', StringSplitOptions.TrimEntries);

            // cells: "", code, trigger, repair, strict, "".
            rows.Add((cells[1], cells[2].Replace("`", string.Empty, StringComparison.Ordinal), string.Equals(cells[4], "Yes", StringComparison.Ordinal)));
        }

        return [.. rows];
    }

    private static string Text(ZipArchive zip, string name)
    {
        ZipArchiveEntry entry = zip.GetEntry(name) ?? throw new AssertFailedException("The package has no entry " + name + ".");
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void AssertNotWellFormed(ZipArchive zip, string name, string id)
    {
        string text = Text(zip, name);
        bool failed = false;
        try
        {
            using var reader = System.Xml.XmlReader.Create(new StringReader(text));
            while (reader.Read())
            {
            }
        }
        catch (System.Xml.XmlException)
        {
            failed = true;
        }

        Assert.IsTrue(failed, id + ": " + name + " is well-formed XML.");
    }

    private static int IndexOf(ZipArchive zip, string name)
    {
        return zip.Entries.ToList().FindIndex(e => string.Equals(e.FullName, name, StringComparison.Ordinal));
    }

    private static int CountOf(string text, string value)
    {
        int count = 0;
        for (int at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string FolderPath()
    {
        return Path.Combine(s_root.Value, "corpus", "fixtures", "repairs");
    }

    private static string FindRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("No directory above " + AppContext.BaseDirectory + " holds PowerSharp.slnx.");
    }
}
