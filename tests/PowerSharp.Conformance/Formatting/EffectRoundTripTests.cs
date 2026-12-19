// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.DrawingML.RoundTrip;

namespace PowerSharp.Conformance.Formatting;

/// <summary>
/// The end-to-end effects round trip (T10.03.08, TR-FMT-001, FR-TST-090, FR-TST-093): a PPTX package whose first slide holds one shape for each fixture of
/// <c>EffectFixtureCatalog</c> (every effect, effect graph, image effect and Office image layer), loaded through <see cref="Presentation.Load(ReadOnlyMemory{byte}, LoadOptions?)"/>
/// and saved without an edit, must come back with no semantic difference in the effect element of any shape, and a second load and save must give the same bytes as the first.
/// </summary>
/// <remarks>
/// <para>
/// <b>Status.</b> While <c>PptxFormat.Write</c> throws <see cref="FeatureNotSupportedException"/> (the saver of T21.22.02), the end-to-end test ends as inconclusive, with the reason; it is
/// not a pass. No assembly grants <c>InternalsVisibleTo</c> to this project (FR-TST-010), so the real readers and writers are driven over the same fixtures by
/// <c>EffectRoundTripTests</c> in <c>tests/PowerSharp.Tests</c>, which compiles the same fixture sources. The semantic comparison is the minimal one of
/// <c>EffectSemanticComparer</c>, which stands in for the XML semantic diff of S36.03 (T36.03.03) until that exists.
/// </para>
/// </remarks>
[TestClass]
[Requirement("TR-FMT-001")]
[Requirement("FR-TST-090")]
[Requirement("FR-TST-093")]
public sealed class EffectRoundTripTests
{
    // ---- the package (no loader needed) -----------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Package_HoldsEveryFixtureInItsShape()
    {
        byte[] package = EffectFixturePackage.Build();
        EffectPackageSlide slide = EffectFixturePackage.ReadFirstSlide(package);

        IReadOnlyDictionary<string, System.Xml.Linq.XElement> shapes = EffectFixturePackage.IndexShapes(slide.Xml);
        var missing = new List<string>();
        foreach (EffectFixture fixture in EffectFixtureCatalog.All)
        {
            string? element = EffectFixturePackage.FindFixtureElement(shapes, fixture);
            if (element is null)
            {
                missing.Add(fixture.Id);
                continue;
            }

            // The package is the input, so its fixtures must equal the catalog under the relationship mapping of its own slide.
            IReadOnlyList<string> differences = EffectSemanticComparer.Compare(fixture.Xml, element, slide.RelationshipKey, slide.RelationshipKey);
            Assert.IsEmpty(differences, fixture.Id + ": " + string.Join("; ", differences));
        }

        Assert.IsEmpty(missing, "Shapes without their fixture: " + string.Join(", ", missing.Take(10)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Package_NamesTheImagesThatTheFixturesUse()
    {
        EffectPackageSlide slide = EffectFixturePackage.ReadFirstSlide(EffectFixturePackage.Build());
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/image|internal|ppt/media/image1.png", slide.RelationshipKey(EffectFixtureCatalog.PngId));
        Assert.AreEqual("http://schemas.microsoft.com/office/2007/relationships/hdphoto|internal|ppt/media/hdphoto1.wdp", slide.RelationshipKey(EffectFixtureCatalog.HdPhotoId));
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/image|external|" + EffectFixtureCatalog.LinkTarget, slide.RelationshipKey(EffectFixtureCatalog.LinkId));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Package_IsTheSameOnEveryBuild()
    {
        CollectionAssert.AreEqual(EffectFixturePackage.Build(), EffectFixturePackage.Build());
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Finder_AndComparison_NoticeAChangedAndAMissingFixture()
    {
        byte[] package = EffectFixturePackage.Build();
        EffectPackageSlide slide = EffectFixturePackage.ReadFirstSlide(package);
        EffectFixture glow = EffectFixtureCatalog.All.First(static f => string.Equals(f.Id, "list/glow/non-default", StringComparison.Ordinal));

        string changed = slide.Xml.Replace("name=\"" + glow.Id + "\"", "name=\"other\"", StringComparison.Ordinal);
        Assert.IsNull(EffectFixturePackage.FindFixtureElement(EffectFixturePackage.IndexShapes(changed), glow));

        string? element = EffectFixturePackage.FindFixtureElement(EffectFixturePackage.IndexShapes(slide.Xml), glow);
        Assert.IsNotNull(element);
        Assert.IsNotEmpty(EffectSemanticComparer.Compare(glow.Xml, element.Replace("rad=\"63500\"", "rad=\"63501\"", StringComparison.Ordinal), slide.RelationshipKey, slide.RelationshipKey));
    }

    // ---- the end-to-end round trip (needs the loader) ----------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void LoadAndSave_KeepsEveryEffectEffectGraphAndImageLayer_WithNoSemanticDifference()
    {
        byte[] input = EffectFixturePackage.Build();
        byte[] first = LoadAndSaveOrInconclusive(input);

        EffectPackageSlide before = EffectFixturePackage.ReadFirstSlide(input);
        EffectPackageSlide after = EffectFixturePackage.ReadFirstSlide(first);
        var report = new List<string>();
        IReadOnlyDictionary<string, System.Xml.Linq.XElement> shapesBefore = EffectFixturePackage.IndexShapes(before.Xml);
        IReadOnlyDictionary<string, System.Xml.Linq.XElement> shapesAfter = EffectFixturePackage.IndexShapes(after.Xml);
        foreach (EffectFixture fixture in EffectFixtureCatalog.All)
        {
            string? written = EffectFixturePackage.FindFixtureElement(shapesAfter, fixture);
            if (written is null)
            {
                report.Add(fixture.Id + ": the saved slide has no such element");
                continue;
            }

            string original = EffectFixturePackage.FindFixtureElement(shapesBefore, fixture)!;
            foreach (string difference in EffectSemanticComparer.Compare(original, written, before.RelationshipKey, after.RelationshipKey))
            {
                report.Add(fixture.Id + ": " + difference);
            }
        }

        Assert.IsEmpty(report, report.Count + " differences:\n" + string.Join("\n", report.Take(20)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void LoadSaveLoadSave_GivesTheSameBytesTwice()
    {
        // FR-TST-093: the second save, of the first save's output, is byte-identical to the first.
        byte[] first = LoadAndSaveOrInconclusive(EffectFixturePackage.Build());
        byte[] second = LoadAndSaveOrInconclusive(first);
        CollectionAssert.AreEqual(first, second);
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------------------------

    private static byte[] LoadAndSaveOrInconclusive(byte[] package)
    {
        using var presentation = Presentation.Load(package, new LoadOptions { Format = DocumentFormat.Pptx });
        try
        {
            using var output = new MemoryStream();
            presentation.Save(output, DocumentFormat.Pptx);
            return output.ToArray();
        }
        catch (FeatureNotSupportedException exception)
        {
            Assert.Inconclusive("Whole-package PPTX saving does not exist yet (PptxFormat.Write throws FeatureNotSupportedException, T21.22.02), so the end-to-end round trip of the effect fixtures cannot run: " + exception.Message);
            throw;
        }
    }
}
