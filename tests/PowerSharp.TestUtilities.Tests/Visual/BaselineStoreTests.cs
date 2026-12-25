// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Suites;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Testing.Tests.Visual;

/// <summary>Tests of the baseline manifests and the image store (T36.04.04; FR-TST-145, FR-TST-146, FR-TST-148, SR-TST-003).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-145")]
[Requirement("FR-TST-146")]
[Requirement("FR-TST-148")]
[Requirement("SR-TST-003")]
public sealed class BaselineStoreTests
{
    private static readonly VisualPage s_page = new("team/shapes", "slide", 3);

    internal static BaselineEntry Entry(string renderer, string sha256, VisualPage? page = null, params MaskRegion[] masks)
    {
        page ??= s_page;
        return new BaselineEntry
        {
            Corpus = page.Corpus,
            PageKind = page.PageKind,
            PageIndex = page.PageIndex,
            Renderer = renderer,
            RendererVersion = "16.0",
            RendererBuild = "20625",
            Settings = new VisualSettings(32, 96, "color"),
            Sha256 = sha256,
            Masks = masks.Length == 0 ? null : masks,
            Approval = renderer == BaselineManifest.PowerPoint ? null : new BaselineApproval("A. Maintainer", "2026-12-23", "First render", "FR-TST-145"),
        };
    }

    [TestMethod]
    public void RecordedBaselines_AreFoundAfterReopening()
    {
        using var root = new TestTempDirectory();
        string cloud = Path.Combine(root.Path, "store");
        var store = BaselineStore.Open(root.Path, cloud);
        byte[] first = TestPng.Write(new RgbaImage(32, 18));
        byte[] second = TestPng.Write(new RgbaImage(32, 19));
        BaselineEntry truth = Entry(BaselineManifest.PowerPoint, store.PutImage(first), null, new MaskRegion(1, 2, 3, 4, "the date"));
        BaselineEntry regression = Entry(BaselineManifest.PowerSharp, store.PutImage(second));

        store.Record(regression);
        store.Record(truth);
        var reopened = BaselineStore.Open(root.Path);
        (BaselineEntry? foundTruth, BaselineEntry? foundRegression) = reopened.Find(s_page);

        Assert.AreEqual(BaselineKind.Truth, foundTruth!.Kind);
        Assert.AreEqual(BaselineKind.Regression, foundRegression!.Kind);
        Assert.AreEqual(new MaskRegion(1, 2, 3, 4, "the date"), foundTruth.Masks!.Single());
        Assert.AreEqual(regression.Approval, foundRegression.Approval);
        CollectionAssert.AreEqual(first, reopened.ReadImage(foundTruth));
        CollectionAssert.AreEqual(second, reopened.ReadImage(foundRegression));
        Assert.IsTrue(File.Exists(Path.Combine(cloud, truth.Sha256[..2], truth.Sha256)), "The image is not in the store.");
        Assert.AreEqual((null, null), reopened.Find(s_page with { PageIndex = 4 }));
        Assert.AreEqual((null, null), reopened.Find(new VisualPage("other/shapes", "slide", 3)));
    }

    [TestMethod]
    public void Image_ComesFromTheStoreWhenTheCacheIsEmpty()
    {
        using var root = new TestTempDirectory();
        string cloud = Path.Combine(root.Path, "store");
        byte[] png = TestPng.Write(new RgbaImage(4, 4));
        BaselineEntry entry = Entry(BaselineManifest.PowerPoint, BaselineStore.Open(root.Path, cloud).PutImage(png));
        Directory.Delete(Path.Combine(root.Path, "corpus", ".cache"), recursive: true);

        CollectionAssert.AreEqual(png, BaselineStore.Open(root.Path, cloud).ReadImage(entry));
        Assert.IsNull(BaselineStore.Open(root.Path).ReadImage(entry));
    }

    [TestMethod]
    [Requirement("FR-TST-149")]
    public void DisplayList_IsKeptBesideTheImage()
    {
        using var root = new TestTempDirectory();
        var store = BaselineStore.Open(root.Path);
        BaselineEntry without = Entry(BaselineManifest.PowerSharp, store.PutImage(TestPng.Write(new RgbaImage(4, 4))));
        BaselineEntry with = without with { DisplayListSha256 = store.PutDisplayList("page 960 540\n") };

        store.Record(with);

        Assert.AreEqual("page 960 540\n", BaselineStore.Open(root.Path).ReadDisplayList(store.Find(s_page).Regression!));
        Assert.IsNull(store.ReadDisplayList(without));
        Assert.IsNull(store.ReadDisplayList(with with { DisplayListSha256 = new string('c', 64) }));
    }

    [TestMethod]
    public void DamagedImage_IsRefused()
    {
        using var root = new TestTempDirectory();
        var store = BaselineStore.Open(root.Path);
        BaselineEntry entry = Entry(BaselineManifest.PowerPoint, store.PutImage(TestPng.Write(new RgbaImage(4, 4))));
        File.WriteAllText(Path.Combine(root.Path, "corpus", ".cache", entry.Sha256[..2], entry.Sha256), "x");

        _ = Assert.ThrowsExactly<InvalidDataException>(() => _ = store.ReadImage(entry));
    }

