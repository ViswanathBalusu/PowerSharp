// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcContentTypeRegistration = PowerSharp.Testing.Builders.OpcContentTypeRegistration;
using ZipEntrySpec = PowerSharp.Testing.Builders.ZipEntrySpec;
using ZipExtraField = PowerSharp.Testing.Builders.ZipExtraField;
using ZipLayout = PowerSharp.Testing.Builders.ZipLayout;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// Interleaved parts and the growth hint (T06.09.07, FR-PKG-189, FR-PKG-190): the pieces <c>&lt;part&gt;/[n].piece</c> and
/// <c>&lt;part&gt;/[n].last.piece</c> are reassembled in numeric order when pieces 0 to n are present with exactly one last piece, and are ignored with
/// PS0637 otherwise; the growth-hint padding of a local header is ignored on read and is not written. Names, orders and bytes are written out in the
/// tests, and packages are built with the independent <see cref="OpcBuilder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-189")]
[Requirement("FR-PKG-190")]
public sealed class InterleavedPartTests
{
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const ushort GrowthHintId = 0xA220;
    private const string RelsContentType = "application/vnd.openxmlformats-package.relationships+xml";

    // The three pieces of /ppt/slides/slide1.xml and the part that they make: the cuts are in the middle of a tag and between two tags.
    private const string PieceA = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/ma";
    private const string PieceB = "in\"><p:cSld><p:spTree/>";
    private const string PieceC = "</p:cSld></p:sld>";
    private const string Slide = PieceA + PieceB + PieceC;

