// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the relationship identifier allocator (<see cref="RelationshipIdAllocator"/>, T21.02.03, FR-PPTX-064, SR-PPTX-005): loaded identifiers are
/// kept, a new one is <c>rId</c> and one more than the largest numeric suffix, and a normalized part is numbered from <c>rId1</c> in the order of
/// SR-PPTX-005 (presentation part) or the order given (other parts). Expected identifiers are typed from the rule of spec 21 section 6.5.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-064")]
[Requirement("SR-PPTX-005")]
public sealed class RelationshipIdAllocatorTests
{
    private static void AssertSame(string[] expected, string[] actual)
    {
        CollectionAssert.AreEqual(expected, actual);
    }
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    private static Relationship R(string id, string type, string target = "x.xml", TargetMode mode = TargetMode.Internal)
    {
        return new Relationship(id, Odr + type, target, mode);
    }

    private static string[] Ids(IEnumerable<Relationship> relationships)
    {
        return [.. relationships.Select(static relationship => relationship.Id)];
    }

    // ----- Preserve ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Allocate_InAnEmptyPart_StartsAtOne()
    {
        var allocator = new RelationshipIdAllocator();

        Assert.AreEqual("rId1", allocator.Allocate());
        Assert.AreEqual("rId2", allocator.Allocate());
        Assert.AreEqual("rId3", allocator.Allocate());
        Assert.AreEqual(3, allocator.Count);
    }

    [TestMethod]
    public void Allocate_AfterLoadedIdentifiers_TakesOneMoreThanTheLargest()
    {
        var allocator = new RelationshipIdAllocator();
        foreach (string id in new[] { "rId1", "rId5", "rId3" })
        {
            Assert.IsTrue(allocator.Reserve(id));
        }

        Assert.AreEqual("rId6", allocator.Allocate());
        Assert.AreEqual("rId7", allocator.Allocate());
        Assert.IsTrue(allocator.Contains("rId6"));
        Assert.IsFalse(allocator.Contains("rId4"), "A gap is not filled: the rule is one more than the largest.");
    }

    [TestMethod]
    public void Allocate_WithMixedNumericAndNonNumericIdentifiers_CountsOnlyRIdAndDigits()
    {
        var allocator = new RelationshipIdAllocator();

        // rId007 has the suffix 7; rIdFoo, rel9, RID40, rId and rId1x have none.
        foreach (string id in new[] { "rId2", "rIdFoo", "rel9", "RID40", "rId007", "rId", "rId1x" })
        {
            Assert.IsTrue(allocator.Reserve(id));
        }

        Assert.AreEqual("rId8", allocator.Allocate());
    }

    [TestMethod]
    public void Allocate_WhenOnlyNonNumericIdentifiersExist_StartsAtOne()
    {
        var allocator = new RelationshipIdAllocator();
        allocator.Reserve("rIdFoo");
        allocator.Reserve("abc");

        Assert.AreEqual("rId1", allocator.Allocate());
    }

    [TestMethod]
    public void Allocate_IgnoresASuffixThatDoesNotFitANumber()
    {
        var allocator = new RelationshipIdAllocator();
        allocator.Reserve("rId123456789012345678901");

        Assert.AreEqual("rId1", allocator.Allocate());
        Assert.AreEqual("rId2", allocator.Allocate());
    }

    [TestMethod]
    public void Allocate_AfterTheLargestLoadedRelationshipWasDropped_ReusesItsNumber()
    {
        // rId1, rId2 and rId3 were loaded; the element that referred to rId3 was removed, so only the first two are reserved.
        var allocator = new RelationshipIdAllocator();
        allocator.Reserve("rId1");
        allocator.Reserve("rId2");

        Assert.AreEqual("rId3", allocator.Allocate());
    }

