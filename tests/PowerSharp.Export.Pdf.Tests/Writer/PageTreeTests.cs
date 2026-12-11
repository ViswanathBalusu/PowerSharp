// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Tests of the page tree and the page objects (T27.01.06): the shape of the tree for 1, 64, 65 and 5,000 pages and at the 4,096 and
/// 4,097 boundaries, the <c>/Count</c> sums, the keys of a page, and the order of numbering. Expected objects are written by hand from
/// ISO 32000-2 sections 7.7.3.2 and 7.7.3.3 and spec 27 FR-PDF-035, FR-PDF-036 and SR-PDF-002; the tree is read back with regular
/// expressions, not with the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PageTreeTests
{
    private static readonly int[] s_annotations = [20, 21];
    private static readonly int[] s_associated = [23];
    private static readonly int[] s_zeroNumber = [0];

    private static PdfPageEntry Entry(PdfObjectWriter objects, PdfResourceScope? resources = null, double width = 960, double height = 540)
    {
        int contents = objects.AllocateObjectNumber();
        return new PdfPageEntry(width, height, contents, resources ?? new PdfResourceScope());
    }

    // Builds a deck of n pages with a trivial content object each, writes the placeholder catalog, and returns what was written.
    private static (WrittenObjects Objects, List<int> PageNumbers) BuildDeck(int pageCount, bool checkDense = true)
    {
        List<int> pageNumbers = [];
        var written = WrittenObjects.Capture(objects =>
        {
            PageTreeBuilder tree = new(objects);
            List<int> contents = [];
            for (int page = 0; page < pageCount; page++)
            {
                PdfPageEntry entry = Entry(objects);
                contents.Add(entry.ContentsObject);
                pageNumbers.Add(tree.AddPage(entry));
            }

            tree.Finish();
            foreach (int content in contents)
            {
                objects.BeginObject(content).WriteNull();
                objects.EndObject();
            }

            objects.BeginObject(PdfObjectWriter.CatalogObjectNumber).WriteNull();
            objects.EndObject();
            if (checkDense)
            {
                Assert.AreEqual(0, objects.FirstUnwrittenObject(), "Object numbers are not dense.");
            }
        });
        return (written, pageNumbers);
    }

    private static bool IsPagesNode(string body)
    {
        return body.Contains("/Type/Pages", StringComparison.Ordinal);
    }

    // Walks from object 2 and returns, per page object number, its depth; checks /Parent, /Kids and /Count on the way.
    private static Dictionary<int, int> Walk(WrittenObjects written, int expectedPages, out List<int> nodeKidCounts)
    {
        Dictionary<int, int> depthOfPage = [];
        List<int> kidCounts = [];
        int total = Visit(PdfObjectWriter.PageTreeRootObjectNumber, 0, 0);
        Assert.AreEqual(expectedPages, total);
        nodeKidCounts = kidCounts;
        return depthOfPage;

        int Visit(int number, int parent, int depth)
        {
            string body = written[number];
            if (IsPagesNode(body))
            {
                int? expectedParent = parent == 0 ? null : parent;
                Assert.AreEqual(expectedParent, WrittenObjects.ReferenceAfter(body, "Parent"), "Parent of node " + number);
                List<int> kids = WrittenObjects.ReferencesAfter(body, "Kids");
                Assert.IsLessThanOrEqualTo(64, kids.Count, "Kids of node " + number);
                kidCounts.Add(kids.Count);
                int sum = 0;
                foreach (int kid in kids)
                {
                    sum += Visit(kid, number, depth + 1);
                }

                Assert.AreEqual(sum, WrittenObjects.IntegerAfter(body, "Count"), "Count of node " + number);
                return sum;
            }

            Assert.IsTrue(body.Contains("/Type/Page/", StringComparison.Ordinal), "Object " + number + " is neither a page nor a node.");
            Assert.AreEqual(parent, WrittenObjects.ReferenceAfter(body, "Parent"), "Parent of page " + number);
            depthOfPage.Add(number, depth);
            return 1;
        }
    }

    // Shape ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-035")]
    [Requirement("SR-PDF-002")]
    public void Finish_ForOnePage_WritesTheRootWithThePageAsItsOnlyKid()
    {
        (WrittenObjects written, List<int> pages) = BuildDeck(1);

        Assert.AreEqual(1, pages.Count);
        Assert.AreEqual("<</Type/Pages/Kids[" + pages[0] + " 0 R]/Count 1>>", written[2]);
        Assert.AreEqual("<</Type/Page/Parent 2 0 R/MediaBox[0 0 960 540]/Resources<<>>/Contents 3 0 R>>", written[pages[0]]);
    }

    [TestMethod]
    [Requirement("FR-PDF-035")]
    public void Finish_ForSixtyFourPages_UsesASinglePagesNode()
    {
        (WrittenObjects written, List<int> pages) = BuildDeck(64);

        Dictionary<int, int> depths = Walk(written, 64, out List<int> kidCounts);
        int[] expectedCounts = [64];
        CollectionAssert.AreEqual(expectedCounts, kidCounts);
        Assert.IsTrue(depths.Values.All(depth => depth == 1));
        CollectionAssert.AreEqual(pages, WrittenObjects.ReferencesAfter(written[2], "Kids"));
        Assert.AreEqual(64, WrittenObjects.IntegerAfter(written[2], "Count"));
        Assert.AreEqual(1, written.Order.Count(number => IsPagesNode(written[number])));
    }

    [TestMethod]
    [Requirement("FR-PDF-035")]
    public void Finish_ForSixtyFivePages_SplitsIntoALeafOfSixtyFourAndALeafOfOne()
    {
        (WrittenObjects written, List<int> pages) = BuildDeck(65);

        Dictionary<int, int> depths = Walk(written, 65, out List<int> kidCounts);
        Assert.IsTrue(depths.Values.All(depth => depth == 2), "All pages must be at depth 2.");
        int[] expectedCounts = [2, 64, 1];
        CollectionAssert.AreEqual(expectedCounts, kidCounts);
        List<int> leaves = WrittenObjects.ReferencesAfter(written[2], "Kids");
        Assert.AreEqual(2, leaves.Count);
        Assert.AreEqual(64, WrittenObjects.IntegerAfter(written[leaves[0]], "Count"));
        Assert.AreEqual(1, WrittenObjects.IntegerAfter(written[leaves[1]], "Count"));
        CollectionAssert.AreEqual(pages.Take(64).ToList(), WrittenObjects.ReferencesAfter(written[leaves[0]], "Kids"));
        CollectionAssert.AreEqual(new[] { pages[64] }, WrittenObjects.ReferencesAfter(written[leaves[1]], "Kids"));
        Assert.IsFalse(written[2].Contains("/Parent", StringComparison.Ordinal), "The root has no /Parent.");
    }

    [TestMethod]
    [Requirement("FR-PDF-035")]
    public void Finish_ForFourThousandNinetySixPages_HasTwoLevels()
    {
        (WrittenObjects written, _) = BuildDeck(4096);

        Dictionary<int, int> depths = Walk(written, 4096, out List<int> kidCounts);
        Assert.IsTrue(depths.Values.All(depth => depth == 2));
        Assert.AreEqual(65, kidCounts.Count);
        Assert.AreEqual(64, kidCounts[0]);
        Assert.IsTrue(kidCounts.All(count => count == 64));
    }

    [TestMethod]
    [Requirement("FR-PDF-035")]
    public void Finish_ForFourThousandNinetySevenPages_AddsALevel()
    {
        (WrittenObjects written, _) = BuildDeck(4097);

        Dictionary<int, int> depths = Walk(written, 4097, out List<int> kidCounts);
        Assert.IsTrue(depths.Values.All(depth => depth == 3));
        // Root with 2 kids, level-1 nodes with 64 and 1 kids, 65 leaves of 64 pages except the last, which has 1.
        Assert.AreEqual(1 + 2 + 65, kidCounts.Count);
        Assert.AreEqual(2, kidCounts[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-035")]
    public void Finish_ForFiveThousandPages_IsBalancedWithCountsThatSum()
    {
        (WrittenObjects written, List<int> pages) = BuildDeck(5000);

        Dictionary<int, int> depths = Walk(written, 5000, out List<int> kidCounts);
        Assert.AreEqual(5000, depths.Count);
        Assert.IsTrue(depths.Values.All(depth => depth == 3), "All pages must be at depth 3.");
        // 5,000 / 64 = 78.125 leaves rounded up to 79, 79 / 64 rounded up to 2 nodes, and the root.
        Assert.AreEqual(79 + 2 + 1, kidCounts.Count);
        Assert.AreEqual(5000, WrittenObjects.IntegerAfter(written[2], "Count"));
        Assert.AreEqual(2, WrittenObjects.ReferencesAfter(written[2], "Kids").Count);
        // Every node but the root is a kid, and every page is a kid: 81 + 5,000. Full nodes: 78 full leaves and the first level-1 node.
        Assert.AreEqual(81 + 5000, kidCounts.Sum());
        Assert.AreEqual(78 + 1, kidCounts.Count(count => count == 64));
        Assert.IsTrue(pages.Count == 5000 && pages.Distinct().Count() == 5000);
    }

    [TestMethod]
    [Requirement("FR-PDF-035")]
    public void Finish_ForADeckWithoutPages_WritesARootWithNoKids()
    {
        (WrittenObjects written, _) = BuildDeck(0);

        Assert.AreEqual("<</Type/Pages/Kids[]/Count 0>>", written[2]);
    }

    [TestMethod]
    [Requirement("FR-PDF-035")]
    [Requirement("SR-PDF-002")]
    public void Nodes_OfAnyDeck_CarryNoInheritableAttributes()
    {
        (WrittenObjects written, _) = BuildDeck(70);

        foreach (int number in written.Order.Where(number => IsPagesNode(written[number])))
        {
            foreach (string forbidden in new[] { "/Resources", "/MediaBox", "/Rotate", "/CropBox" })
            {
                Assert.IsFalse(written[number].Contains(forbidden, StringComparison.Ordinal), forbidden + " on node " + number);
            }
        }
    }

    // Streaming and numbering ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-035")]
    [Requirement("FR-PDF-022")]
    public void AddPage_UntilThePageAfterTheFirstLeaf_HoldsOnlyTheFirstSixtyFourDescriptions()
    {
        WrittenObjects.Capture(objects =>
        {
            PageTreeBuilder tree = new(objects);
            List<int> pages = [];
            for (int page = 0; page < 64; page++)
            {
                pages.Add(tree.AddPage(Entry(objects)));
            }

            Assert.IsTrue(pages.All(number => !objects.IsWritten(number)), "The first 64 pages are held until the 65th arrives or the tree is finished.");

            pages.Add(tree.AddPage(Entry(objects)));
            Assert.IsTrue(pages.All(objects.IsWritten), "The 65th page releases the held pages and is written itself.");

            int sixtySixth = tree.AddPage(Entry(objects));
            Assert.IsTrue(objects.IsWritten(sixtySixth), "From then on a page is written at once.");
            Assert.AreEqual(66, tree.PageCount);
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-022")]
    public void GetPageObjectNumber_BeforeThePageIsAdded_AllocatesOnceAndAddPageUsesIt()
    {
        WrittenObjects.Capture(objects =>
        {
            PageTreeBuilder tree = new(objects);

            int third = tree.GetPageObjectNumber(2);
            Assert.AreEqual(3, third);
            Assert.AreEqual(third, tree.GetPageObjectNumber(2));

            // Entry allocates the contents object (4), then the first page gets 5: numbers follow first reference.
            int first = tree.AddPage(Entry(objects));
            Assert.AreEqual(5, first);
            Assert.AreEqual(first, tree.GetPageObjectNumber(0));
            Assert.AreEqual(7, tree.AddPage(Entry(objects)));
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-022")]
    public void Finish_WhenAPageNumberWasAskedForButThePageNeverAdded_Throws()
    {
        WrittenObjects.Capture(objects =>
        {
            PageTreeBuilder tree = new(objects);
            _ = tree.AddPage(Entry(objects));
            _ = tree.GetPageObjectNumber(1);

            Assert.ThrowsExactly<InvalidOperationException>(tree.Finish);
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-035")]
    public void AddPage_AndFinish_AfterFinish_Throw()
    {
        WrittenObjects.Capture(objects =>
        {
            PageTreeBuilder tree = new(objects);
            _ = tree.AddPage(Entry(objects));
            tree.Finish();

            Action add = () => { _ = tree.AddPage(Entry(objects)); };
            Action ask = () => { _ = tree.GetPageObjectNumber(5); };
            Assert.ThrowsExactly<InvalidOperationException>(add);
            Assert.ThrowsExactly<InvalidOperationException>(tree.Finish);
            Assert.ThrowsExactly<InvalidOperationException>(ask);
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-035")]
    public void GetPageObjectNumber_ForAnIndexOutsideTheLimit_Throws()
    {
        WrittenObjects.Capture(objects =>
        {
            PageTreeBuilder tree = new(objects);

            Action negative = () => { _ = tree.GetPageObjectNumber(-1); };
            Action tooLarge = () => { _ = tree.GetPageObjectNumber(PageTreeBuilder.MaxPageCount); };
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(negative);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(tooLarge);
            Assert.AreEqual(3, objects.ObjectCount, "A rejected index allocates nothing.");
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-036")]
    public void AddPage_WithAnInvalidDescription_ThrowsAndAddsNothing()
    {
        WrittenObjects.Capture(objects =>
        {
            PageTreeBuilder tree = new(objects);
            PdfResourceScope scope = new();

            PdfPageEntry[] invalid =
            [
                new PdfPageEntry(0, 540, 3, scope),
                new PdfPageEntry(960, double.NaN, 3, scope),
                new PdfPageEntry(960, 540, 0, scope),
                new PdfPageEntry(960, 540, 3, null!),
                new PdfPageEntry(960, 540, 3, scope, Annotations: s_zeroNumber),
                new PdfPageEntry(960, 540, 3, scope, AdvanceAfterSeconds: -1),
            ];
            foreach (PdfPageEntry entry in invalid)
            {
                PdfPageEntry copy = entry;
                Action add = () => { _ = tree.AddPage(copy); };
                Assert.ThrowsExactly<ArgumentException>(add);
            }

            Assert.AreEqual(0, tree.PageCount);
            Assert.AreEqual(3, objects.ObjectCount, "A rejected page allocates nothing.");
        });
    }

    // Page objects ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-036")]
    [Requirement("FR-PDF-012")]
    [Requirement("SR-PDF-003")]
    public void Page_WithNothingOptional_HasTheRequiredKeysOnly()
    {
        var written = WrittenObjects.Capture(objects =>
        {
            PageTreeBuilder tree = new(objects);
            int contents = objects.AllocateObjectNumber();
            _ = tree.AddPage(new PdfPageEntry(720, 405.5, contents, new PdfResourceScope()));
            tree.Finish();
        });

        // Object 3 is the contents object, which this test does not write; object 4 is the page.
        Assert.AreEqual("<</Type/Page/Parent 2 0 R/MediaBox[0 0 720 405.5]/Resources<<>>/Contents 3 0 R>>", written[4]);
        foreach (string forbidden in new[] { "CropBox", "BleedBox", "TrimBox", "ArtBox", "Rotate", "ProcSet", "UserUnit", "Annots", "StructParents", "Tabs", "Group", "Trans", "Dur", "AF" })
        {
            Assert.IsFalse(written[4].Contains("/" + forbidden, StringComparison.Ordinal), "/" + forbidden + " must not be written when unused.");
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-036")]
    [Requirement("SR-PDF-003")]
    public void Page_WithEveryOptionalPart_WritesThemInTheDocumentedOrder()
    {
        var written = WrittenObjects.Capture(objects =>
        {
            PageTreeBuilder tree = new(objects);
            int contents = objects.AllocateObjectNumber();
            PdfResourceScope scope = new();
            _ = scope.Use(PdfResourceKind.Font, objects.AllocateObjectNumber());
            _ = tree.AddPage(new PdfPageEntry(
                960,
                540,
                contents,
                scope,
                Annotations: s_annotations,
                StructParents: 7,
                TabOrderFollowsStructure: true,
                TransparencyGroup: true,
                TransitionObject: 22,
                AdvanceAfterSeconds: 2.5,
                AssociatedFiles: s_associated));
            tree.Finish();
        });

        Assert.AreEqual(
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 960 540]/Resources<</Font<</F1 4 0 R>>>>/Contents 3 0 R"
            + "/Annots[20 0 R 21 0 R]/StructParents 7/Tabs/S/Group<</S/Transparency/CS/DeviceRGB>>/Trans 22 0 R/Dur 2.5/AF[23 0 R]>>",
            written[5]);
    }

    [TestMethod]
    [Requirement("FR-PDF-037")]
    public void Page_ResourcesAreWrittenDirectlyAndListOnlyUsedResources()
    {
        var written = WrittenObjects.Capture(objects =>
        {
            PageTreeBuilder tree = new(objects);
            PdfResourceScope scope = new();
            _ = scope.Use(PdfResourceKind.ExtGState, 40);
            _ = scope.Use(PdfResourceKind.Image, 41);
            _ = tree.AddPage(new PdfPageEntry(100, 100, objects.AllocateObjectNumber(), scope));
            tree.Finish();
        });

        Assert.Contains("/Resources<</XObject<</Im1 41 0 R>>/ExtGState<</GS1 40 0 R>>>>/Contents", written[4]);
    }

    [TestMethod]
    [Requirement("FR-PDF-012")]
    public void Page_WithFractionalSize_WritesTheMediaBoxWithFourDecimalsAtMost()
    {
        var written = WrittenObjects.Capture(objects =>
        {
            PageTreeBuilder tree = new(objects);
            _ = tree.AddPage(new PdfPageEntry(612.00004, 792.12345, objects.AllocateObjectNumber(), new PdfResourceScope()));
            tree.Finish();
        });

        Assert.Contains("/MediaBox[0 0 612 792.1235]", written[4]);
    }

    [TestMethod]
    [Requirement("FR-PDF-007")]
    public void Finish_ForTheSameDeckTwice_WritesIdenticalBytes()
    {
        static string Dump(int pages)
        {
            (WrittenObjects written, _) = BuildDeck(pages);
            return string.Join("|", written.Order.Select(number => number.ToString(CultureInfo.InvariantCulture) + ":" + written[number]));
        }

        Assert.AreEqual(Dump(300), Dump(300));
    }
}
