// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Odf;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>Tests of <see cref="PowerSharpPartsWriter"/> and <see cref="PowerSharpPartsReader"/> through a save and a load (T23.19.02, FR-ODP-412).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-412")]
public sealed class PowerSharpPartsTests
{
    private static Presentation Deck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromCentimeters(1), Length.FromCentimeters(1), Length.FromCentimeters(2), Length.FromCentimeters(2)));
        box.Name = "Box";
        CustomXmlPart first = presentation.CustomXmlParts.Add("<a xmlns=\"urn:a\">1</a>");
        first.SetSchemaReferences(["urn:a"]);
        _ = presentation.CustomXmlParts.Add("<b>2</b>");
        presentation.CustomData.Tags.Add("DECK", "d");
        slide.CustomData.Tags.Add("SLIDE", "s <&>");
        slide.CustomData.AddPart(first);
        box.CustomData.Tags.Add("BOX", "b");
        return presentation;
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format, OdfExtensions extensions, out ConversionReport report)
    {
        var collector = new ConversionReportCollector();
        using var stream = new MemoryStream();
        presentation.Save(stream, format, new SaveOptions { Odp = new OdpSaveOptions { Extensions = extensions, ReportCollector = collector } });
        report = collector.Report!;
        return stream.ToArray();
    }

    [TestMethod]
    public void CustomXmlAndTags_WithMarkers_ComeBack()
    {
        using Presentation presentation = Deck();
        byte[] bytes = Save(presentation, DocumentFormat.Odp, OdfExtensions.PowerSharpRoundTrip, out ConversionReport report);
        Assert.IsEmpty(OdfPackageValidator.Validate(bytes));

        using var loaded = Presentation.Load(new MemoryStream(bytes));

        Assert.IsFalse(report.Losses.Any(static loss => loss.Code is "PS2356" or "PS2357"), report.ToJson());
        Assert.HasCount(2, loaded.CustomXmlParts);
        Assert.AreEqual(presentation.CustomXmlParts[0].ItemId, loaded.CustomXmlParts[0].ItemId);
        Assert.Contains("urn:a", loaded.CustomXmlParts[0].GetXml());
        Assert.AreEqual("urn:a", loaded.CustomXmlParts[0].SchemaReferences.Single());
        Assert.AreEqual("d", loaded.CustomData.Tags["DECK"]);
        Assert.AreEqual("s <&>", loaded.Slides[0].CustomData.Tags["SLIDE"]);
        Assert.AreSame(loaded.CustomXmlParts[0], loaded.Slides[0].CustomData.Parts.Single());
        Assert.AreEqual("b", loaded.Slides[0].Shapes.Shapes.Single(static shape => shape.Name == "Box").CustomData.Tags["BOX"]);
        Assert.IsEmpty(loaded.OdfSource!.Files);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Odp, OdfExtensions.None)]
    [DataRow(DocumentFormat.Fodp, OdfExtensions.PowerSharpRoundTrip)]
    public void CustomXmlAndTags_WithoutAPlace_AreReported(DocumentFormat format, OdfExtensions extensions)
    {
        using Presentation presentation = Deck();

        _ = Save(presentation, format, extensions, out ConversionReport report);

        Assert.AreEqual(2, report.Losses.Where(static loss => loss.Code == "PS2356").Sum(static loss => loss.Occurrences));
        Assert.AreEqual(3, report.Losses.Where(static loss => loss.Code == "PS2357").Sum(static loss => loss.Occurrences));
    }
}
