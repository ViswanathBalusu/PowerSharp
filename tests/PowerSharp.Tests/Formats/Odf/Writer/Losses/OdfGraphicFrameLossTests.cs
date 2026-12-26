// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Media;

namespace PowerSharp.Tests.Formats.Odf.Writer.Losses;

/// <summary>What the graphic frames of a slide lose in ODF (T23.18.03, FR-ODP-405 to FR-ODP-408, FR-ODP-414): a frame is written, or a loss says that it is not.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-414")]
public sealed class OdfGraphicFrameLossTests
{
    private static readonly Rect2D s_bounds = new(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(8), Length.FromCentimeters(5));
    private static readonly byte[] s_png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private static (ConversionReport Report, Presentation Loaded, byte[] File) Save(Action<Slide> change, DocumentFormat format = DocumentFormat.Odp, LayoutServices? layout = null)
    {
        using var presentation = Presentation.Create();
        change(presentation.Slides.Add(presentation.Masters[0].Layouts[^1]));
        var collector = new ConversionReportCollector();
        using var stream = new MemoryStream();
        presentation.Save(stream, format, new SaveOptions { Layout = layout ?? LayoutServices.None, Odp = new OdpSaveOptions { ReportCollector = collector } });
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
        (ConversionReport report, Presentation loaded, _) = Save(static slide => slide.Shapes.Shapes.AddChart(ChartType.Waterfall, s_bounds));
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
    [Requirement("FR-ODP-405")]
    public void SmartArt_WithALayoutService_BecomesItsShapes()
    {
        var service = new OneShapeLayout();
        (ConversionReport report, Presentation loaded, _) = Save(static slide => slide.Shapes.Shapes.AddSmartArt(s_bounds).Name = "Diagram", layout: new LayoutServices { SmartArt = service });
        using (loaded)
        {
            ConversionLoss loss = Loss(report, "PS2347");
            Assert.AreEqual(ConversionLossKind.Flattened, loss.Kind);
            Assert.AreEqual(LossSeverity.Major, loss.Severity);
            Assert.IsFalse(report.Losses.Any(static loss => loss.Feature == "smartArt.staleDrawing"));
            Assert.IsNotEmpty(Assert.IsInstanceOfType<GroupShape>(loaded.Slides[0].Shapes.FindByName("Diagram").Single()).Shapes);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-406")]
    public void Chart_WithAWorkbook_IsAChartAndReportsTheWorkbook()
    {
        (ConversionReport report, Presentation loaded, _) = Save(static slide => slide.Shapes.Shapes.AddChart(ChartType.Pie, s_bounds).Name = "Shares");
        using (loaded)
        {
            Assert.AreEqual(LossSeverity.Info, Loss(report, "PS2365").Severity);
            Assert.AreEqual(ChartType.Pie, Assert.IsInstanceOfType<ChartFrame>(loaded.Slides[0].Shapes.FindByName("Shares").Single()).Chart.Type);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-408")]
    public void Media_WithBookmarksTrimAndFade_IsReportedOnce()
    {
        (ConversionReport report, Presentation loaded, _) = Save(static slide =>
        {
            VideoFrame video = slide.Shapes.Shapes.AddVideo(OdfPackageRun.Mp4(), s_bounds);
            video.Name = "Clip";
            _ = video.AddBookmark("Start", TimeSpan.FromSeconds(1));
            video.Fade = new MediaFade(TimeSpan.FromSeconds(1), TimeSpan.Zero);
        });
        using (loaded)
        {
            Assert.AreEqual(ConversionLossKind.Dropped, Loss(report, "PS2350").Kind);
            Assert.IsInstanceOfType<VideoFrame>(loaded.Slides[0].Shapes.FindByName("Clip").Single());
        }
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
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Fodp)]
    public void Ink_WithADrawingService_BecomesThePicture(DocumentFormat format)
    {
        (ConversionReport report, Presentation loaded, _) = Save(static slide => AddInk(slide).Name = "Ink", format, new LayoutServices { InkSnapshot = new InkDrawer() });
        using (loaded)
        {
            ConversionLoss loss = Loss(report, "PS2359");
            Assert.AreEqual(ConversionLossKind.Rasterized, loss.Kind);
            Assert.AreEqual(LossSeverity.Major, loss.Severity);
            Assert.AreEqual("graphicFrame.Ink", loss.Feature);
            ShapeFrame frame = Assert.IsInstanceOfType<PictureFrame>(loaded.Slides[0].Shapes.FindByName("Ink").Single()).GetEffectiveFrame().Value;
            Assert.AreEqual(1.2, frame.X.ToCentimeters(), 0.01);
            Assert.AreEqual(2, frame.Y.ToCentimeters(), 0.01);
            Assert.AreEqual(9.6, frame.Width.ToCentimeters(), 0.01);
            Assert.AreEqual(7, frame.Height.ToCentimeters(), 0.01);
        }
    }

    [TestMethod]
    public void Ink_WithoutADrawingService_IsReportedAsLostData()
    {
        (ConversionReport report, Presentation loaded, _) = Save(static slide => AddInk(slide).Name = "Ink");
        using (loaded)
        {
            ConversionLoss loss = Loss(report, "PS2359");
            Assert.AreEqual(ConversionLossKind.Dropped, loss.Kind);
            Assert.AreEqual(LossSeverity.DataLoss, loss.Severity);
            Assert.IsEmpty(loaded.Slides[0].Shapes.FindByName("Ink"));
            Assert.IsEmpty(loaded.Slides[0].Shapes.Shapes.OfType<PictureFrame>());
        }
    }

    private static PowerSharp.Objects.InkShape AddInk(Slide slide)
    {
        var brush = new PowerSharp.Objects.InkBrush(null, ColorSpec.FromHex("#FF0000"), new Length(18_000), new Length(18_000), default, default, false, false, false, true, default, null);
        PowerSharp.Objects.InkPoint[] points = [new(s_bounds.X, s_bounds.Y, null, null), new(s_bounds.Right, s_bounds.Bottom, null, null)];
        return slide.Shapes.Shapes.AddInk([new PowerSharp.Objects.InkTrace(null, brush, points, null, null)], s_bounds);
    }

    [TestMethod]
    public void Frames_WithTheFailPolicy_WriteNothing()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]).Shapes.Shapes.AddChart(ChartType.Waterfall, s_bounds);
        using var stream = new MemoryStream();

        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(stream, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { LossPolicy = ConversionLossPolicy.Fail } }));

