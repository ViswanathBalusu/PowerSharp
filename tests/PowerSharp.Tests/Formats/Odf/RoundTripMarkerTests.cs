// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Odf;
using PowerSharp.Tests.Agent.Builder;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests of what the round-trip markers bring back that ODF has no place for (T23.19.03, FR-ODP-089): the placeholders of a master, the kind and index of a placeholder, the order of the
/// shapes on masters and layouts, the type of a layout, and the date, footer and slide number of a slide as the shapes that they were.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-089")]
[Requirement("TR-ODP-005")]
public sealed class RoundTripMarkerTests
{
    private static readonly Rect2D s_box = new(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(8), Length.FromCentimeters(4));

    private static byte[] Save(Presentation presentation, OdfExtensions extensions = OdfExtensions.PowerSharpRoundTrip)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { Extensions = extensions } });
        OdfSchemaValidation.AssertValidWhenCached(stream.ToArray(), extensions == OdfExtensions.None);
        return stream.ToArray();
    }

    private static Presentation Load(byte[] file)
    {
        return Presentation.Load(new MemoryStream(file));
    }

    private static string[] Describe(SlideBase page)
    {
        return [.. page.Shapes.Shapes.Select(static shape => shape.Name + "|" + shape.Placeholder?.Type + "|" + shape.Placeholder?.Index + "|" + shape.Placeholder?.Size)];
    }

    private static string Entry(byte[] file, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(file));
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    [TestMethod]
    [DataRow("ctrTitle", null)]
    [DataRow("obj", 13u)]
    [DataRow("sldNum", 4294967295u)]
    [DataRow("cameo", 2u)]
    public void Marker_FormatsAndParses(string token, uint? index)
    {
        foreach (bool prompt in (bool[])[false, true])
        {
            var placeholder = Placeholder.FromTypeToken(token, index, PlaceholderOrientation.Vertical, PlaceholderSize.Quarter, prompt);
            Assert.AreEqual(placeholder, PlaceholderMarker.Parse(PlaceholderMarker.Format(placeholder)));
        }
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("obj")]
    [DataRow("obj -1 horz full")]
    [DataRow("obj 1 sideways full")]
    [DataRow("obj 1 horz tiny")]
    [DataRow("obj 1 horz full other")]
    [DataRow(" 1 horz full")]
    [DataRow("obj 99999999999 horz full")]
    public void Marker_InvalidValueIsNone(string? value)
    {
        Assert.IsNull(PlaceholderMarker.Parse(value));
    }

    [TestMethod]
    public void MastersAndLayouts_ComeBackWithTheirPlaceholdersInOrder()
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        SlideLayout layout = master.Layouts.First(static item => item.LayoutType == SlideLayoutType.TwoObjects);
        master.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, s_box).Name = "Band";
        layout.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, s_box).Name = "Dot";
        _ = presentation.Slides.Add(layout);

        using Presentation loaded = Load(Save(presentation));

        Assert.AreSequenceEqual(Describe(master), Describe(loaded.Masters[0]));
        SlideLayout read = loaded.Masters[0].Layouts.Single();
        Assert.AreEqual((layout.Name, layout.LayoutType), (read.Name, read.LayoutType));
        Assert.AreSequenceEqual(Describe(layout), Describe(read));
        Assert.AreSequenceEqual(Describe(presentation.Slides[0]), Describe(loaded.Slides[0]));
    }

    [TestMethod]
    public void HeaderFooterItems_ComeBackAsTheShapesThatTheyWere()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.HeaderFooter.FooterText = "Own footer";
        slide.HeaderFooter.SetSlideNumberVisible(true);
        slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, s_box).Name = "Last";
        Shape footer = slide.Shapes.Shapes.Single(static shape => shape.Placeholder?.Type == PlaceholderType.Footer);
        footer.Name = "My footer";
        footer.DeclaredTransform = new DeclaredTransform(s_box.Location, s_box.Size, null, null, null);

        byte[] file = Save(presentation);
        using Presentation loaded = Load(file);

        Assert.AreSequenceEqual(Describe(slide), Describe(loaded.Slides[0]));
        Shape read = loaded.Slides[0].Shapes.FindByName("My footer").Single();
        Assert.AreEqual(3.0, read.GetEffectiveFrame().Value.Y.ToCentimeters(), 0.01);
        Assert.AreEqual("Own footer", loaded.Slides[0].HeaderFooter.FooterText);
        Assert.Contains("footer-decl", Entry(file, "content.xml"), "another program reads the declaration");
    }

    [TestMethod]
    public void TextOfTheFooterOfAMaster_ComesBackInPlaceOfTheField()
    {
        using var presentation = Presentation.Create();
        SlideLayout layout = presentation.Masters[0].Layouts[0];
        var footer = (AutoShape)layout.Shapes.Shapes.First(static shape => shape.Placeholder?.Type == PlaceholderType.Footer);
        _ = footer.TextBody!.Paragraphs[0].AppendRun("Company");
        _ = presentation.Slides.Add(layout);

        byte[] marked = Save(presentation);
        using Presentation loaded = Load(marked);
        using Presentation plain = Load(Save(presentation, OdfExtensions.None));

        Assert.AreEqual("Company", TextOf(loaded));
        Assert.AreEqual(string.Empty, TextOf(plain));
        Assert.Contains("<presentation:footer ", Entry(marked, "styles.xml"), "another program shows the footer of the slide");

        static string TextOf(Presentation deck)
        {
            return AgentText.GetText(((AutoShape)deck.Masters[0].Layouts[0].Shapes.Shapes.First(static shape => shape.Placeholder?.Type == PlaceholderType.Footer)).TextBody!);
        }
    }

    [TestMethod]
    public void WithoutMarkers_NothingOfThemIsWritten()
    {
        using var presentation = Presentation.Create();
        presentation.Slides.Add(presentation.Masters[0].Layouts[0]).HeaderFooter.FooterText = "Footer";

        byte[] file = Save(presentation, OdfExtensions.None);

        Assert.DoesNotContain("urn:powersharp", Entry(file, "content.xml"));
        Assert.DoesNotContain("urn:powersharp", Entry(file, "styles.xml"));
        using Presentation loaded = Load(file);
        Assert.AreEqual("Footer", loaded.Slides[0].HeaderFooter.FooterText);
    }

    // A picture may be gray and then black and white: both are draw:color-mode, which an element has once.
    [TestMethod]
    [Requirement("FR-ODP-380")]
    public void Picture_WithTwoEffectsForOneProperty_IsSaved()
    {
        using var presentation = Presentation.Create();
        PictureFrame picture = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddPicture(new ImageReference(presentation.Images.Add(TestPng.Create(4, 2)).Id), s_box);
        picture.Fill = picture.Fill with { Blip = picture.Fill.Blip.WithEffects([new GrayscaleEffect(), new BiLevelEffect(Ratio.FromPercent(50))]) };

        byte[] file = Save(presentation);

        Assert.Contains("draw:color-mode=\"mono\"", Entry(file, "content.xml"));
    }

    [TestMethod]
    [Requirement("FR-ODP-382")]
    public void Table_HiddenTextOfAMergedCellIsKept()
    {
        using var presentation = Presentation.Create();
        Table table = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTable(2, 2, s_box);
        table[0, 0].EnsureTextBody().SetText("shown");
        table.MergeCells(new TableRange(0, 0, 1, 2));
        table[0, 1].EnsureTextBody().SetText("hidden");

        using Presentation loaded = Load(Save(presentation));

        Table read = loaded.Slides[0].Shapes.Descendants().OfType<Table>().Single();
        Assert.AreEqual(("shown", "hidden", 2), (read[0, 0].TextBody!.GetPlainText(), read[0, 1].TextBody!.GetPlainText(), read[0, 0].ColumnSpan));
    }
}