    [TestMethod]
    public void Reserve_ATakenIdentifier_ReturnsFalseAndKeepsTheState()
    {
        var allocator = new RelationshipIdAllocator();
        Assert.IsTrue(allocator.Reserve("rId4"));

        Assert.IsFalse(allocator.Reserve("rId4"));
        Assert.IsTrue(allocator.Reserve("RID4"), "Identifiers compare ordinally.");
        Assert.AreEqual(2, allocator.Count);
        Assert.AreEqual("rId5", allocator.Allocate());
    }

    [TestMethod]
    public void Allocate_AgreesWithTheIdentifierOfARelationshipCollection()
    {
        string[][] cases =
        [
            [],
            ["rId1"],
            ["rId2", "rId9", "rIdFoo"],
            ["rIdX", "rId010"],
            ["a", "b", "rId3"],
        ];
        foreach (string[] ids in cases)
        {
            var collection = new RelationshipCollection(PartName.Parse("/ppt/presentation.xml"));
            var allocator = new RelationshipIdAllocator();
            foreach (string id in ids)
            {
                collection.Add(Odr + "slide", "slides/slide1.xml", TargetMode.Internal, id);
                allocator.Reserve(id);
            }

            Assert.AreEqual(collection.NextId(), allocator.Allocate(), string.Join(",", ids));
        }
    }

    [TestMethod]
    public void Allocate_NeverEqualsAReservedIdentifier_AndFollowsTheCallOrder()
    {
        var allocator = new RelationshipIdAllocator();
        allocator.Reserve("rId3");
        var seen = new HashSet<string> { "rId3" };

        for (int i = 4; i < 20; i++)
        {
            string id = allocator.Allocate();
            Assert.AreEqual("rId" + i, id);
            Assert.IsTrue(seen.Add(id));
        }
    }

    // ----- Normalize --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Normalize_NumbersInTheGivenOrderFromOne_AndKeepsEverythingElse()
    {
        Relationship layout = R("rId7", "slideLayout", "../slideLayouts/slideLayout1.xml") with { ResolvedTarget = PartName.Parse("/ppt/slideLayouts/slideLayout1.xml") };
        Relationship link = R("rIdFoo", "hyperlink", "https://example.com/", TargetMode.External);
        Relationship image = R("rId2", "image", "../media/image1.png");

        RelationshipRenumbering result = RelationshipIdAllocator.Normalize([layout, link, image]);

        AssertSame(["rId1", "rId2", "rId3"], Ids(result.Relationships));
        Assert.AreEqual(layout with { Id = "rId1" }, result.Relationships[0]);
        Assert.AreEqual(link with { Id = "rId2" }, result.Relationships[1]);
        Assert.AreEqual(image with { Id = "rId3" }, result.Relationships[2]);
        Assert.IsTrue(result.TryGetNewId("rId7", out string? first));
        Assert.AreEqual("rId1", first);
        Assert.IsTrue(result.TryGetNewId("rIdFoo", out string? second));
        Assert.AreEqual("rId2", second);
        Assert.IsTrue(result.TryGetNewId("rId2", out string? third));
        Assert.AreEqual("rId3", third);
        Assert.IsFalse(result.TryGetNewId("rId9", out string? none));
        Assert.IsNull(none);
    }

    [TestMethod]
    public void Normalize_AnEmptyList_GivesAnEmptyResult()
    {
        RelationshipRenumbering result = RelationshipIdAllocator.Normalize([]);

        Assert.AreEqual(0, result.Relationships.Length);
    }