        Assert.AreEqual(0, stream.Length);
    }

    /// <summary>Gives a picture that reaches beyond the frame by a tenth of its width and a fifth of its height on each side.</summary>
    private sealed class InkDrawer : IInkSnapshotService
    {
        public InkSnapshot? RenderPicture(PowerSharp.Objects.InkShape ink, int dotsPerInch, CancellationToken cancellationToken)
        {
            return new InkSnapshot(s_png, new RelativeRect(Ratio.FromPercent(-10), Ratio.FromPercent(-20), Ratio.FromPercent(-10), Ratio.FromPercent(-20)));
        }
    }

    /// <summary>Lays every diagram out as one shape.</summary>
    private sealed class OneShapeLayout : ISmartArtLayoutService
    {
        public SmartArtLayoutResult Layout(SmartArtFrame frame, SmartArtLayoutRequest request, CancellationToken ct)
        {
            var properties = new SmartArtShapeProperties
            {
                Transform = new DeclaredTransform(new Point2D(Length.Zero, Length.Zero), new Size2D(Length.FromCentimeters(4), Length.FromCentimeters(2)), null, null, null),
                Geometry = PresetGeometry.Create(PresetShape.Rectangle),
            };
            properties.Format.Fill = new SolidFill(ColorSpec.FromSrgb(0x33, 0x66, 0x99));
            return new SmartArtLayoutResult(new SmartArtDrawing([new SmartArtDrawingShape("p1", "text", properties)]), [], []);
        }
    }
}
