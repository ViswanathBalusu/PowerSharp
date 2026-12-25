// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Inspection;
using PowerSharp.Primitives;
using PowerSharp.Sanitization;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Inspection;

/// <summary>
/// The model of a document inspection (T40.12.01, FR-ENH-080, FR-ENH-081): the categories and their sanitize categories,
/// <see cref="InspectionFinding"/> validation, equality and canonical order, <see cref="InspectionReport"/> order and equality, and the
/// defaults and validation of <see cref="InspectionOptions"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-080")]
[Requirement("FR-ENH-081")]
public sealed class InspectionModelTests
{
    // The categories of FR-ENH-080 written out by hand, in the order of the requirement, with the sanitize category of each.
    // The unused masters, layouts and media are three categories; the AI category is added by S40.24 (FR-ENH-165), the operation log by T40.30.07 (FR-ENH-263).
    private static readonly (InspectionCategory Category, int Value, SanitizeCategory Sanitize)[] s_expected =
    [
        (InspectionCategory.Comments, 0, SanitizeCategory.Comments),
        (InspectionCategory.SpeakerNotes, 1, SanitizeCategory.SpeakerNotes),
        (InspectionCategory.HiddenSlides, 2, SanitizeCategory.HiddenSlides),
        (InspectionCategory.HiddenShapes, 3, SanitizeCategory.HiddenShapes),
        (InspectionCategory.OffSlideContent, 4, SanitizeCategory.OffSlideContent),
        (InspectionCategory.CoveredShapes, 5, SanitizeCategory.CoveredShapes),
        (InspectionCategory.TinyOrTransparentText, 6, SanitizeCategory.TinyOrTransparentText),
        (InspectionCategory.PersonalDocumentProperties, 7, SanitizeCategory.PersonalDocumentProperties),
        (InspectionCategory.CustomProperties, 8, SanitizeCategory.CustomProperties),
        (InspectionCategory.CustomXmlParts, 9, SanitizeCategory.CustomXmlParts),
        (InspectionCategory.EmbeddedObjects, 10, SanitizeCategory.EmbeddedObjects),
        (InspectionCategory.ExternalLinks, 11, SanitizeCategory.ExternalLinks),
        (InspectionCategory.Macros, 12, SanitizeCategory.Macros),
        (InspectionCategory.RecordingsAndTimings, 13, SanitizeCategory.RecordingsAndTimings),
        (InspectionCategory.EmbeddedFonts, 14, SanitizeCategory.EmbeddedFonts),
        (InspectionCategory.Thumbnails, 15, SanitizeCategory.Thumbnails),
        (InspectionCategory.RevisionAndCreationIds, 16, SanitizeCategory.RevisionAndCreationIds),
        (InspectionCategory.UnusedMasters, 17, SanitizeCategory.UnusedMasters),
        (InspectionCategory.UnusedLayouts, 18, SanitizeCategory.UnusedLayouts),
        (InspectionCategory.UnusedMedia, 19, SanitizeCategory.UnusedMedia),
        (InspectionCategory.SensitivityLabels, 20, SanitizeCategory.SensitivityLabels),
        (InspectionCategory.AiContentWithoutDisclosure, 21, SanitizeCategory.AiGenerationRecords),
        (InspectionCategory.OperationLog, 22, SanitizeCategory.OperationLog),
    ];

    private static readonly string[] s_sortedRefs = ["slide:2/shape:3", "slide:2/shape:11", "slide:9", "slide:10"];

    private static readonly string[] s_sortedParts = ["/ppt/comments/comment9.xml", "/ppt/comments/comment10.xml"];

    private static ElementRef Ref(string text)
    {
        return ElementRef.Parse(text);
    }

    // ------------------------------------------------------------------ categories

    [TestMethod]
    public void Categories_AreExactlyTheItemsOfTheRequirement()
    {
        InspectionCategory[] actual = Enum.GetValues<InspectionCategory>();

        Assert.AreEqual(s_expected.Length, actual.Length);
        foreach ((InspectionCategory category, int value, _) in s_expected)
        {
            Assert.AreEqual(value, (int)category, category.ToString());
        }

        CollectionAssert.AreEqual(s_expected.Select(e => e.Category).ToArray(), actual);
    }

