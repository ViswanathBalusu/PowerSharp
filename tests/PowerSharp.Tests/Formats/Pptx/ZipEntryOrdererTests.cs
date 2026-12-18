// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.IO.Compression;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the ZIP entry orderer (<see cref="ZipEntryOrderer"/>, T21.02.05, FR-PPTX-066): the order of spec 21 section 6.7 for a deck with
/// notes, comments, media, custom XML, a signature and preserved parts, and the timestamp that every entry carries. The expected orders are typed
/// from the seven steps of section 6.7, worked out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-066")]
public sealed class ZipEntryOrdererTests
{
    private static void AssertSame(string[] expected, string[] actual)
    {
        CollectionAssert.AreEqual(expected, actual);
    }
    private static PartName N(string name)
    {
        return PartName.Parse(name);
    }

    private static ZipOrderPart P(string name, bool hasRelationships, params string[] targets)
    {
        return new ZipOrderPart(N(name), [.. targets.Select(N)], hasRelationships);
    }

    /// <summary>A deck with every kind of part. Targets are listed in the order in which the relationships part is written.</summary>
    private static ZipOrderPart[] Deck()
    {
        return
        [
            P("/ppt/presentation.xml", true, "/ppt/slideMasters/slideMaster1.xml", "/ppt/notesMasters/notesMaster1.xml", "/ppt/slides/slide1.xml", "/ppt/slides/slide2.xml", "/ppt/presProps.xml", "/ppt/viewProps.xml", "/ppt/theme/theme1.xml", "/ppt/tableStyles.xml", "/ppt/commentAuthors.xml", "/ppt/fonts/font1.fntdata"),
            P("/ppt/slideMasters/slideMaster1.xml", true, "/ppt/slideLayouts/slideLayout1.xml", "/ppt/slideLayouts/slideLayout2.xml", "/ppt/theme/theme1.xml"),
            P("/ppt/slideLayouts/slideLayout1.xml", true, "/ppt/slideMasters/slideMaster1.xml", "/ppt/media/image1.png"),
            P("/ppt/slideLayouts/slideLayout2.xml", true, "/ppt/slideMasters/slideMaster1.xml"),
            P("/ppt/notesMasters/notesMaster1.xml", true, "/ppt/theme/theme2.xml"),
            P("/ppt/slides/slide1.xml", true, "/ppt/slideLayouts/slideLayout1.xml", "/ppt/notesSlides/notesSlide1.xml", "/ppt/media/image2.png", "/ppt/comments/modernComment_256_00000000.xml"),
            P("/ppt/slides/slide2.xml", true, "/ppt/slideLayouts/slideLayout2.xml", "/ppt/media/image2.png"),
            P("/ppt/notesSlides/notesSlide1.xml", true, "/ppt/notesMasters/notesMaster1.xml", "/ppt/slides/slide1.xml"),
            P("/ppt/comments/modernComment_256_00000000.xml", false),
            P("/ppt/presProps.xml", false),
            P("/ppt/viewProps.xml", false),
            P("/ppt/tableStyles.xml", false),
            P("/ppt/commentAuthors.xml", false),
            P("/ppt/theme/theme1.xml", false),
            P("/ppt/theme/theme2.xml", false),
            P("/ppt/fonts/font1.fntdata", false),
            P("/ppt/media/image1.png", false),
            P("/ppt/media/image2.png", false),
            P("/docProps/thumbnail.jpeg", false),
            P("/docProps/custom.xml", false),
            P("/docProps/app.xml", false),
            P("/docProps/core.xml", false),
            P("/customXml/item2.xml", false),
            P("/customXml/item1.xml", true, "/customXml/itemProps1.xml"),
            P("/customXml/itemProps1.xml", false),
            P("/_xmlsignatures/origin.sigs", true, "/_xmlsignatures/sig1.xml"),
            P("/_xmlsignatures/sig1.xml", false),
            P("/ppt/printerSettings/printerSettings1.bin", false),
            P("/ppt/Extra.bin", false),
            P("/ppt/alpha.bin", false),
        ];
    }

    private static readonly string[] s_packageTargets =
    [
        "/docProps/core.xml",
        "/docProps/app.xml",
        "/ppt/presentation.xml",
        "/docProps/thumbnail.jpeg",
        "/customXml/item1.xml",
        "/customXml/item2.xml",
        "/_xmlsignatures/origin.sigs",
    ];

