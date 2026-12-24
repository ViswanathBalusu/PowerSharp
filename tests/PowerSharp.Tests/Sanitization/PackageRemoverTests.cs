// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Inspection;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Resources;
using PowerSharp.RichText;
using PowerSharp.Sanitization;
using PowerSharp.SecurityScanning;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Sanitizing;

/// <summary>Tests of the removal of files, links, macros and unused parts (T40.14.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-082")]
public sealed class PackageRemoverTests
{
    [TestMethod]
    public void AnEmbeddedObject_BecomesItsPicture_InItsPlace()
    {
        using Presentation source = ScanDecks.WithFile("data"u8.ToArray(), "a.txt");
        Shape before = source.Slides[0].Shapes.Shapes[^1];
        before.Name = "Data";
        before.AltText = "A file";
        using Presentation deck = ObjectDecks.Load(ObjectDecks.Save(source));

        SanitizeResult result = deck.Sanitize(SanitizeCategory.EmbeddedObjects);
        using Presentation loaded = deck.SaveAndLoad();

        var picture = (PictureFrame)loaded.Slides[0].Shapes.Shapes[^1];
        Assert.AreEqual(before.Id, picture.Id);
        Assert.AreEqual("Data", picture.Name);
        Assert.AreEqual("A file", picture.AltText);
        Assert.AreEqual(before.GetEffectiveFrame().Value, picture.GetEffectiveFrame().Value);
        Assert.IsNotNull(picture.Image);
        Assert.IsEmpty(result.NotRemoved);
        Assert.IsFalse(ObjectDecks.PartNames(deck.Bytes()).Any(static name => name.Contains("embeddings", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void OnlyPrograms_GoWithTheirCategory()
    {
        using Presentation deck = ScanDecks.WithFile([0x4D, 0x5A, 0, 0], "a.bin");
        _ = deck.Slides[0].Shapes.Shapes.AddOleObject(new OleEmbeddingRequest("data"u8.ToArray(), "a.txt"), ScanDecks.Box);

        _ = deck.Sanitize(SanitizeCategory.OleExecutables);

        Assert.IsEmpty(deck.Rules(SecurityCheck.EmbeddedObjects));
        Assert.HasCount(1, deck.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>());
    }

    [TestMethod]
    public void AControl_BecomesItsPicture()
    {
        using Presentation deck = ScanDecks.Create();
        _ = deck.Slides[0].Controls.AddWindowsMediaPlayer(ScanDecks.Box, new Uri("https://example.com/film.wmv"));

        _ = deck.Sanitize(SanitizeCategory.EmbeddedObjects);
        using Presentation loaded = deck.SaveAndLoad();

        Assert.IsEmpty(deck.Rules(SecurityCheck.ActiveXControls));
        Assert.IsEmpty(loaded.Rules(SecurityCheck.ActiveXControls));
    }

    [TestMethod]
    public void TheWorkbookOfAChart_Stays_AndTheResultSaysSo()
    {
        using Presentation deck = SanitizeAssert.Seeded();

        SanitizeResult result = deck.Sanitize(SanitizeCategory.EmbeddedObjects);

        StringAssert.Contains(result.NotRemoved.Single().Reason, "workbook", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ExternalLinks_Go_AndTheTextStays()
    {
        using Presentation source = ScanDecks.WithLink("Click", "https://example.com/");
        source.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "Next").ClickAction = Hyperlink.NextSlide;
        source.Slides[0].Shapes.Shapes.Add(new OleObjectFrame(new LinkedOle(new Uri("file:///c:/data/a.xlsx"), false)) { ProgId = "Excel.Sheet.12" });
        byte[] file = ObjectDecks.WithShapes(ObjectDecks.Save(source), LinkedPicture, ObjectDecks.Relationship("rIdPic", ObjectDecks.ImageType, "http://example.com/a.png", isExternal: true));
        using Presentation deck = ObjectDecks.Load(file);

        SanitizeResult result = deck.Sanitize(SanitizeCategory.ExternalLinks);
        using Presentation loaded = deck.SaveAndLoad();

        Assert.IsEmpty(loaded.GetExternalResources());
        Assert.IsEmpty(loaded.Rules(SecurityCheck.ExternalLinks));
        Assert.AreEqual(HyperlinkActionType.NextSlide, loaded.Hyperlinks.Single().Value.ActionType);
        Assert.AreEqual("Click", ((AutoShape)loaded.Slides[0].Shapes.Shapes.First(static shape => shape is AutoShape { TextBody: not null } box && box.TextBody.GetPlainText() == "Click")).TextBody!.GetPlainText());
        Assert.IsNotEmpty(result.Removals);
    }

    [TestMethod]
    public void ALinkedPicture_IsEmbeddedWithAResolver()
    {
        using Presentation source = ScanDecks.Create();
        byte[] file = ObjectDecks.WithShapes(ObjectDecks.Save(source), LinkedPicture, ObjectDecks.Relationship("rIdPic", ObjectDecks.ImageType, "http://example.com/a.png", isExternal: true));
        using Presentation deck = ObjectDecks.Load(file);
        IResourceResolver resolver = ResourceResolvers.InMemory(new Dictionary<Uri, ResourceContent> { [new Uri("http://example.com/a.png")] = ResourceContent.FromBytes(ObjectDecks.Png, "image/png") });

        _ = deck.Sanitize(new SanitizeOptions { Categories = [SanitizeCategory.ExternalLinks], LinkResolver = resolver });

        PictureFrame picture = deck.Slides[0].Shapes.Shapes.OfType<PictureFrame>().Single();
        Assert.IsNotNull(picture.Image);
        Assert.IsNull(picture.Fill.Blip.Link);
    }

    [TestMethod]
    public void UnsafeLinks_Go_AndTheOthersStay()
    {
        using Presentation deck = ScanDecks.WithLink("Click", "javascript:alert(1)");
        AutoShape box = deck.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "example");
        Paragraph paragraph = box.TextBody!.Paragraphs[0];
        var evil = Hyperlink.ToUrl("https://evil.test/");
        ((Run)paragraph.Items[0]).Properties.ClickHyperlink = evil;
        paragraph.AppendRun(".com").Properties.ClickHyperlink = evil;
        deck.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "Good").ClickAction = Hyperlink.ToUrl("https://example.com/");

        _ = deck.Sanitize(SanitizeCategory.UnsafeLinks);

        Assert.AreEqual("https://example.com/", deck.Hyperlinks.Single().Value.Url);
        Assert.IsEmpty(deck.Rules(SecurityCheck.Hyperlinks));
    }

    [TestMethod]
    public void Macros_Go_AndTheMainPartIsThatOfAPlainPresentation()
    {
        using Presentation deck = SanitizeAssert.Seeded();
        deck.Slides[0].Shapes.Shapes[0].ClickAction = Hyperlink.RunMacro("Go");

        _ = deck.Sanitize(SanitizeCategory.Macros);
        byte[] file = deck.Bytes(DocumentFormat.Pptx);

        Assert.IsNull(deck.VbaProject);
        Assert.IsFalse(deck.Hyperlinks.Any(static use => use.Value.ActionType == HyperlinkActionType.Macro));
        Assert.IsFalse(ObjectDecks.PartNames(file).Any(static name => name.Contains("vba", StringComparison.OrdinalIgnoreCase)));
        string types = System.Text.Encoding.UTF8.GetString(ObjectDecks.Part(file, "[Content_Types].xml"));
        StringAssert.Contains(types, "presentationml.presentation.main+xml", StringComparison.Ordinal);
        Assert.DoesNotContain("macroEnabled", types);
    }

    [TestMethod]
    public void RecordingsFontsAndUnusedPages_Go()
    {
        using Presentation deck = SanitizeAssert.Seeded();
        int layouts = deck.Masters[0].Layouts.Count;

        SanitizeResult result = deck.Sanitize(SanitizeCategory.RecordingsAndTimings, SanitizeCategory.EmbeddedFonts, SanitizeCategory.UnusedMasters, SanitizeCategory.UnusedLayouts, SanitizeCategory.UnusedMedia);
        using Presentation loaded = deck.SaveAndLoad();

        Assert.IsEmpty(result.NotRemoved);
        Assert.IsNull(loaded.Slides[0].Transition?.AdvanceAfter);
        Assert.IsEmpty(loaded.Fonts.EmbeddedFonts);
        Assert.HasCount(1, loaded.Masters);
        Assert.IsLessThan(layouts, loaded.Masters[0].Layouts.Count);
        Assert.IsFalse(ObjectDecks.PartNames(deck.Bytes()).Any(static name => name.Contains("fonts/", StringComparison.Ordinal) || name.Contains("image900", StringComparison.Ordinal)));
    }

    private const string LinkedPicture =
        "<p:pic><p:nvPicPr><p:cNvPr id=\"9\" name=\"Linked\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:link=\"rIdPic\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
        + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100000\" cy=\"100000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";
}
