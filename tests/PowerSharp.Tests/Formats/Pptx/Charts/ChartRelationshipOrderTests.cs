// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>
/// Tests of the relationship types and of the order in which a chart part allocates its relationships (<see cref="ChartRelationshipTypes"/>,
/// T16.04.02, SR-CHM-006 and SR-CHM-008). Expected identifiers are typed from the rule of spec 16 section 5.1.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-006")]
public sealed class ChartRelationshipOrderTests
{
    private const string OdrStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships/";

    private static void AssertSame(string[] expected, string[] actual)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    private static void AssertSame(int[] expected, int[] actual)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    private static ChartRelationshipRequest Q(string type, int markupOrder = int.MaxValue)
    {
        return new ChartRelationshipRequest(type, markupOrder);
    }

    private static Relationship R(string id, string type)
    {
        return new Relationship(id, type, "x", TargetMode.Internal);
    }

    [TestMethod]
    public void AllocateIds_ANewChartWithStyleColorsAndWorkbook_GetsRId1ToRId3InThatOrder()
    {
        // The writer asks in the order of the markup (the workbook first); the identifiers follow the rule, not the order of the calls.
        ChartRelationshipRequest[] requests =
        [
            Q(ChartRelationshipTypes.Package, 0),
            Q(ChartRelationshipTypes.ChartColorStyle),
            Q(ChartRelationshipTypes.ChartStyle),
        ];

        string[] ids = ChartRelationshipTypes.AllocateIds(new RelationshipIdAllocator(), requests);

        AssertSame(["rId3", "rId2", "rId1"], ids);
    }

    [TestMethod]
    public void AllocateIds_ThemeOverrideComesAfterTheStyleParts_AndBeforeMarkupReferences()
    {
        ChartRelationshipRequest[] requests =
        [
            Q(ChartRelationshipTypes.Image, 5),
            Q(ChartRelationshipTypes.ThemeOverride),
            Q(ChartRelationshipTypes.ChartUserShapes, 9),
            Q(ChartRelationshipTypes.Package, 2),
            Q(ChartRelationshipTypes.ChartColorStyle),
            Q(ChartRelationshipTypes.ChartStyle),
            Q(ChartRelationshipTypes.VmlDrawing, 7),
        ];

        string[] ids = ChartRelationshipTypes.AllocateIds(new RelationshipIdAllocator(), requests);

        // style 1, colors 2, theme override 3, then markup order: package (2) 4, image (5) 5, vml (7) 6, user shapes (9) 7.
        AssertSame(["rId5", "rId3", "rId7", "rId4", "rId2", "rId1", "rId6"], ids);
    }

    [TestMethod]
    public void AllocateIds_AfterLoadedRelationships_ContinuesPastTheLargestAndKeepsTheLoadedOnes()
    {
        var allocator = new RelationshipIdAllocator();
        allocator.Reserve("rId1");
        allocator.Reserve("rId4");

        string[] ids = ChartRelationshipTypes.AllocateIds(
            allocator,
            [Q(ChartRelationshipTypes.Package, 0), Q(ChartRelationshipTypes.ChartStyle)]);

        AssertSame(["rId6", "rId5"], ids);
    }

    [TestMethod]
    public void Order_TiesOfTheMarkupAreBrokenByTheOrderGiven()
    {
        ChartRelationshipRequest[] requests =
        [
            Q(ChartRelationshipTypes.Image, 3),
            Q(ChartRelationshipTypes.Image, 3),
            Q(ChartRelationshipTypes.Image, 1),
        ];

        AssertSame([2, 0, 1], ChartRelationshipTypes.Order(requests));
    }

    [TestMethod]
    [Requirement("SR-CHM-008")]
    public void Rank_ReadsTheStrictFormOfTheThemeOverride()
    {
        Assert.AreEqual(0, ChartRelationshipTypes.Rank(ChartRelationshipTypes.ChartStyle));
        Assert.AreEqual(1, ChartRelationshipTypes.Rank(ChartRelationshipTypes.ChartColorStyle));
        Assert.AreEqual(2, ChartRelationshipTypes.Rank(OdrStrict + "themeOverride"));
        Assert.AreEqual(2, ChartRelationshipTypes.Rank("http://schemas.openxmlformats.org/officeDocument/2006/relationships/themeOverride"));
        Assert.AreEqual(3, ChartRelationshipTypes.Rank(OdrStrict + "package"));
        Assert.AreEqual(3, ChartRelationshipTypes.Rank("http://example.test/unknown"));
    }