    private static readonly string[] s_expectedDeckOrder =
    [
        // 1 and 2
        "[Content_Types].xml",
        "_rels/.rels",

        // 3: document properties
        "docProps/core.xml",
        "docProps/app.xml",
        "docProps/custom.xml",
        "docProps/thumbnail.jpeg",

        // 4: the main part, its relationships part first
        "ppt/_rels/presentation.xml.rels",
        "ppt/presentation.xml",

        // 5: breadth first from the main part. Level one is the targets of the presentation, in relationship order.
        "ppt/slideMasters/_rels/slideMaster1.xml.rels",
        "ppt/slideMasters/slideMaster1.xml",
        "ppt/notesMasters/_rels/notesMaster1.xml.rels",
        "ppt/notesMasters/notesMaster1.xml",
        "ppt/slides/_rels/slide1.xml.rels",
        "ppt/slides/slide1.xml",
        "ppt/slides/_rels/slide2.xml.rels",
        "ppt/slides/slide2.xml",
        "ppt/presProps.xml",
        "ppt/viewProps.xml",
        "ppt/theme/theme1.xml",
        "ppt/tableStyles.xml",
        "ppt/commentAuthors.xml",
        "ppt/fonts/font1.fntdata",

        // Level two: what the level-one parts relate to, taken in the order of the level-one parts.
        "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
        "ppt/slideLayouts/slideLayout1.xml",
        "ppt/slideLayouts/_rels/slideLayout2.xml.rels",
        "ppt/slideLayouts/slideLayout2.xml",
        "ppt/theme/theme2.xml",
        "ppt/notesSlides/_rels/notesSlide1.xml.rels",
        "ppt/notesSlides/notesSlide1.xml",
        "ppt/media/image2.png",
        "ppt/comments/modernComment_256_00000000.xml",

        // Level three.
        "ppt/media/image1.png",

        // 6: parts that only the package relationships reach, in package-relationship order, then what they relate to.
        "customXml/_rels/item1.xml.rels",
        "customXml/item1.xml",
        "customXml/item2.xml",
        "_xmlsignatures/_rels/origin.sigs.rels",
        "_xmlsignatures/origin.sigs",
        "customXml/itemProps1.xml",
        "_xmlsignatures/sig1.xml",

        // 7: the rest, ordinal ignoring case.
        "ppt/alpha.bin",
        "ppt/Extra.bin",
        "ppt/printerSettings/printerSettings1.bin",
    ];

    private static ImmutableArray<ZipEntryPlan> OrderDeck(ZipOrderPart[]? parts = null)
    {
        return ZipEntryOrderer.Order(N("/ppt/presentation.xml"), [.. s_packageTargets.Select(N)], true, parts ?? Deck());
    }

    private static string[] Names(ImmutableArray<ZipEntryPlan> plan)
    {
        return [.. plan.Select(static entry => entry.ItemName)];
    }

    // ----- order ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Order_ADeckWithNotesCommentsMediaCustomXmlAndPreservedParts_FollowsSection67()
    {
        CollectionAssert.AreEqual(s_expectedDeckOrder, Names(OrderDeck()));
    }

    [TestMethod]
    public void Order_DoesNotDependOnTheOrderOfTheListOfParts()
    {
        ZipOrderPart[] reversed = [.. Deck().Reverse()];
        ZipOrderPart[] rotated = [.. Deck().Skip(7), .. Deck().Take(7)];

        CollectionAssert.AreEqual(s_expectedDeckOrder, Names(OrderDeck(reversed)));
        CollectionAssert.AreEqual(s_expectedDeckOrder, Names(OrderDeck(rotated)));
    }

