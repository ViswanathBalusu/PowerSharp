// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Repairs;

/// <summary>
/// The fixture suite of the repair catalog (T21.11.04, FR-PPTX-241, TR-PPTX-010): every row of spec 21 section 6.10 has a package, built in memory by <see cref="RepairFixturePackages"/> and described by <c>corpus/fixtures/repairs/manifest.json</c>, that the real
/// stages of the reader repair with the code of the row under <see cref="RepairPolicy.Repair"/> and that <see cref="RepairPolicy.Strict"/> refuses where the row says "strict fails".
/// </summary>
/// <remarks>
/// <para>
/// The whole-package loader of S21.04 does not exist yet (<c>PptxFormat.Read</c> throws <see cref="FeatureNotSupportedException"/>), so each generated package is driven through the
/// stages in the order of the reader (<see cref="RepairLoad.RunFixture"/>: variant of the main part, package repairs, the main part, the structure findings, the masters, the layouts,
/// the slides, the layouts that no master lists, the blank layouts, the notes slides, the other parts). The packages are not committed (FR-TST-040, as for <c>corpus/damaged</c> and
/// <c>corpus/bombs</c>): the tests build them and check their size and SHA-256 against the committed manifest. The Conformance project cannot see these internals (FR-TST-010), so the
/// end-to-end check through <c>Presentation.Load</c> lives there (<c>RepairFixtureTests</c>), compiles the same generator in and reads the same manifest.
/// </para>
/// <para>
/// The expected repairs, parts and codes are written out in the catalog from the damage that each package contains, not read from the reader. The rows are written out from the table of
/// the chapter and compared with <see cref="RepairCatalog"/>, which the loader uses.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-240")]
[Requirement("FR-PPTX-241")]
[Requirement("TR-PPTX-010")]
public sealed class RepairFixtureSuiteTests
{
    private const string RegenerateVariable = "POWERSHARP_REGENERATE_REPAIR_FIXTURES";

    /// <summary>The identifiers of the fixtures, one test case each.</summary>
    public static IEnumerable<object[]> FixtureIds => RepairFixtureCatalog.Fixtures.Select(static f => new object[] { f.Id });

    // ---- the manifest -----------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void GeneratedPackages_AreWhatTheManifestDescribes()
    {
        Dictionary<string, byte[]> generated = Generate();
        string manifest = RepairFixtureManifest.Create(generated);
        string path = Path.Combine(FixtureFolder(), RepairFixtureManifest.FileName);
        if (Environment.GetEnvironmentVariable(RegenerateVariable) == "1")
        {
            File.WriteAllText(path, manifest, new System.Text.UTF8Encoding(false));
        }

        Assert.AreEqual(manifest, File.ReadAllText(path), "The committed manifest differs from the generated one. Set " + RegenerateVariable + "=1 to rewrite it.");

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement[] entries = [.. document.RootElement.GetProperty("fixtures").EnumerateArray()];
        CollectionAssert.AreEqual(
            RepairFixtureCatalog.Fixtures.Select(static f => f.Id).ToArray(),
            entries.Select(static e => e.GetProperty("id").GetString()!).ToArray(),
            "The manifest lists the fixtures of the catalog, in order.");
        foreach (JsonElement entry in entries)
        {
            string id = entry.GetProperty("id").GetString()!;
            byte[] bytes = generated[id];
            Assert.AreEqual(bytes.Length, entry.GetProperty("size").GetInt32(), id + ": the size in the manifest.");
            Assert.AreEqual(RepairFixtureManifest.Sha256(bytes), entry.GetProperty("sha256").GetString(), id + ": the SHA-256 in the manifest.");
        }
    }

    [TestMethod]
    public void GeneratedPackages_AreTheSameOnEveryBuild()
    {
        foreach (RepairFixture fixture in RepairFixtureCatalog.Fixtures)
        {
            CollectionAssert.AreEqual(fixture.Build(), fixture.Build(), fixture.Id + ": two builds of the package differ.");
        }
    }

    [TestMethod]
    public void GeneratedPackages_AreSmall()
    {
        long total = 0;
        foreach (RepairFixture fixture in RepairFixtureCatalog.Fixtures)
        {
            long size = fixture.Build().Length;
            total += size;
            Assert.IsLessThanOrEqualTo(RepairFixtureManifest.MaxFixtureBytes, (int)size, fixture.Id + " is " + size.ToString(CultureInfo.InvariantCulture) + " bytes.");
        }

        Assert.IsLessThanOrEqualTo(RepairFixtureManifest.MaxTotalBytes, (int)total, "The fixtures together are " + total.ToString(CultureInfo.InvariantCulture) + " bytes.");
    }
    // ---- the catalog ------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Rows_AreTheRowsOfTheRepairCatalog_WithTheirStrictFlags()
    {
        CatalogRow[] written = [.. RepairFixtureCatalog.Rows];
        (string Code, string Trigger, bool StrictFails)[] loaded = [.. RepairCatalog.Rows.Select(static r => (r.Code.Value, r.Trigger, r.StrictFails))];

        CollectionAssert.AreEqual(loaded, written.Select(static r => (r.Code, r.Trigger, r.StrictFails)).ToArray());
    }