    [TestMethod]
    public void Normalize_RenumbersFromRId1InTheSameOrder()
    {
        Relationship[] relationships =
        [
            R("rId9", ChartRelationshipTypes.Package),
            R("rId4", ChartRelationshipTypes.Image),
            R("rId7", ChartRelationshipTypes.ThemeOverride),
            R("rId2", ChartRelationshipTypes.ChartStyle),
            R("rId11", "http://example.test/unreferenced"),
            R("rId5", ChartRelationshipTypes.ChartColorStyle),
        ];
        int[] markup = [1, 0, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue];

        RelationshipRenumbering result = ChartRelationshipTypes.Normalize(relationships, markup);

        // style, colors, theme override, then image (0), package (1), then the relationship nothing refers to.
        (string Old, string New)[] map = [("rId2", "rId1"), ("rId5", "rId2"), ("rId7", "rId3"), ("rId4", "rId4"), ("rId9", "rId5"), ("rId11", "rId6")];
        foreach ((string oldId, string expectedId) in map)
        {
            Assert.IsTrue(result.TryGetNewId(oldId, out string? newId), oldId);
            Assert.AreEqual(expectedId, newId, oldId);
        }
        AssertSame(
            [ChartRelationshipTypes.ChartStyle,
                ChartRelationshipTypes.ChartColorStyle,
                ChartRelationshipTypes.ThemeOverride,
                ChartRelationshipTypes.Image,
                ChartRelationshipTypes.Package,
                "http://example.test/unreferenced",],
            result.Relationships.Select(static relationship => relationship.Type).ToArray());
    }

    [TestMethod]
    public void Normalize_WithoutStyleParts_NumbersTheMarkupReferencesFromOne()
    {
        Relationship[] relationships = [R("rId3", ChartRelationshipTypes.Package), R("rId8", ChartRelationshipTypes.ChartUserShapes)];

        RelationshipRenumbering result = ChartRelationshipTypes.Normalize(relationships, [4, 2]);

        AssertSame(["rId1", "rId2"], result.Relationships.Select(static relationship => relationship.Id).ToArray());
        Assert.IsTrue(result.TryGetNewId("rId8", out string? userShapes));
        Assert.AreEqual("rId1", userShapes);
        Assert.IsTrue(result.TryGetNewId("rId3", out string? package));
        Assert.AreEqual("rId2", package);
    }

    [TestMethod]
    public void Normalize_ListsOfDifferentLength_Throw()
    {
        Assert.Throws<ArgumentException>(() => ChartRelationshipTypes.Normalize([R("rId1", ChartRelationshipTypes.Image)], []));
        Assert.Throws<ArgumentNullException>(() => ChartRelationshipTypes.Normalize(null!, []));
    }

    [TestMethod]
    [Requirement("SR-CHM-008")]
    public void For_WritesTheStrictFormOfTheOfficeTypesAndKeepsTheMicrosoftOnes()
    {
        Assert.AreEqual(OdrStrict + "chart", ChartRelationshipTypes.For(ChartRelationshipTypes.Chart, ConformanceClass.Strict));
        Assert.AreEqual(OdrStrict + "package", ChartRelationshipTypes.For(ChartRelationshipTypes.Package, ConformanceClass.Strict));
        Assert.AreEqual(ChartRelationshipTypes.Chart, ChartRelationshipTypes.For(ChartRelationshipTypes.Chart, ConformanceClass.Transitional));
        Assert.AreEqual(ChartRelationshipTypes.ChartStyle, ChartRelationshipTypes.For(ChartRelationshipTypes.ChartStyle, ConformanceClass.Strict));
        Assert.AreEqual(ChartRelationshipTypes.ChartEx, ChartRelationshipTypes.For(ChartRelationshipTypes.ChartEx, ConformanceClass.Strict));
        Assert.AreEqual(ChartRelationshipTypes.Image, ChartRelationshipTypes.Translate(OdrStrict + "image"));
        Assert.AreEqual(ChartRelationshipTypes.ChartColorStyle, ChartRelationshipTypes.Translate(ChartRelationshipTypes.ChartColorStyle));
    }

    [TestMethod]
    public void TheTypeConstants_AreTheStringsOfTable51()
    {
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/chart", ChartRelationshipTypes.Chart);
        Assert.AreEqual("http://schemas.microsoft.com/office/2014/relationships/chartEx", ChartRelationshipTypes.ChartEx);
        Assert.AreEqual("http://schemas.microsoft.com/office/2011/relationships/chartStyle", ChartRelationshipTypes.ChartStyle);
        Assert.AreEqual("http://schemas.microsoft.com/office/2011/relationships/chartColorStyle", ChartRelationshipTypes.ChartColorStyle);
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/chartUserShapes", ChartRelationshipTypes.ChartUserShapes);
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/themeOverride", ChartRelationshipTypes.ThemeOverride);
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/package", ChartRelationshipTypes.Package);
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/oleObject", ChartRelationshipTypes.OleObject);
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", ChartRelationshipTypes.Image);
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink", ChartRelationshipTypes.Hyperlink);
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/vmlDrawing", ChartRelationshipTypes.VmlDrawing);
    }
}