    [TestMethod]
    public void Order_EveryPartAndRelationshipsPartAppearsOnceAndTheKindsAreRight()
    {
        ImmutableArray<ZipEntryPlan> plan = OrderDeck();

        Assert.AreEqual(plan.Length, plan.Select(static entry => entry.ItemName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.AreEqual(ZipEntryKind.ContentTypes, plan[0].Kind);
        Assert.AreEqual(ZipEntryKind.PackageRelationships, plan[1].Kind);
        Assert.AreEqual(default, plan[0].Part);
        Assert.AreEqual(default, plan[1].Part);

        // Every part once, a relationships part for each part that has one, and the two entries of steps 1 and 2.
        Assert.AreEqual(Deck().Length, plan.Count(static entry => entry.Kind == ZipEntryKind.Part));
        Assert.AreEqual(Deck().Count(static part => part.HasRelationships), plan.Count(static entry => entry.Kind == ZipEntryKind.PartRelationships));
        Assert.AreEqual(2 + Deck().Length + Deck().Count(static part => part.HasRelationships), plan.Length);

        for (int i = 0; i < plan.Length; i++)
        {
            if (plan[i].Kind == ZipEntryKind.PartRelationships)
            {
                Assert.AreEqual(ZipEntryKind.Part, plan[i + 1].Kind, "A relationships part is followed by its part.");
                Assert.AreEqual(plan[i].Part, plan[i + 1].Part);
            }
        }
    }

    [TestMethod]
    public void Order_ARunTwice_GivesTheSamePlan()
    {
        CollectionAssert.AreEqual(Names(OrderDeck()), Names(OrderDeck()));
    }

    [TestMethod]
    public void Order_WithoutPackageRelationships_LeavesOutThePackageRelationshipsEntry()
    {
        ImmutableArray<ZipEntryPlan> plan = ZipEntryOrderer.Order(null, [], false, [P("/ppt/b.bin", false), P("/ppt/a.bin", false)]);

        AssertSame(["[Content_Types].xml", "ppt/a.bin", "ppt/b.bin"], Names(plan));
    }

    [TestMethod]
    public void Order_WithoutAMainPart_SkipsSteps4And5AndStillWritesEveryPart()
    {
        ImmutableArray<ZipEntryPlan> plan = ZipEntryOrderer.Order(
            null,
            [N("/customXml/item1.xml")],
            true,
            [P("/ppt/presentation.xml", true, "/ppt/slides/slide1.xml"), P("/ppt/slides/slide1.xml", false), P("/customXml/item1.xml", false)]);

        // The package relationship leads to the item; the presentation, which nothing leads to, is written in step 7.
        AssertSame(["[Content_Types].xml", "_rels/.rels", "customXml/item1.xml", "ppt/_rels/presentation.xml.rels", "ppt/presentation.xml", "ppt/slides/slide1.xml"], Names(plan));
    }

    [TestMethod]
    public void Order_IgnoresTargetsThatAreNotParts_AndWritesAPartOnce()
    {
        ZipOrderPart[] parts =
        [
            P("/ppt/presentation.xml", true, "/ppt/slides/slide1.xml", "/ppt/slides/missing.xml", "/ppt/presentation.xml", "/ppt/slides/slide1.xml"),
            P("/ppt/slides/slide1.xml", true, "/ppt/presentation.xml", "/ppt/slides/slide1.xml"),
        ];

        ImmutableArray<ZipEntryPlan> plan = ZipEntryOrderer.Order(N("/ppt/presentation.xml"), [N("/ppt/presentation.xml"), N("/ppt/gone.xml")], true, parts);

        AssertSame([
                "[Content_Types].xml",
                "_rels/.rels",
                "ppt/_rels/presentation.xml.rels",
                "ppt/presentation.xml",
                "ppt/slides/_rels/slide1.xml.rels",
                "ppt/slides/slide1.xml",
            ], Names(plan));
    }

    [TestMethod]
    public void Order_ADocumentPropertiesPartThatTheMainPartRelatesTo_IsWrittenInStep3Only()
    {
        ZipOrderPart[] parts = [P("/ppt/presentation.xml", true, "/docProps/app.xml", "/ppt/slides/slide1.xml"), P("/docProps/app.xml", false), P("/ppt/slides/slide1.xml", false)];

        ImmutableArray<ZipEntryPlan> plan = ZipEntryOrderer.Order(N("/ppt/presentation.xml"), [N("/ppt/presentation.xml"), N("/docProps/app.xml")], true, parts);

        AssertSame(["[Content_Types].xml", "_rels/.rels", "docProps/app.xml", "ppt/_rels/presentation.xml.rels", "ppt/presentation.xml", "ppt/slides/slide1.xml"], Names(plan));
    }

    [TestMethod]
    public void Order_ARelationshipCycle_Ends()
    {
        ZipOrderPart[] parts = [P("/ppt/presentation.xml", true, "/ppt/a.xml"), P("/ppt/a.xml", true, "/ppt/b.xml"), P("/ppt/b.xml", true, "/ppt/a.xml", "/ppt/presentation.xml")];

        ImmutableArray<ZipEntryPlan> plan = ZipEntryOrderer.Order(N("/ppt/presentation.xml"), [], false, parts);

        Assert.AreEqual(1 + 6, plan.Length);
        AssertSame(["ppt/_rels/a.xml.rels", "ppt/a.xml", "ppt/_rels/b.xml.rels", "ppt/b.xml"], Names(plan).Skip(3).ToArray());
    }

    [TestMethod]
    public void Order_NamesThatDifferInCase_AreOnePart()
    {
        ZipOrderPart[] parts = [P("/ppt/presentation.xml", false, "/PPT/Slides/Slide1.xml"), P("/ppt/slides/slide1.xml", false)];

        ImmutableArray<ZipEntryPlan> plan = ZipEntryOrderer.Order(N("/ppt/presentation.xml"), [], false, parts);

        AssertSame(["[Content_Types].xml", "ppt/presentation.xml", "ppt/slides/slide1.xml"], Names(plan));
    }

    [TestMethod]
    public void Order_WithAnEmptyListOfParts_HoldsOnlyTheContentTypes()
    {
        ImmutableArray<ZipEntryPlan> plan = ZipEntryOrderer.Order(null, [], false, []);

        AssertSame(["[Content_Types].xml"], Names(plan));
    }

    [TestMethod]
    public void Order_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipEntryOrderer.Order(null, null!, false, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipEntryOrderer.Order(null, [], false, null!));
        Assert.ThrowsExactly<ArgumentException>(() => ZipEntryOrderer.Order(null, [], false, [P("/ppt/a.xml", false), P("/PPT/A.xml", false)]));
        Assert.ThrowsExactly<ArgumentException>(() => ZipEntryOrderer.Order(null, [], false, [P("/ppt/_rels/a.xml.rels", false)]));
        Assert.ThrowsExactly<ArgumentException>(() => ZipEntryOrderer.Order(null, [], false, [new ZipOrderPart(default, [], false)]));
        Assert.ThrowsExactly<ArgumentException>(() => ZipEntryOrderer.Order(null, [], false, [new ZipOrderPart(N("/ppt/a.xml"), default, false)]));
        Assert.ThrowsExactly<ArgumentException>(() => ZipEntryOrderer.Order(N("/ppt/presentation.xml"), [], false, [P("/ppt/a.xml", false)]));
    }

    // ----- timestamp --------------------------------------------------------------------------------------------------------------------

    private static (string Name, DateTime Time)[] WriteAndRead(ImmutableArray<ZipEntryPlan> plan, ZipWriteOptions options)
    {
        using var stream = new MemoryStream();
        using (OperationScope scope = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink())))
        using (var writer = new DeterministicZipWriter(stream, options, scope))
        {
            foreach (ZipEntryPlan entry in plan)
            {
                using Stream content = writer.CreateEntry(entry.ItemName);
                content.WriteByte((byte)'x');
            }

            writer.Finish();
        }

