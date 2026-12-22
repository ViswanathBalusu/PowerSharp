// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx;
using PowerSharp.Pictures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Pictures;

/// <summary>
/// The maintenance of the images of a presentation that was loaded and is saved without any other edit (FR-IMG-048, FR-IMG-049): a page whose image was replaced is written from the model and not copied from
/// the source.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-048")]
[Requirement("FR-IMG-049")]
public sealed class ImageReplacementSaveTests
{
    private const string Fill = "<a:blip r:embed=\"rId10\"/><a:stretch><a:fillRect/></a:stretch>";
    private const string Frame = "<a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9\" cy=\"9\"/></a:xfrm>";
    private const string Rectangle = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";
    private const string Picture = "<p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"P\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill>" + Fill + "</p:blipFill><p:spPr>" + Frame + Rectangle + "</p:spPr></p:pic>";
    private const string Shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>" + Frame + Rectangle;
    private const string Filled = Shape + "<a:blipFill>" + Fill + "</a:blipFill></p:spPr></p:sp>";
    private const string Kept = Shape + "<a:solidFill><a:srgbClr val=\"FF0000\"/><x:kept r:embed=\"rId10\"/></a:solidFill></p:spPr></p:sp>";
    private const string Bullet = Shape + "</p:spPr><p:txBody><a:bodyPr/><a:p><a:pPr><a:buBlip><a:blip r:embed=\"rId10\"/></a:buBlip></a:pPr><a:r><a:t>x</a:t></a:r></a:p></p:txBody></p:sp>";
    private const string Cell = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"T\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9\" cy=\"9\"/></p:xfrm>"
        + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"9\"/></a:tblGrid><a:tr h=\"9\"><a:tc><a:txBody><a:bodyPr/><a:p/></a:txBody>"
        + "<a:tcPr><a:blipFill>" + Fill + "</a:blipFill></a:tcPr></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
    private const string Background = "<p:bg><p:bgPr><a:blipFill>" + Fill + "</a:blipFill><a:effectLst/></p:bgPr></p:bg>";

    [TestMethod]
    [DataRow(RepairDeck.Slide1, "", Picture, DisplayName = "picture")]
    [DataRow(RepairDeck.Slide1, "", Filled, DisplayName = "fill of a shape")]
    [DataRow(RepairDeck.Slide1, "", Cell, DisplayName = "fill of a table cell")]
    [DataRow(RepairDeck.Slide1, "", Bullet, DisplayName = "picture bullet")]
    [DataRow(RepairDeck.Slide1, "", Kept, DisplayName = "kept content")]
    [DataRow(RepairDeck.Slide1, Background, "", DisplayName = "background of a slide")]
    [DataRow(RepairDeck.Layout1, Background, "", DisplayName = "background of a layout")]
    [DataRow(RepairDeck.Layout1, "", Picture, DisplayName = "picture of a layout")]
    [DataRow(RepairDeck.Notes1, "", Filled, DisplayName = "fill on a notes page")]
    public void ReplaceEverywhere_IsSaved_WithoutAnotherEdit(string part, string background, string shapes)
    {
        using Presentation deck = Load(part, background, shapes);
        PresentationImage old = deck.Images.Single();
        PresentationImage next = deck.Images.Add(Png(9));

        deck.Images.ReplaceEverywhere(old, next);

        AssertOnlyImage(Png(9), deck);
        Assert.IsTrue(deck.Images.Remove(old));
        AssertOnlyImage(Png(9), deck);
    }

    [TestMethod]
    [DataRow("", Picture, DisplayName = "picture")]
    [DataRow("", Filled, DisplayName = "fill of a shape")]
    [DataRow(Background, "", DisplayName = "background")]
    public void ReplaceEverywhere_ThatIsUndone_SavesTheOldImage_AlsoAfterASave(string background, string shapes)
    {
        using Presentation deck = Load(RepairDeck.Slide1, background, shapes);
        PresentationImage old = deck.Images.Single();
        PresentationImage next = deck.Images.Add(Png(9));

        using (var transaction = DeckTransaction.Begin(deck))
        {
            deck.Images.ReplaceEverywhere(old, next);
            AssertOnlyImage(Png(9), deck);
            transaction.Rollback();
        }

        AssertOnlyImage(Png(1), deck);
        deck.Images.ReplaceEverywhere(old, next);
        AssertOnlyImage(Png(9), deck);
    }

    [TestMethod]
    public void ReplaceEverywhere_MarksOnlyThePartsThatUseTheImage()
    {
        using Presentation deck = Load(RepairDeck.Slide1, string.Empty, Picture);
        SourcePartTracker tracker = deck.SourcePackage!.Content.Tracker!;
        string[] before = [.. tracker.DirtyParts.Select(static name => name.Value)];

        deck.Images.ReplaceEverywhere(deck.Images.Single(), deck.Images.Add(Png(9)));

        // The change is one of the presentation, so the main part is dirty too.
        CollectionAssert.AreEquivalent(new[] { RepairDeck.Main, RepairDeck.Slide1 }, tracker.DirtyParts.Select(static name => name.Value).Except(before).ToArray());
    }

    [TestMethod]
    public void RemoveUnused_OfAnImageThatOnlyARelationshipNames_LeavesAPackageThatLoads()
    {
        using Presentation deck = Load(RepairDeck.Slide1, string.Empty, string.Empty);
        _ = deck.Images.RemoveUnused();

        using Presentation saved = SaveAndLoad(deck);

        Assert.IsFalse(saved.Images.Any(static image => image.Usages.Count > 0));
        Assert.HasCount(2, saved.Slides);
    }

    private static void AssertOnlyImage(byte[] expected, Presentation deck)
    {
        using Presentation saved = SaveAndLoad(deck);
        PresentationImage used = saved.Images.Single(static image => image.Usages.Count > 0);
        CollectionAssert.AreEqual(expected, used.ReadAllBytes().ToArray());
        Assert.HasCount(1, saved.SourcePackage!.Package.Parts.Where(static part => part.Name.Value.StartsWith("/ppt/media/", StringComparison.Ordinal)));
    }

    private static Presentation Load(string part, string background, string shapes)
    {
        string root = part switch
        {
            RepairDeck.Layout1 => "sldLayout",
            RepairDeck.Notes1 => "notes",
            _ => "sld",
        };
        OpcBuilder builder = new RepairDeck()
            .With(
                part,
                "<p:" + root + " xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\" xmlns:x=\"urn:test:x\"><p:cSld>" + background
                + "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + shapes + "</p:spTree></p:cSld></p:" + root + ">")
            .Build();
        BuilderPart page = builder.Parts.Single(candidate => candidate.PartName == part);
        _ = page.AddRelationship(RepairDeck.R + "/image", "../media/image1.png", id: "rId10");
        _ = builder.AddPart("/ppt/media/image1.png", "image/png", Png(1));
        return PageRoundTrip.Load(builder.Build());
    }

    private static Presentation SaveAndLoad(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return PageRoundTrip.Load(output.ToArray());
    }

    // The signature and header of a PNG of one row, told apart by its width.
    private static byte[] Png(byte width)
    {
        return
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, width, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0, 0, 0, 0,
        ];
    }
}