    [TestMethod]
    public void Normalize_TwoRelationshipsWithOneIdentifier_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => RelationshipIdAllocator.Normalize([R("rId1", "slide"), R("rId1", "image")]));
    }

    [TestMethod]
    public void NormalizePresentation_OrdersByTheTypesOfSrPptx005_AndKeepsTheInputOrderInsideAType()
    {
        // Typed from SR-PPTX-005: slide masters, notes master, handout master, slides, presentation properties, view properties, themes,
        // table styles, comment authors, modern authors, custom XML items, tags, embedded fonts, VBA project; anything else last.
        const string MsAuthors = "http://schemas.microsoft.com/office/2018/10/relationships/authors";
        const string MsVba = "http://schemas.microsoft.com/office/2006/relationships/vbaProject";
        Relationship[] input =
        [
            new("a-vba", MsVba, "vbaProject.bin", TargetMode.Internal),
            R("a-font", "font", "fonts/font1.fntdata"),
            R("a-tags", "tags", "tags/tag1.xml"),
            R("a-custom1", "customXml", "../customXml/item1.xml"),
            new("a-authors", MsAuthors, "authors.xml", TargetMode.Internal),
            R("a-comment", "commentAuthors", "commentAuthors.xml"),
            R("a-table", "tableStyles", "tableStyles.xml"),
            R("a-themeB", "theme", "theme/theme2.xml"),
            R("a-view", "viewProps", "viewProps.xml"),
            R("a-pres", "presProps", "presProps.xml"),
            R("a-slide2", "slide", "slides/slide2.xml"),
            R("a-handout", "handoutMaster", "handoutMasters/handoutMaster1.xml"),
            R("a-unknown", "printerSettings", "printerSettings/printerSettings1.bin"),
            R("a-slide1", "slide", "slides/slide1.xml"),
            R("a-notes", "notesMaster", "notesMasters/notesMaster1.xml"),
            R("a-external", "hyperlink", "https://example.com/", TargetMode.External),
            R("a-master2", "slideMaster", "slideMasters/slideMaster2.xml"),
            R("a-themeA", "theme", "theme/theme1.xml"),
            R("a-master1", "slideMaster", "slideMasters/slideMaster1.xml"),
            R("a-custom2", "customXml", "../customXml/item2.xml"),
        ];
        string[] expectedOldOrder =
        [
            "a-master2", "a-master1", "a-notes", "a-handout", "a-slide2", "a-slide1", "a-pres", "a-view", "a-themeB", "a-themeA", "a-table",
            "a-comment", "a-authors", "a-custom1", "a-custom2", "a-tags", "a-font", "a-vba", "a-unknown", "a-external",
        ];

        RelationshipRenumbering result = RelationshipIdAllocator.NormalizePresentation(input);

        Assert.AreEqual(20, result.Relationships.Length);
        for (int i = 0; i < expectedOldOrder.Length; i++)
        {
            string expectedId = "rId" + (i + 1);
            Assert.AreEqual(expectedId, result.Relationships[i].Id);
            Assert.IsTrue(result.TryGetNewId(expectedOldOrder[i], out string? newId), expectedOldOrder[i]);
            Assert.AreEqual(expectedId, newId, expectedOldOrder[i]);
        }
    }

    [TestMethod]
    public void OrderPresentationRelationships_RecognisesTheStrictRelationshipTypes()
    {
        const string StrictPrefix = "http://purl.oclc.org/ooxml/officeDocument/relationships/";
        Relationship[] input =
        [
            new("s1", StrictPrefix + "slide", "slides/slide1.xml", TargetMode.Internal),
            new("m1", StrictPrefix + "slideMaster", "slideMasters/slideMaster1.xml", TargetMode.Internal),
        ];

        Assert.AreEqual("m1", RelationshipIdAllocator.OrderPresentationRelationships(input)[0].Id);
    }

    [TestMethod]
    public void OrderPresentationRelationships_IsDeterministic()
    {
        Relationship[] input = [R("b", "slide"), R("a", "slideMaster"), R("c", "slide"), R("d", "theme"), R("e", "slideMaster")];

        string[] first = Ids(RelationshipIdAllocator.OrderPresentationRelationships(input));
        string[] second = Ids(RelationshipIdAllocator.OrderPresentationRelationships(input));

        AssertSame(["a", "e", "b", "c", "d"], first);
        CollectionAssert.AreEqual(first, second);
    }
}