        stream.Position = 0;
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        return [.. archive.Entries.Select(static entry => (entry.FullName, entry.LastWriteTime.DateTime))];
    }

    [TestMethod]
    public void CreateWriteOptions_TheDefaultTimestamp_IsTheFirstInstantOfMsDosTime()
    {
        ZipWriteOptions options = ZipEntryOrderer.CreateWriteOptions(new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Unspecified));

        Assert.AreEqual(new DateTime(1980, 1, 1, 0, 0, 0), options.EntryTimestamp);

        (string Name, DateTime Time)[] entries = WriteAndRead(OrderDeck(), options);

        CollectionAssert.AreEqual(s_expectedDeckOrder, entries.Select(static entry => entry.Name).ToArray());
        Assert.IsTrue(entries.All(static entry => entry.Time == new DateTime(1980, 1, 1, 0, 0, 0)));
    }

    [TestMethod]
    public void CreateWriteOptions_ACustomTimestamp_IsOnEveryEntryWithTwoSecondResolution()
    {
        // 05:07 and a fraction: the DOS time holds even seconds, so the entries read back as 05:06.
        var timestamp = new DateTime(2021, 3, 4, 5, 6, 7, 900, DateTimeKind.Utc);
        ZipWriteOptions options = ZipEntryOrderer.CreateWriteOptions(timestamp);

        (string Name, DateTime Time)[] entries = WriteAndRead(OrderDeck(), options);

        Assert.AreEqual(s_expectedDeckOrder.Length, entries.Length);
        Assert.IsTrue(entries.All(static entry => entry.Time == new DateTime(2021, 3, 4, 5, 6, 6)));
    }

    [TestMethod]
    public void CreateWriteOptions_KeepsTheOtherOptionsOfTheTemplate()
    {
        var template = new ZipWriteOptions { CompressionLevel = 0, Zip64 = Zip64Mode.Always };

        ZipWriteOptions options = ZipEntryOrderer.CreateWriteOptions(new DateTime(2000, 1, 1), template);

        Assert.AreEqual(0, options.CompressionLevel);
        Assert.AreEqual(Zip64Mode.Always, options.Zip64);
        Assert.AreEqual(new DateTime(2000, 1, 1), options.EntryTimestamp);
        Assert.AreEqual(ZipWriteOptions.MinEntryTimestamp, template.EntryTimestamp, "The template is not changed.");
    }

    [TestMethod]
    public void CreateWriteOptions_ATimestampOutsideTheMsDosRange_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ZipEntryOrderer.CreateWriteOptions(new DateTime(1979, 12, 31, 23, 59, 59)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ZipEntryOrderer.CreateWriteOptions(new DateTime(2108, 1, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ZipEntryOrderer.CreateWriteOptions(DateTime.MinValue));
    }

    [TestMethod]
    public void CreateWriteOptions_TheLastRepresentableInstant_IsAccepted()
    {
        ZipWriteOptions options = ZipEntryOrderer.CreateWriteOptions(new DateTime(2107, 12, 31, 23, 59, 59));

        Assert.AreEqual(new DateTime(2107, 12, 31, 23, 59, 59), options.EntryTimestamp);
    }
}