    [TestMethod]
    public void Validate_NamesEveryBrokenRule()
    {
        string hash = new('a', 64);
        BaselineEntry good = Entry(BaselineManifest.PowerSharp, hash);
        (BaselineEntry Entry, string Problem)[] cases =
        [
            (good with { Corpus = "other/shapes" }, "corpus ID"),
            (good with { PageKind = "page" }, "page kind"),
            (good with { PageIndex = 0 }, "page index"),
            (good with { Renderer = "libreoffice" }, "neither"),
            (good with { RendererBuild = " " }, "build of the renderer"),
            (good with { Settings = new VisualSettings(0, 96, "color") }, "settings"),
            (good with { Sha256 = "ABC" }, "SHA-256"),
            (good with { DisplayListSha256 = "ABC" }, "displayListSha256"),
            (good with { Renderer = BaselineManifest.PowerPoint, Approval = null, DisplayListSha256 = hash }, "no display list"),
            (good with { Masks = [new MaskRegion(0, 0, 1, 1, "")] }, "mask"),
            (good with { Approval = null }, "needs an approval"),
            (good with { Approval = good.Approval! with { Justification = "looks better" } }, "justification"),
            (good with { Approval = good.Approval! with { Date = "23.12.2026" } }, "date"),
            (good with { Approval = good.Approval! with { Approver = "" } }, "approver"),
            (good with { Renderer = BaselineManifest.PowerPoint }, "truth baseline cannot be approved"),
        ];

        Assert.IsEmpty(BaselineManifest.Empty.With(good).Validate("team"));
        foreach ((BaselineEntry entry, string problem) in cases)
        {
            IReadOnlyList<string> problems = BaselineManifest.Empty.With(entry).Validate("team");
            Assert.HasCount(1, problems, problem);
            StringAssert.Contains(problems[0], problem);
        }
    }

    [TestMethod]
    [DataRow("FR-TXT-042", true)]
    [DataRow("T11.24.01: new line breaker", true)]
    [DataRow("see #123.", true)]
    [DataRow("D-112", true)]
    [DataRow("", false)]
    [DataRow("because", false)]
    [DataRow("#", false)]
    public void Justification_NamesARequirementTaskDecisionOrIssue(string text, bool expected)
    {
        Assert.AreEqual(expected, BaselineManifest.IsJustification(text));
    }

    [TestMethod]
    public void Record_RefusesAnInvalidEntry()
    {
        using var root = new TestTempDirectory();
        var store = BaselineStore.Open(root.Path);

        _ = Assert.ThrowsExactly<ArgumentException>(() => store.Record(Entry(BaselineManifest.PowerSharp, new string('a', 64)) with { Approval = null }));
        Assert.IsFalse(Directory.Exists(store.ManifestDirectory));
    }

    [TestMethod]
    public void UnknownProperty_IsRefused()
    {
        string json = BaselineManifest.Empty.With(Entry(BaselineManifest.PowerSharp, new string('a', 64))).ToJson();

        Assert.HasCount(1, BaselineManifest.Parse(json).Entries);
        _ = Assert.ThrowsExactly<JsonException>(() => _ = BaselineManifest.Parse(json.Replace("\"renderer\"", "\"painter\"", StringComparison.Ordinal)));
    }

    // The committed JSON Schema is for editors; the code is what CI runs. Both must know the same properties.
    [TestMethod]
    public void CommittedSchema_HasThePropertiesOfTheEntry()
    {
        string root = ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);
        JsonNode schema = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "corpus", "baselines", "manifest.schema.json")))!;
        JsonNode entry = JsonNode.Parse(BaselineManifest.Empty.With(Entry(BaselineManifest.PowerSharp, new string('a', 64), null, new MaskRegion(0, 0, 1, 1, "x")) with { DisplayListSha256 = new string('b', 64) }).ToJson())!["entries"]![0]!;

        void Same(JsonNode definition, JsonNode value)
        {
            CollectionAssert.AreEquivalent(value.AsObject().Select(static property => property.Key).ToArray(), definition["properties"]!.AsObject().Select(static property => property.Key).ToArray());
        }

        JsonNode definitions = schema["$defs"]!;
        ReferenceProvenance origin = new(ReferenceProvenance.MacOS, "27.3", "manual", "2026-12-25", new string('c', 64), false, "Display P3");
        JsonNode provenance = JsonNode.Parse(BaselineManifest.Empty.With(Entry(BaselineManifest.PowerPoint, new string('a', 64)) with { Provenance = origin }).ToJson())!["entries"]![0]!["provenance"]!;
        Same(definitions["provenance"]!, provenance);
        entry["provenance"] = provenance.DeepClone();
        Same(definitions["entry"]!, entry);
        Same(definitions["settings"]!, entry["settings"]!);
        Same(definitions["mask"]!, entry["masks"]![0]!);
        Same(definitions["approval"]!, entry["approval"]!);
    }

    [TestMethod]
    public void CommittedManifests_AreValid()
    {
        var store = BaselineStore.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory));

        Assert.AreEqual(string.Empty, string.Join('\n', store.Manifests.SelectMany(static pair => pair.Value.Validate(pair.Key, committed: true))));
    }
}
