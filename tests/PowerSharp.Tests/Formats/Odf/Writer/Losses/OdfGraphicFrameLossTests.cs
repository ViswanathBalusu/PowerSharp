// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer.Losses;

/// <summary>What the graphic frames of a slide lose in ODF (T23.18.03, FR-ODP-405 to FR-ODP-408, FR-ODP-414): a frame is written, or a loss says that it is not.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-414")]
public sealed class OdfGraphicFrameLossTests
{
    private static readonly Rect2D s_bounds = new(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(8), Length.FromCentimeters(5));
    private static readonly byte[] s_png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private static (ConversionReport Report, Presentation Loaded, byte[] File) Save(Action<Slide> change, DocumentFormat format = DocumentFormat.Odp)
    {
        using var presentation = Presentation.Create();
        change(presentation.Slides.Add(presentation.Masters[0].Layouts[^1]));
        var collector = new ConversionReportCollector();
        using var stream = new MemoryStream();
        presentation.Save(stream, format, new SaveOptions { Odp = new OdpSaveOptions { ReportCollector = collector } });
        byte[] file = stream.ToArray();
        return (collector.Report!, Presentation.Load(new MemoryStream(file)), file);
    }

    private static ConversionLoss Loss(ConversionReport report, string code)
    {
        return report.Losses.FirstOrDefault(loss => loss.Code == code) ?? throw new AssertFailedException(code + " is not in " + report.ToJson());
    }

    private static PictureFill Picture(Slide slide)
    {
        return new PictureFill(new Blip(new ImageReference(slide.Presentation!.Images.Add(s_png).Id)));
    }

    private static void AddFormula(Slide slide, string before)
    {
        AutoShape box = slide.Shapes.Shapes.AddTextBox(s_bounds, before.Length > 0 ? before : null);
        box.Name = "Formula";
        TextBody body = box.TextBody!;
        var item = MathItem.FromContent(MathConverter.ParseLatex("\\frac{a}{2}", display: false));
        if (before.Length > 0)
        {
            body.Paragraphs[0].InsertItem(1, item);
            return;
        }

        _ = body.InsertMathParagraph(0, item);
        while (body.Paragraphs.Count > 1)
        {
            body.RemoveParagraphAt(1);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-406")]
    public void Chart_WithoutAPicture_IsReportedAsLostData()
    {
        (ConversionReport report, Presentation loaded, _) = Save(static slide => slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, s_bounds));
        loaded.Dispose();

        ConversionLoss loss = Loss(report, "PS2348");
        Assert.AreEqual(ConversionLossKind.Dropped, loss.Kind);
        Assert.AreEqual(LossSeverity.DataLoss, loss.Severity);
        Assert.IsNotNull(loss.Target);
    }

    [TestMethod]
    [Requirement("FR-ODP-405")]
    public void SmartArt_WithoutADrawing_IsReportedAsLostData()
    {
        (ConversionReport report, Presentation loaded, _) = Save(static slide => slide.Shapes.Shapes.AddSmartArt(s_bounds));
        loaded.Dispose();

        Assert.AreEqual(LossSeverity.DataLoss, Loss(report, "PS2347").Severity);
    }

    [TestMethod]
    public void OtherFrame_WithAPicture_BecomesThePicture()
    {
        (ConversionReport report, Presentation loaded, _) = Save(static slide => slide.Shapes.Shapes.AddOleObject(new Uri("file:///book.xlsx"), "Excel.Sheet.12", s_bounds, preview: Picture(slide)).Name = "Linked");
        using (loaded)
        {
            ConversionLoss loss = Loss(report, "PS2359");
            Assert.AreEqual(ConversionLossKind.Rasterized, loss.Kind);
            Assert.AreEqual("object.link", loss.Feature);
            Assert.IsInstanceOfType<PictureFrame>(loaded.Slides[0].Shapes.FindByName("Linked").Single());
        }
    }

    [TestMethod]
    public void OtherFrame_WithoutAPicture_IsReportedAsLostData()
    {
        (ConversionReport report, Presentation loaded, _) = Save(static slide => slide.Shapes.Shapes.AddOleObject(new Uri("file:///book.xlsx"), "Excel.Sheet.12", s_bounds).Preview = null);
        loaded.Dispose();

        Assert.AreEqual(LossSeverity.DataLoss, Loss(report, "PS2359").Severity);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Fodp)]
    [Requirement("FR-ODP-407")]
    public void Formula_AloneInATextBox_IsAFormulaObjectAndComesBack(DocumentFormat format)
    {
        (ConversionReport report, Presentation loaded, _) = Save(static slide => AddFormula(slide, string.Empty), format);
        using (loaded)
        {
            Assert.AreEqual(LossSeverity.Minor, Loss(report, "PS2349").Severity);
            var shape = (AutoShape)loaded.Slides[0].Shapes.FindByName("Formula").Single();
            var item = (MathItem)shape.TextBody!.Paragraphs.Single().Items.Single();
            Assert.Contains("\\frac{a}{2}", MathConverter.ToLatex(item.Content));
            Assert.AreEqual(8, shape.GetEffectiveFrame().Value.Width.ToCentimeters(), 0.01);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-407")]
    public void Formula_InAText_KeepsItsLatexAndIsReported()
    {
        (ConversionReport report, Presentation loaded, _) = Save(static slide => AddFormula(slide, "Half: "));
        using (loaded)
        {
            Assert.AreEqual(LossSeverity.Major, Loss(report, "PS2349").Severity);
            Assert.AreEqual("Half: $\\frac{a}{2}$", ((AutoShape)loaded.Slides[0].Shapes.FindByName("Formula").Single()).TextBody!.GetPlainText());
        }
    }

    [TestMethod]
    public void Frames_WithTheFailPolicy_WriteNothing()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]).Shapes.Shapes.AddChart(ChartType.Pie, s_bounds);
        using var stream = new MemoryStream();

        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(stream, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { LossPolicy = ConversionLossPolicy.Fail } }));

        Assert.AreEqual(0, stream.Length);
    }
}