    private static readonly int[] s_pieceEntries = [3, 4, 5];

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4, 0x89];

    // ---- reassembly ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Open_ThreePiecesInShuffledItemOrder_AreOnePartInNumericOrder()
    {
        // Directory order: presentation, piece 2 (the last), the image, piece 0, the slide's relationships, piece 1, then the core properties.
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[2].last.piece", PieceC),
            new BuilderPart("/ppt/media/image1.png", "image/png", s_png) { Registration = OpcContentTypeRegistration.Default },
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", PieceA, declared: true).AddRelationship(ImageType, "../media/image1.png"),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[1].piece", PieceB));
        builder.ConfigureEntry = static entry =>
        {
            if (Encoding.ASCII.GetString(entry.NameBytes) == "ppt/slides/slide1.xml/[1].piece")
            {
                entry.Method = ZipEntrySpec.MethodDeflate;
            }
        };
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(
            "/ppt/presentation.xml|/ppt/media/image1.png|/ppt/slides/slide1.xml|/docProps/core.xml",
            string.Join("|", package.Parts.Select(static p => p.Name.Value)),
            "The part takes the place of its piece 0.");
        OpcPart slide = package.GetPart(PartName.Parse("/ppt/slides/slide1.xml"))!;
        Assert.AreEqual(SlideContentType, slide.ContentType);
        Assert.AreEqual(Encoding.UTF8.GetByteCount(Slide), slide.Length);
        Assert.AreEqual(Slide, Encoding.UTF8.GetString(ReadAll(slide)));
        Assert.AreEqual(Slide, Encoding.UTF8.GetString(ReadAll(slide)), "Every open reads the pieces again.");
        Assert.IsFalse(slide.IsModified);
        Assert.AreEqual("/ppt/media/image1.png", slide.Relationships[0].ResolvedTarget!.Value.Value);
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    public void Open_PiecesInNumericOrder_AreOnePart()
    {
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", PieceA, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[1].piece", PieceB),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[2].last.piece", PieceC));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(Slide, Encoding.UTF8.GetString(ReadAll(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml"))!)));
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    public void Open_PiecesWithTwoDigitNumbers_AreOrderedNumericallyNotAsText()
    {
        // Eleven pieces "0" to "9" and "10": ordered as text, "[10]" would come second.
        string[] chunks = [.. Enumerable.Range(0, 11).Select(static i => "<c" + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture) + "/>")];
        var pieces = new List<BuilderPart>();
        for (int i = 10; i >= 0; i--)
        {
            string suffix = i == 10 ? ".last.piece" : ".piece";
            pieces.Add(Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[" + i + "]" + suffix, chunks[i], declared: i == 0));
        }

        using var run = new Run(Deck([.. pieces]).Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(string.Concat(chunks), Encoding.UTF8.GetString(ReadAll(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml"))!)));
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    public void Open_PieceNamesWithOtherCase_AreAccepted()
    {
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "PPT/Slides/SLIDE1.xml/[1].LAST.Piece", PieceB + PieceC),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].PIECE", PieceA, declared: true));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(Slide, Encoding.UTF8.GetString(ReadAll(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml"))!)));
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    public void Open_SinglePieceThatIsLast_IsAPart()
    {
        OpcBuilder builder = Deck(Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].last.piece", Slide, declared: true));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(Slide, Encoding.UTF8.GetString(ReadAll(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml"))!)));
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    public void Open_PartWithoutContentType_GetsOneInferredFromItsFirstPiece()
    {
        // The PNG signature is in piece 0 even though piece 1 is first in the directory.
        var piece0 = new BuilderPart("/ppt/media/picture.bin", "x/unused", s_png[..24]) { ItemNameOverride = "ppt/media/picture.bin/[0].piece", Registration = OpcContentTypeRegistration.None };
        var piece1 = new BuilderPart("/ppt/media/picture.bin", "x/unused", s_png[24..]) { ItemNameOverride = "ppt/media/picture.bin/[1].last.piece", Registration = OpcContentTypeRegistration.None };
        using var run = new Run(Deck(piece1, piece0).Build());
        using OpcPackage package = run.Open();

        OpcPart part = package.GetPart(PartName.Parse("/ppt/media/picture.bin"))!;
        Assert.AreEqual("image/png", part.ContentType);
        CollectionAssert.AreEqual(s_png, ReadAll(part));
        Assert.AreEqual(1, run.Count("PS0623"));
    }

    [TestMethod]
    public void Open_ReadsNoPieceAtOpenAndReadsEveryPieceOnRead()
    {
        // [Content_Types].xml, /_rels/.rels, presentation, piece 2, piece 0, piece 1, core properties: entries 0 to 6.
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[2].last.piece", PieceC),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", PieceA, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[1].piece", PieceB));
        builder.ConfigureZip = static zip => zip.Comment = new byte[ushort.MaxValue];
        ZipLayout layout = builder.BuildLayout();
        using var run = new Run(layout.ToArray());
        using OpcPackage package = run.Open();

        foreach (int index in s_pieceEntries)
        {
            Assert.IsFalse(run.Source.Overlaps(layout.Entries[index]), "The data of piece entry " + index + " was read at open.");
        }

        OpcPart slide = package.GetPart(PartName.Parse("/ppt/slides/slide1.xml"))!;
        using (Stream stream = slide.OpenRead())
        {
            int first = stream.ReadByte();

            Assert.AreEqual((int)'<', first);
            Assert.IsTrue(run.Source.Overlaps(layout.Entries[4]), "The first read opens piece 0.");
            Assert.IsFalse(run.Source.Overlaps(layout.Entries[3]), "Piece 2 is not read before the pieces in front of it.");
        }

        Assert.AreEqual(Slide, Encoding.UTF8.GetString(ReadAll(slide)));
        foreach (int index in s_pieceEntries)
        {
            Assert.IsTrue(run.Source.Overlaps(layout.Entries[index]), "The data of piece entry " + index + " was not read.");
        }
    }

    [TestMethod]
    public void OpenRead_AfterDispose_ThrowsObjectDisposedException()
    {
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", PieceA, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[1].last.piece", PieceB + PieceC));
        using var run = new Run(builder.Build());
        OpcPackage package = run.Open();
        OpcPart slide = package.GetPart(PartName.Parse("/ppt/slides/slide1.xml"))!;

        package.Dispose();

        _ = Assert.Throws<ObjectDisposedException>(() => slide.OpenRead());
    }

    [TestMethod]
    public void OpenRead_PiecesTogetherOverTheEntryLimit_FailAtTheLimit()
    {
        // Every piece is within the limit of 2,500 bytes, the part of 3,000 bytes is not.
        string chunk = new('x', 1_000);
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", chunk, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[1].piece", chunk),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[2].last.piece", chunk));
        using var run = new Run(builder.Build(), ResourceLimits.Server with { MaxEntryUncompressedBytes = 2_500 });
        using OpcPackage package = run.Open();
        OpcPart slide = package.GetPart(PartName.Parse("/ppt/slides/slide1.xml"))!;

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadAll(slide));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(3_000L, slide.Length);
    }

    // ---- pieces that do not make a part ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Open_PieceMissing_IgnoresThePartWithPS0637()
    {
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", PieceA, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[2].last.piece", PieceC));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.AreEqual("/ppt/presentation.xml|/docProps/core.xml", string.Join("|", package.Parts.Select(static p => p.Name.Value)));
        Diagnostic diagnostic = run.Sink.Diagnostics.Single(static d => d.Code.Value == "PS0637");
        Assert.AreEqual("/ppt/slides/slide1.xml", diagnostic.Location?.PartName);
        Assert.AreEqual(0, run.Count("PS0613"), "Pieces are not invalid names.");
    }

    [TestMethod]
    public void Open_FirstPieceMissing_IgnoresThePartWithPS0637()
    {
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[1].piece", PieceB, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[2].last.piece", PieceC));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.AreEqual(1, run.Count("PS0637"));
    }

    [TestMethod]
    public void Open_TwoLastPieces_IgnoresThePartWithPS0637()
    {
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", PieceA, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[1].last.piece", PieceB),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[2].last.piece", PieceC));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.AreEqual(1, run.Count("PS0637"), "One report for the part, not one for each piece.");
        Assert.AreEqual(2, package.Parts.Count, "Presentation and core properties remain; the three pieces are no parts.");
    }

    [TestMethod]
    public void Open_NoLastPiece_IgnoresThePartWithPS0637()
    {
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", PieceA, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[1].piece", PieceB));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.AreEqual(1, run.Count("PS0637"));
    }

    [TestMethod]
    public void Open_LastPieceThatIsNotTheHighest_IgnoresThePartWithPS0637()
    {
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].last.piece", PieceA, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[1].piece", PieceB));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.AreEqual(1, run.Count("PS0637"));
    }

    [TestMethod]
    public void Open_NumberThatRepeats_IgnoresThePartWithPS0637()
    {
        // "[00]" is the number 0 again.
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", PieceA, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[00].piece", PieceB),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[1].last.piece", PieceC));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.AreEqual(1, run.Count("PS0637"));
    }

    [TestMethod]
    public void Open_NumberTooLargeForAnInt_IgnoresThePartWithPS0637()
    {
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", PieceA, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[99999999999999999999].last.piece", PieceC));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.AreEqual(1, run.Count("PS0637"));
    }

    [TestMethod]
    public void Open_PieceThatCannotBeRead_IgnoresThePartWithPS0637()
    {
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", PieceA, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[1].last.piece", PieceB + PieceC));
        builder.ConfigureEntry = static entry =>
        {
            if (Encoding.ASCII.GetString(entry.NameBytes) == "ppt/slides/slide1.xml/[1].last.piece")
            {
                entry.Flags = 0x0001;
                entry.CentralFlags = 0x0001;
            }
        };
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.AreEqual(1, run.Count("PS0604"), "The encrypted piece is reported by the ZIP layer.");
        Assert.AreEqual(1, run.Count("PS0637"));
    }

    [TestMethod]
    public void Open_TwoPartsWithOnePartIncomplete_KeepsTheCompleteOne()
    {
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", PieceA, declared: true),
            Piece("/ppt/slides/slide2.xml", "ppt/slides/slide2.xml/[0].piece", "<a/>", declared: true),
            Piece("/ppt/slides/slide2.xml", "ppt/slides/slide2.xml/[1].last.piece", "<b/>"));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.AreEqual("<a/><b/>", Encoding.UTF8.GetString(ReadAll(package.GetPart(PartName.Parse("/ppt/slides/slide2.xml"))!)));
        Diagnostic diagnostic = run.Sink.Diagnostics.Single(static d => d.Code.Value == "PS0637");
        Assert.AreEqual("/ppt/slides/slide1.xml", diagnostic.Location?.PartName);
    }

    [TestMethod]
    public void Open_PlainItemAndPiecesWithOneName_KeepsThePlainItem()
    {
        OpcBuilder builder = Deck(
            new BuilderPart("/ppt/slides/slide1.xml", SlideContentType, "<plain/>"),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].last.piece", Slide, declared: false));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual("<plain/>", Encoding.UTF8.GetString(ReadAll(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml"))!)));
        Assert.AreEqual(1, run.Count("PS0612"));
        Assert.AreEqual(0, run.Count("PS0637"));
    }

    [TestMethod]
    public void Open_PiecesWhoseNameIsTheFolderOfAPlainPart_AreIgnoredWithPS0621()
    {
        OpcBuilder builder = Deck(
            new BuilderPart("/ppt/slides/slide1.xml/inner.xml", SlideContentType, "<inner/>"),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].last.piece", Slide, declared: false));
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.IsNotNull(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml/inner.xml")));
        Assert.AreEqual(1, run.Count("PS0621"));
    }

    [TestMethod]
    public void Open_PiecesOfARelationshipsPart_AreIgnoredWithPS0637()
    {
        OpcBuilder builder = Deck(
            new BuilderPart("/ppt/_rels/presentation.xml.rels", RelsContentType, []) { ItemNameOverride = "ppt/_rels/presentation.xml.rels/[0].last.piece", Registration = OpcContentTypeRegistration.None });
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(1, run.Count("PS0637"));
        Assert.AreEqual(0, package.GetPart(PartName.Parse("/ppt/presentation.xml"))!.Relationships.Count);
        Assert.AreEqual("/ppt/presentation.xml|/docProps/core.xml", string.Join("|", package.Parts.Select(static p => p.Name.Value)));
    }

    [TestMethod]
    public void Open_PiecesOfTheContentTypesStream_AreIgnoredWithPS0637()
    {
        OpcBuilder builder = Deck(
            new BuilderPart("/x.xml", RelsContentType, "<a/>") { ItemNameOverride = "[Content_Types].xml/[0].last.piece", Registration = OpcContentTypeRegistration.None });
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(1, run.Count("PS0637"));
        Assert.AreEqual(0, run.Count("PS0613"));
        Assert.AreEqual(PresentationContentType, package.GetPart(PartName.Parse("/ppt/presentation.xml"))!.ContentType, "The real content-types stream is used.");
    }

    [TestMethod]
    [DataRow("ppt/slides/slide1.xml/[0].pieces")]
    [DataRow("ppt/slides/slide1.xml/[].piece")]
    [DataRow("ppt/slides/slide1.xml/[a].piece")]
    [DataRow("ppt/slides/slide1.xml/[-1].piece")]
    [DataRow("ppt/slides/slide1.xml/x[0].piece")]
    [DataRow("ppt/slides/slide1.xml/[0] .piece")]
    [DataRow("ppt/slides/slide1.xml/[0].piece.xml")]
    [DataRow("ppt/slides/slide1.xml/[0].lastpiece")]
    [DataRow("[0].piece")]
    [DataRow("ppt/slides/slide1.xml/[0].piece/")]
    [DataRow("ppt//[0].piece")]
    [DataRow("ppt\\slides/[0].piece")]
    [DataRow("a/../[0].piece")]
    public void Open_ItemsThatLookLikePiecesButAreNot_AreInvalidNamesWithPS0613(string itemName)
    {
        OpcBuilder builder = Deck(new BuilderPart("/x.xml", SlideContentType, "<a/>") { ItemNameOverride = itemName, Registration = OpcContentTypeRegistration.None });
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(0, run.Count("PS0637"));
        bool folder = itemName.EndsWith('/');
        Assert.AreEqual(folder ? 0 : 1, run.Count("PS0613"), string.Join(", ", run.Codes));
    }

    // ---- the mapping, without a package ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void MapAll_ShuffledPieces_MakesThePartAtPiece0AndKeepsThePiecesApart()
    {
        // Entry offsets are 100 apart, so that the diagnostics can be told to belong to their entries.
        ZipPartMapping mapped = MapAll("a.xml/[2].last.piece", "b.xml", "a.xml/[0].piece", "a.xml/[1].piece");

        CollectionAssert.AreEqual(
            new[] { ZipItemKind.PieceItem, ZipItemKind.Part, ZipItemKind.Part, ZipItemKind.PieceItem },
            mapped.Items.Select(static i => i.Kind).ToArray());
        Assert.AreEqual("/a.xml", mapped.Items[2].Name.Value);
        Assert.AreEqual(1, mapped.Interleaved.Count);
        InterleavedPart part = mapped.Interleaved[2];
        Assert.AreEqual("/a.xml", part.Name.Value);
        Assert.AreEqual("2,3,0", string.Join(",", part.Pieces.Select(static e => e.Index)), "Pieces in numeric order.");
        Assert.AreEqual(30L, part.Length);
    }

    [TestMethod]
    public void MapAll_PiecesOfTwoParts_AreOrderedByTheFirstPieceInTheDirectory()
    {
        ZipPartMapping mapped = MapAll("b.xml/[1].last.piece", "a.xml/[0].last.piece", "b.xml/[0].piece");

        Assert.AreEqual(2, mapped.Interleaved.Count);
        Assert.AreEqual("1,2", string.Join(",", mapped.Interleaved.Keys.Order()));
        Assert.AreEqual("/a.xml", mapped.Interleaved[1].Name.Value);
        Assert.AreEqual("/b.xml", mapped.Interleaved[2].Name.Value);
    }

    [TestMethod]
    public void MapAll_MissingPiece_ReportsOnceWithTheNameAndTheOffsetOfTheFirstPiece()
    {
        var sink = new CollectingDiagnosticsSink();
        ZipPartMapping mapped = MapAll(sink, "x", "a.xml/[3].last.piece", "a.xml/[0].piece", "a.xml/[1].piece");

        Assert.AreEqual(0, mapped.Interleaved.Count);
        Assert.IsTrue(mapped.Items.Skip(1).All(static i => i.Kind == ZipItemKind.PieceItem));
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS0637", diagnostic.Code.Value);
        Assert.AreEqual("/a.xml", diagnostic.Location?.PartName);
        Assert.AreEqual(100L, diagnostic.Location?.ByteOffset);
    }

    [TestMethod]
    [DataRow("a/[0].piece", true, "/a", 0, false)]
    [DataRow("a/[12].last.piece", true, "/a", 12, true)]
    [DataRow("a/b.xml/[007].piece", true, "/a/b.xml", 7, false)]
    [DataRow("a/[2147483647].piece", true, "/a", int.MaxValue, false)]
    [DataRow("a/[2147483648].piece", true, "/a", int.MaxValue, false)]
    [DataRow("a/[0].Last.PIECE", true, "/a", 0, true)]
    [DataRow("docProps/café.xml/[0].piece", true, "/docProps/caf%C3%A9.xml", 0, false)]
    [DataRow("a/[0].piece.", false, "", 0, false)]
    [DataRow("a/[0]piece", false, "", 0, false)]
    [DataRow("a/[0].last", false, "", 0, false)]
    [DataRow("a/[0٣].piece", false, "", 0, false)]
    [DataRow("/[0].piece", false, "", 0, false)]
    [DataRow("a/[0].ıast.piece", false, "", 0, false)]
    public void TryParse_PieceItemNames(string itemName, bool expected, string part, int number, bool isLast)
    {
        bool parsed = InterleavedParts.TryParse(itemName, 5, out PieceItem piece);

        Assert.AreEqual(expected, parsed);
        if (expected)
        {
            Assert.AreEqual(5, piece.EntryIndex);
            Assert.IsFalse(piece.IsContentTypes);
            Assert.AreEqual(part, piece.Part.Value);
            Assert.AreEqual(number, piece.Number);
            Assert.AreEqual(isLast, piece.IsLast);
        }
    }

    [TestMethod]
    public void TryParse_ContentTypesStream_IsMarked()
    {
        Assert.IsTrue(InterleavedParts.TryParse("[content_types].XML/[3].piece", 1, out PieceItem piece));
        Assert.IsTrue(piece.IsContentTypes);
        Assert.AreEqual(3, piece.Number);
    }

    // ---- growth hint -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Open_GrowthHintInEveryHeader_IsIgnored()
    {
        // The field of the standard: header id 0xA220, then the signature 0xA028, the initial padding value and the padding.
        byte[] data = new byte[2 + 2 + 30];
        BinaryPrimitives.WriteUInt16LittleEndian(data, 0xA028);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2), 0x1234);
        OpcBuilder builder = Deck(
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[0].piece", PieceA, declared: true),
            Piece("/ppt/slides/slide1.xml", "ppt/slides/slide1.xml/[1].last.piece", PieceB + PieceC));
        builder.ConfigureEntry = entry =>
        {
            entry.LocalExtraFields.Add(new ZipExtraField(GrowthHintId, data));
            entry.CentralExtraFields.Add(new ZipExtraField(GrowthHintId, data));
        };
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(
            "/ppt/presentation.xml|/ppt/slides/slide1.xml|/docProps/core.xml",
            string.Join("|", package.Parts.Select(static p => p.Name.Value)));
        Assert.AreEqual(Slide, Encoding.UTF8.GetString(ReadAll(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml"))!)));
        Assert.AreEqual("<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>", Encoding.UTF8.GetString(ReadAll(package.GetPart(PartName.Parse("/ppt/presentation.xml"))!)));
        Assert.AreEqual(1, package.Relationships.Count);
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    public void ZipWriter_WritesNoGrowthHintAndNoExtraFieldAtAll()
    {
        using var output = new MemoryStream();
        using (OperationScope scope = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink())))
        using (var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope))
        {
            foreach ((string name, string text) in new[] { ("[Content_Types].xml", "<Types/>"), ("ppt/slides/slide1.xml", Slide), ("docProps/core.xml", "<c/>") })
            {
                using Stream entry = writer.CreateEntry(name);
                entry.Write(Encoding.UTF8.GetBytes(text));
            }

            writer.Finish();
        }

        byte[] archive = output.ToArray();
        int headers = 0;
        for (int offset = 0; offset + 30 <= archive.Length; offset++)
        {
            // Local file headers: signature PK\3\4, name length at 26 and extra length at 28.
            if (archive[offset] == 0x50 && archive[offset + 1] == 0x4B && archive[offset + 2] == 3 && archive[offset + 3] == 4)
            {
                headers++;
                Assert.AreEqual(0, BinaryPrimitives.ReadUInt16LittleEndian(archive.AsSpan(offset + 28)), "A local header has an extra field.");
            }
        }

        Assert.AreEqual(3, headers);
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------------------

    // [Content_Types].xml, /_rels/.rels, the presentation, then the given parts, then the core properties.
    private static OpcBuilder Deck(params BuilderPart[] parts)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationContentType, "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>");
        foreach (BuilderPart part in parts)
        {
            builder.AddPart(part);
        }

        builder.AddPart("/docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml", "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"/>");
        return builder;
    }

    // A piece: the part that it belongs to is declared once, by its piece 0.
    private static BuilderPart Piece(string partName, string itemName, string content, bool declared = false)
    {
        return new BuilderPart(partName, SlideContentType, content)
        {
            ItemNameOverride = itemName,
            Registration = declared ? OpcContentTypeRegistration.Override : OpcContentTypeRegistration.None,
        };
    }

    private static ZipPartMapping MapAll(params string[] names)
    {
        return MapAll(new CollectingDiagnosticsSink(), names);
    }

    private static ZipPartMapping MapAll(CollectingDiagnosticsSink sink, params string[] names)
    {
        // Every entry is 10 bytes, and the central header offsets are 100 apart.
        ImmutableArray<ZipEntryInfo> entries = [.. names.Select(static (name, index) => new ZipEntryInfo(index, name, ZipNameSource.Ascii, index * 100L, 20, 20, 0, 0, 0, 0, 0, 0, 10, 0, 0, 0, false))];
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        return ZipPartMapper.MapAll(entries, validity: null, scope);
    }

    private static byte[] ReadAll(OpcPart part)
    {
        using Stream stream = part.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private sealed class Run : IDisposable
    {
        public Run(byte[] package, ResourceLimits? limits = null)
        {
            Source = new RecordingStream(package);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public RecordingStream Source { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public int Count(string code)
        {
            return Sink.Diagnostics.Count(d => d.Code.Value == code);
        }

        public OpcPackage Open()
        {
            return OpcPackage.Open(Source, PackageReadOptions.Default, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
            Source.Dispose();
        }
    }

    /// <summary>A read-only memory stream that records the byte range of every read, so that a test can prove which entries of a package were read.</summary>
    private sealed class RecordingStream : MemoryStream
    {
        private readonly Lock _gate = new();
        private readonly List<(long Start, long End)> _reads = [];

        public RecordingStream(byte[] data)
            : base(data, writable: false)
        {
        }

        public bool Overlaps(PowerSharp.Testing.Builders.ZipEntryLayout entry)
        {
            long start = entry.DataOffset;
            long end = start + entry.DataLength;
            lock (_gate)
            {
                return _reads.Any(read => read.Start < end && start < read.End);
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            long start = Position;
            int read = base.Read(buffer, offset, count);
            Record(start, read);
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            long start = Position;
            int read = base.Read(buffer);
            Record(start, read);
            return read;
        }

        public override int ReadByte()
        {
            long start = Position;
            int value = base.ReadByte();
            Record(start, value < 0 ? 0 : 1);
            return value;
        }

        private void Record(long start, int count)
        {
            if (count <= 0)
            {
                return;
            }

            lock (_gate)
            {
                _reads.Add((start, start + count));
            }
        }
    }
}