    [TestMethod]
    public void EveryCategory_MapsToItsSanitizeCategory()
    {
        foreach ((InspectionCategory category, _, SanitizeCategory sanitize) in s_expected)
        {
            Assert.AreEqual(sanitize, category.GetSanitizeCategory(), category.ToString());
        }
    }

    [TestMethod]
    public void SanitizeCategories_AreDistinct_AndRedactionProgramsAndUnsafeLinksAreExtra()
    {
        SanitizeCategory[] mapped = [.. Enum.GetValues<InspectionCategory>().Select(c => c.GetSanitizeCategory())];

        Assert.AreEqual(mapped.Length, mapped.Distinct().Count());
        Assert.IsFalse(mapped.Any(static category => category is SanitizeCategory.PiiRedaction or SanitizeCategory.OleExecutables or SanitizeCategory.UnsafeLinks));
        Assert.AreEqual(mapped.Length + 3, Enum.GetValues<SanitizeCategory>().Length);
    }

    [TestMethod]
    public void GetSanitizeCategory_UndefinedCategory_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((InspectionCategory)99).GetSanitizeCategory());
    }

    // ------------------------------------------------------------------ InspectionFinding

    [TestMethod]
    public void Finding_CarriesCategoryRefsPartsSizeAndSanitizeCategory()
    {
        var finding = new InspectionFinding(
            InspectionCategory.EmbeddedObjects,
            2,
            [Ref("slide:257/shape:4")],
            ["/ppt/embeddings/oleObject1.bin"],
            4096,
            "2 embedded objects");

        Assert.AreEqual(InspectionCategory.EmbeddedObjects, finding.Category);
        Assert.AreEqual(SanitizeCategory.EmbeddedObjects, finding.SanitizeCategory);
        Assert.AreEqual(2L, finding.Count);
        Assert.AreEqual(4096L, finding.Bytes);
        Assert.AreEqual("2 embedded objects", finding.Detail);
        Assert.AreEqual(1, finding.Refs.Count);
        Assert.AreEqual("slide:257/shape:4", finding.Refs[0].ToString());
        Assert.AreEqual(1, finding.PartNames.Count);
        Assert.AreEqual("/ppt/embeddings/oleObject1.bin", finding.PartNames[0]);
    }

    [TestMethod]
    public void Finding_Defaults_HaveNoRefsPartsSizeOrDetail()
    {
        var finding = new InspectionFinding(InspectionCategory.HiddenSlides, 1);

        Assert.AreEqual(0, finding.Refs.Count);
        Assert.AreEqual(0, finding.PartNames.Count);
        Assert.IsNull(finding.Bytes);
        Assert.IsNull(finding.Detail);
    }

    [TestMethod]
    public void Finding_SortsRefsAndPartNamesNaturallyAndDropsDuplicates()
    {
        var finding = new InspectionFinding(
            InspectionCategory.Comments,
            5,
            [Ref("slide:10"), Ref("slide:9"), Ref("slide:10"), Ref("slide:2/shape:11"), Ref("slide:2/shape:3")],
            ["/ppt/comments/comment10.xml", "/ppt/comments/comment9.xml", "/ppt/comments/comment10.xml"]);

        CollectionAssert.AreEqual(
            s_sortedRefs,
            finding.Refs.Select(r => r.ToString()).ToArray());
        CollectionAssert.AreEqual(
            s_sortedParts,
            finding.PartNames.ToArray());
    }

    [TestMethod]
    public void Finding_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InspectionFinding((InspectionCategory)99, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InspectionFinding(InspectionCategory.Comments, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InspectionFinding(InspectionCategory.Comments, -3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InspectionFinding(InspectionCategory.Comments, 1, bytes: -1));
        Assert.ThrowsExactly<ArgumentException>(() => new InspectionFinding(InspectionCategory.Comments, 1, detail: " "));
        Assert.ThrowsExactly<ArgumentException>(() => new InspectionFinding(InspectionCategory.Comments, 1, refs: [null!]));
        Assert.ThrowsExactly<ArgumentException>(() => new InspectionFinding(InspectionCategory.Comments, 1, partNames: [string.Empty]));
        Assert.ThrowsExactly<ArgumentException>(() => new InspectionFinding(InspectionCategory.Comments, 1, partNames: [null!]));
    }

    [TestMethod]
    public void Finding_ZeroBytes_IsAllowed()
    {
        Assert.AreEqual(0L, new InspectionFinding(InspectionCategory.Thumbnails, 1, bytes: 0).Bytes);
    }

    [TestMethod]
    public void Finding_Equality_ComparesEveryMember()
    {
        InspectionFinding Make(InspectionCategory category = InspectionCategory.Comments, long count = 2, string reference = "slide:1", string part = "/p", long? bytes = 10, string? detail = "d")
        {
            return new InspectionFinding(category, count, [Ref(reference)], [part], bytes, detail);
        }

        InspectionFinding baseline = Make();

        Assert.AreEqual(baseline, Make());
        Assert.IsTrue(baseline == Make());
        Assert.AreEqual(baseline.GetHashCode(), Make().GetHashCode());
        Assert.AreNotEqual(baseline, Make(category: InspectionCategory.SpeakerNotes));
        Assert.AreNotEqual(baseline, Make(count: 3));
        Assert.AreNotEqual(baseline, Make(reference: "slide:2"));
        Assert.AreNotEqual(baseline, Make(part: "/q"));
        Assert.AreNotEqual(baseline, Make(bytes: 11));
        Assert.AreNotEqual(baseline, Make(bytes: null));
        Assert.AreNotEqual(baseline, Make(detail: "e"));
        Assert.IsTrue(baseline != Make(count: 3));
        Assert.IsFalse(baseline.Equals(null));
        Assert.IsTrue((InspectionFinding?)null == null);
    }

    [TestMethod]
    public void Finding_Equality_IgnoresInputOrderOfRefs()
    {
        var a = new InspectionFinding(InspectionCategory.HiddenShapes, 2, [Ref("slide:1/shape:1"), Ref("slide:1/shape:2")]);
        var b = new InspectionFinding(InspectionCategory.HiddenShapes, 2, [Ref("slide:1/shape:2"), Ref("slide:1/shape:1")]);

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
    }

    [TestMethod]
    public void Finding_ToString_NamesCategoryCountAndFirstLocation()
    {
        Assert.AreEqual("Comments x12 slide:2", new InspectionFinding(InspectionCategory.Comments, 12, [Ref("slide:2")]).ToString());
        Assert.AreEqual("Thumbnails x1 /docProps/thumbnail.jpeg", new InspectionFinding(InspectionCategory.Thumbnails, 1, partNames: ["/docProps/thumbnail.jpeg"]).ToString());
        Assert.AreEqual("Macros x1", new InspectionFinding(InspectionCategory.Macros, 1).ToString());
    }

    // ------------------------------------------------------------------ InspectionReport

    [TestMethod]
    public void Report_SortsFindingsByCategoryThenRefs()
    {
        var notes = new InspectionFinding(InspectionCategory.SpeakerNotes, 1, [Ref("slide:3")]);
        var comments10 = new InspectionFinding(InspectionCategory.Comments, 1, [Ref("slide:10")]);
        var comments9 = new InspectionFinding(InspectionCategory.Comments, 1, [Ref("slide:9")]);
        var macros = new InspectionFinding(InspectionCategory.Macros, 1, partNames: ["/ppt/vbaProject.bin"]);

        var report = new InspectionReport(Enum.GetValues<InspectionCategory>(), [macros, notes, comments10, comments9]);

        CollectionAssert.AreEqual(new[] { comments9, comments10, notes, macros }, report.Findings.ToArray());
        Assert.AreEqual(4, report.Count);
        Assert.IsFalse(report.IsEmpty);
    }

    [TestMethod]
    public void Report_SameFindingsInAnyOrder_AreEqual()
    {
        var a = new InspectionFinding(InspectionCategory.Comments, 1, [Ref("slide:1")]);
        var b = new InspectionFinding(InspectionCategory.Comments, 1, [Ref("slide:2")]);
        var c = new InspectionFinding(InspectionCategory.Thumbnails, 1, bytes: 9);

        var first = new InspectionReport([InspectionCategory.Comments, InspectionCategory.Thumbnails], [a, b, c]);
        var second = new InspectionReport([InspectionCategory.Thumbnails, InspectionCategory.Comments, InspectionCategory.Comments], [c, b, a]);

        Assert.AreEqual(first, second);
        Assert.IsTrue(first == second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        CollectionAssert.AreEqual(
            new[] { InspectionCategory.Comments, InspectionCategory.Thumbnails },
            second.InspectedCategories.ToArray());
    }

    [TestMethod]
    public void Report_DiffersByInspectedCategoriesAndByFindings()
    {
        var finding = new InspectionFinding(InspectionCategory.Comments, 1);
        var report = new InspectionReport([InspectionCategory.Comments], [finding]);

        Assert.AreNotEqual(report, new InspectionReport([InspectionCategory.Comments, InspectionCategory.Macros], [finding]));
        Assert.AreNotEqual(report, new InspectionReport([InspectionCategory.Comments], []));
        Assert.IsTrue(report != new InspectionReport([InspectionCategory.Comments], []));
        Assert.IsFalse(report.Equals(null));
    }

    [TestMethod]
    public void Report_Empty_SaysWhichCategoriesWereLookedAt()
    {
        var report = new InspectionReport([InspectionCategory.Macros], []);

        Assert.IsTrue(report.IsEmpty);
        Assert.AreEqual(0, report.Count);
        CollectionAssert.AreEqual(new[] { InspectionCategory.Macros }, report.InspectedCategories.ToArray());
        Assert.AreEqual("InspectionReport: 0 findings", report.ToString());
    }

    [TestMethod]
    public void Report_FindingOutsideInspectedCategories_Throws()
    {
        var finding = new InspectionFinding(InspectionCategory.Macros, 1);

        Assert.ThrowsExactly<ArgumentException>(() => new InspectionReport([InspectionCategory.Comments], [finding]));
    }

    [TestMethod]
    public void Report_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new InspectionReport(null!, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => new InspectionReport([], null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InspectionReport([(InspectionCategory)99], []));
        Assert.ThrowsExactly<ArgumentException>(() => new InspectionReport([InspectionCategory.Comments], [null!]));
    }

    [TestMethod]
    public void Report_GetFindingsAndTotals_PerCategory()
    {
        var report = new InspectionReport(
            [InspectionCategory.Comments, InspectionCategory.SpeakerNotes, InspectionCategory.Macros],
            [
                new InspectionFinding(InspectionCategory.Comments, 4, [Ref("slide:1")]),
                new InspectionFinding(InspectionCategory.Comments, 6, [Ref("slide:2")]),
                new InspectionFinding(InspectionCategory.SpeakerNotes, 7, [Ref("slide:2")]),
            ]);

        Assert.AreEqual(2, report.GetFindings(InspectionCategory.Comments).Count);
        Assert.AreEqual(10L, report.GetTotalCount(InspectionCategory.Comments));
        Assert.AreEqual(7L, report.GetTotalCount(InspectionCategory.SpeakerNotes));
        Assert.AreEqual(0L, report.GetTotalCount(InspectionCategory.Macros));
        Assert.AreEqual(0, report.GetFindings(InspectionCategory.Macros).Count);
    }

    [TestMethod]
    public void Report_TotalCount_SaturatesInsteadOfOverflowing()
    {
        var report = new InspectionReport(
            [InspectionCategory.Comments],
            [
                new InspectionFinding(InspectionCategory.Comments, long.MaxValue - 1, [Ref("slide:1")]),
                new InspectionFinding(InspectionCategory.Comments, 5, [Ref("slide:2")]),
            ]);

        Assert.AreEqual(long.MaxValue, report.GetTotalCount(InspectionCategory.Comments));
    }

    [TestMethod]
    public void Report_CopiesItsInput()
    {
        var findings = new List<InspectionFinding> { new(InspectionCategory.Comments, 1) };
        var report = new InspectionReport([InspectionCategory.Comments], findings);

        findings.Clear();

        Assert.AreEqual(1, report.Count);
    }

    // ------------------------------------------------------------------ InspectionOptions

    [TestMethod]
    public void Options_Defaults()
    {
        InspectionOptions options = InspectionOptions.Default;

        Assert.AreEqual(Length.FromPoints(4), options.MinimumTextSize);
        Assert.AreEqual(4L * 12_700, options.MinimumTextSize.Emu);
        Assert.AreEqual(Ratio.FromPercent(10), options.MinimumTextOpacity);
        Assert.AreEqual(10_000, options.MinimumTextOpacity.Units);
        Assert.AreEqual(22, options.Categories.Count);
        Assert.IsFalse(options.Categories.Contains(InspectionCategory.AiContentWithoutDisclosure));
        Assert.AreEqual(23, InspectionOptions.AllCategories.Count);
        Assert.IsTrue(InspectionOptions.AllCategories.Contains(InspectionCategory.AiContentWithoutDisclosure));
        options.Validate();
    }

    [TestMethod]
    public void Options_CategoriesCanSelectTheAiCategory()
    {
        InspectionOptions options = InspectionOptions.Default with { Categories = [InspectionCategory.AiContentWithoutDisclosure] };

        options.Validate();
        Assert.AreEqual(1, options.Categories.Count);
    }

    [TestMethod]
    public void Options_Validate_RejectsBadValuesAndNamesTheProperty()
    {
        ArgumentException empty = Assert.ThrowsExactly<ArgumentException>(() => (InspectionOptions.Default with { Categories = [] }).Validate());
        Assert.AreEqual("Categories", empty.ParamName);

        ArgumentException undefined = Assert.ThrowsExactly<ArgumentException>(() => (InspectionOptions.Default with { Categories = [(InspectionCategory)99] }).Validate());
        Assert.AreEqual("Categories", undefined.ParamName);

        ArgumentException size = Assert.ThrowsExactly<ArgumentException>(() => (InspectionOptions.Default with { MinimumTextSize = Length.FromPoints(-1) }).Validate());
        Assert.AreEqual("MinimumTextSize", size.ParamName);

        ArgumentException low = Assert.ThrowsExactly<ArgumentException>(() => (InspectionOptions.Default with { MinimumTextOpacity = Ratio.FromPercent(-1) }).Validate());
        Assert.AreEqual("MinimumTextOpacity", low.ParamName);

        ArgumentException high = Assert.ThrowsExactly<ArgumentException>(() => (InspectionOptions.Default with { MinimumTextOpacity = Ratio.FromPercent(101) }).Validate());
        Assert.AreEqual("MinimumTextOpacity", high.ParamName);
    }

    [TestMethod]
    public void Options_Validate_AcceptsTheBoundaries()
    {
        (InspectionOptions.Default with { MinimumTextSize = Length.Zero, MinimumTextOpacity = Ratio.Zero }).Validate();
        (InspectionOptions.Default with { MinimumTextOpacity = Ratio.One }).Validate();
    }

    [TestMethod]
    public void Options_Equality_IgnoresCategoryOrderAndDuplicates()
    {
        InspectionOptions a = InspectionOptions.Default with { Categories = [InspectionCategory.Macros, InspectionCategory.Comments] };
        InspectionOptions b = InspectionOptions.Default with { Categories = [InspectionCategory.Comments, InspectionCategory.Macros, InspectionCategory.Comments] };

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, a with { Categories = [InspectionCategory.Comments] });
        Assert.AreNotEqual(a, a with { MinimumTextSize = Length.FromPoints(5) });
        Assert.AreNotEqual(a, a with { MinimumTextOpacity = Ratio.FromPercent(20) });
        Assert.AreEqual(InspectionOptions.Default, new InspectionOptions());
    }
}