    [TestMethod]
    public void EveryRow_HasAFixture_AndEveryFixtureBelongsToARow()
    {
        string[] rows = [.. RepairFixtureCatalog.Rows.Select(static r => r.Code)];

        foreach (string code in rows)
        {
            Assert.IsTrue(RepairFixtureCatalog.Fixtures.Any(f => f.Code == code), "The row " + code + " has no fixture and is not listed as not exercised.");
        }

        foreach (RepairFixture fixture in RepairFixtureCatalog.Fixtures)
        {
            CollectionAssert.Contains(rows, fixture.Code, fixture.Id);
            Assert.StartsWith(fixture.Code.ToLowerInvariant(), fixture.Id, "The identifier starts with the code of its row.");
        }

        Assert.HasCount(RepairFixtureCatalog.Fixtures.Count, RepairFixtureCatalog.Fixtures.Select(static f => f.Id).Distinct(StringComparer.Ordinal).ToArray(), "Identifiers are unique.");
    }

    [TestMethod]
    public void StrictExpectations_FollowTheStrictFailsColumn()
    {
        foreach (RepairFixture fixture in RepairFixtureCatalog.Fixtures)
        {
            CatalogRow row = RepairFixtureCatalog.Rows.Single(r => r.Code == fixture.Code);
            if (row.StrictFails)
            {
                Assert.AreEqual(fixture.Code, fixture.StrictFailure, fixture.Id + ": a row marked strict fails makes the strict load fail with its code.");
            }
            else
            {
                Assert.IsNull(fixture.StrictFailure, fixture.Id + ": a row that is not marked strict fails does not fail the strict load.");
                Assert.IsNull(fixture.RepairFailure, fixture.Id);
                CollectionAssert.Contains(fixture.Repairs.Select(static r => r.Code).ToArray(), fixture.Code, fixture.Id + ": the repair of the row is reported.");
            }

            Assert.IsFalse(fixture.Repairs.Any(r => RepairCatalog.FailsUnderStrict(DiagnosticCode.Parse(r.Code, CultureInfo.InvariantCulture)) && fixture.StrictFailure is null),
                fixture.Id + ": a repair that fails under Strict cannot be in a load that completes under Strict.");
        }
    }

    // ---- the stages, one package at a time ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DynamicData(nameof(FixtureIds))]
    public void Fixture_UnderTheRepairPolicy_IsRepairedWithTheCodeOfItsRow(string id)
    {
        RepairFixture fixture = Find(id);
        byte[] package = fixture.Build();

        if (fixture.RepairFailure is { } failure)
        {
            CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => RepairLoad.RunFixture(package, RepairPolicy.Repair, readThemes: fixture.ReadThemes), id);
            Assert.AreEqual(failure, thrown.Code.Value, id);
            return;
        }

        using var load = RepairLoad.RunFixture(package, RepairPolicy.Repair, readThemes: fixture.ReadThemes);

        CollectionAssert.AreEqual(
            fixture.Repairs.Select(static r => (r.Code, r.Part, r.Occurrences)).ToArray(),
            load.Repairs(),
            id + ": the repairs of the load report differ.");
        fixture.Verify(load);
    }

    [TestMethod]
    [DynamicData(nameof(FixtureIds))]
    public void Fixture_UnderTheStrictPolicy_FailsWhereTheRowSaysStrictFails(string id)
    {
        RepairFixture fixture = Find(id);
        byte[] package = fixture.Build();

        if (fixture.StrictFailure is { } code)
        {
            CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => RepairLoad.RunFixture(package, RepairPolicy.Strict, readThemes: fixture.ReadThemes), id);
            Assert.AreEqual(code, thrown.Code.Value, id);
            return;
        }

        using var load = RepairLoad.RunFixture(package, RepairPolicy.Strict, readThemes: fixture.ReadThemes);

        CollectionAssert.AreEqual(
            fixture.Repairs.Select(static r => (r.Code, r.Part, r.Occurrences)).ToArray(),
            load.Repairs(),
            id + ": the strict load repairs as the repairing one does.");
        fixture.Verify(load);
    }

    [TestMethod]
    [DynamicData(nameof(FixtureIds))]
    public void Fixture_Repairs_AreReportedOncePerCodeAndPart(string id)
    {
        RepairFixture fixture = Find(id);
        if (fixture.RepairFailure is not null)
        {
            return;
        }

        using var load = RepairLoad.RunFixture(fixture.Build(), RepairPolicy.Repair, readThemes: fixture.ReadThemes);

        foreach ((string code, string part, _) in load.Repairs())
        {
            load.Sink.AssertCount(code, load.Repairs().Count(r => r.Code == code));
            Assert.AreEqual(1, load.Repairs().Count(r => r.Code == code && r.Part == part), id + ": " + code + " is listed once for " + part + ".");
        }
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------------------------------------------------

    private static Dictionary<string, byte[]> Generate()
    {
        return RepairFixtureCatalog.Fixtures.ToDictionary(static f => f.Id, static f => f.Build(), StringComparer.Ordinal);
    }

    private static RepairFixture Find(string id)
    {
        return RepairFixtureCatalog.Fixtures.Single(f => f.Id == id);
    }

    private static string FixtureFolder()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return Path.Combine(directory.FullName, "corpus", "fixtures", "repairs");
            }
        }

        throw new InvalidOperationException("No directory above " + AppContext.BaseDirectory + " holds PowerSharp.slnx.");
    }
}
