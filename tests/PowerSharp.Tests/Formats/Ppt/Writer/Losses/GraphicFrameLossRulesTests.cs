// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Writer.Losses;

/// <summary>SmartArt, charts, math, ink, zooms and 3D models in a binary file (T22.22.05): what stands for them, and the loss of each.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-358")]
public sealed class GraphicFrameLossRulesTests
{
    private static readonly Rect2D s_bounds = new(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(8), Length.FromCentimeters(5));
    private static readonly byte[] s_png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private static readonly LayoutServices s_services = new() { ChartSnapshot = new Renderer(s_png), MathSnapshot = new Renderer(s_png), SmartArt = new Layouter(1) };
    private static readonly LayoutServices s_failing = new() { ChartSnapshot = new Renderer([]), MathSnapshot = new Renderer([]), SmartArt = new Layouter(0) };

    // ---- Charts ----

    [TestMethod]
    [Requirement("FR-PPT-359")]
    public void Chart_WithTheService_IsItsPicture()
    {
        Result result = Save(static slide => slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, s_bounds).Name = "Sales", s_services);

        result.Expect("PS2245", ConversionLossKind.Rasterized, LossSeverity.Major, "chart");
        PictureFrame picture = result.Find<PictureFrame>("Sales");
        CollectionAssert.AreEqual(s_png, result.Loaded.Images.FindForUse(picture.Fill.Blip.Image!.Value)!.ReadAllBytes().ToArray());
        AssertPlace(picture);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-PPT-359")]
    public void Chart_WithoutAPicture_IsLostData(bool hasService)
    {
        Result result = Save(static slide => slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, s_bounds).Name = "Sales", hasService ? s_failing : null);

        result.Expect("PS2245", ConversionLossKind.Dropped, LossSeverity.DataLoss, "chart");
        Assert.IsEmpty(result.Slide.Shapes.Shapes);
    }

    [TestMethod]
    [Requirement("FR-PPT-359")]
    public void Chart_InAGroup_KeepsTheOtherShapes()
    {
        Result result = Save(
            static slide =>
            {
                ShapeCollection shapes = slide.Shapes.Shapes;
                Shape chart = shapes.AddChart(ChartType.Pie, s_bounds);
                AutoShape box = shapes.AddTextBox(s_bounds, "Next to it");
                box.Name = "Box";
                slide.Shapes.Group([chart, box]).Name = "Both";
            },
            null);

        result.Expect("PS2245", ConversionLossKind.Dropped, LossSeverity.DataLoss, "chart");
        Assert.AreEqual("Box", result.Find<GroupShape>("Both").Shapes.Single().Name);
    }

    // ---- Math ----

    [TestMethod]
    [Requirement("FR-PPT-360")]
    public void Math_WithTheService_IsItsPicture_AndComesBack()
    {
        Result result = Save(static slide => AddFormula(slide), s_services);

        result.Expect("PS2260", ConversionLossKind.Rasterized, LossSeverity.Major, "math");
        AutoShape restored = result.Find<AutoShape>("Formula");
        Assert.HasCount(1, restored.TextBody!.Paragraphs[0].Items.OfType<MathItem>());
        AssertPlace(restored);

        Result plain = Save(static slide => AddFormula(slide), s_services, new PptSaveOptions { WriteRoundTripRecords = false });
        AssertPlace(plain.Find<PictureFrame>("Formula"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-PPT-360")]
    public void Math_WithoutAPicture_IsLinearText(bool hasService)
    {
        Result result = Save(static slide => AddFormula(slide), hasService ? s_failing : null, new PptSaveOptions { WriteRoundTripRecords = false });

        result.Expect("PS2260", ConversionLossKind.Approximated, LossSeverity.Major, "math");
        Assert.AreEqual("Half: a/2", result.Find<AutoShape>("Formula").TextBody!.GetPlainText());
    }

    [TestMethod]
    [Requirement("FR-PPT-360")]
    public void Math_InATable_IsLinearText()
    {
        Result result = Save(
            static slide =>
            {
                Table table = slide.Shapes.Shapes.AddTable(1, 1, s_bounds);
                table.Name = "Grid";
                table[0, 0].EnsureTextBody().Paragraphs[0].InsertItem(0, Formula());
            },
            s_services,
            new PptSaveOptions { WriteRoundTripRecords = false });

        result.Expect("PS2260", ConversionLossKind.Approximated, LossSeverity.Major, "math");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Table_WithTextInACoveredCell_LosesItOnlyWithoutTheDrawingMLOfTheTable(bool writesRoundTripRecords)
    {
        Result result = Save(
            static slide =>
            {
                Table table = slide.Shapes.Shapes.AddTable(1, 2, s_bounds);
                _ = table.MergeCells(new TableRange(0, 0, 1, 2));
                table[0, 1].EnsureTextBody().Paragraphs[0].InsertItem(0, new Run("covered"));
            },
            s_services,
            new PptSaveOptions { WriteRoundTripRecords = writesRoundTripRecords });

        if (writesRoundTripRecords)
        {
            Assert.AreEqual("covered", result.Slide.Shapes.Shapes.OfType<Table>().Single()[0, 1].TextBody?.GetPlainText());
        }
        else
        {
            result.Expect("PS2249", ConversionLossKind.Dropped, LossSeverity.Info, "table.coveredText");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Table_FromRightToLeft_KeepsItsDirectionOrIsReported(bool writesRoundTripRecords)
    {
        Result result = Save(
            static slide =>
            {
                Table table = slide.Shapes.Shapes.AddTable(1, 2, s_bounds);
                table.Options = table.Options with { RightToLeft = true };
                table[0, 0].EnsureTextBody().Paragraphs[0].InsertItem(0, new Run("first"));
                table[0, 1].EnsureTextBody().Paragraphs[0].InsertItem(0, new Run("second"));
            },
            s_services,
            new PptSaveOptions { WriteRoundTripRecords = writesRoundTripRecords });

        Table again = result.Slide.Shapes.Shapes.OfType<Table>().Single();
        Assert.AreEqual(writesRoundTripRecords, again.Options.RightToLeft);
        Assert.AreEqual(writesRoundTripRecords ? "first" : "second", again[0, 0].TextBody?.GetPlainText());
        if (!writesRoundTripRecords)
        {
            result.Expect("PS2249", ConversionLossKind.Flattened, LossSeverity.Info, "table.rightToLeft");
        }

        Assert.AreEqual(!writesRoundTripRecords, result.Report.Losses.Any(static loss => loss.Feature == "table.rightToLeft"));
    }

    // ---- SmartArt ----

    [TestMethod]
    public void SmartArt_WithACurrentDrawing_IsAGroupOfIt()
    {
        Result result = Save(static slide => AddDiagram(slide, hasDrawing: true, isStale: false), null);

        result.Expect("PS2244", ConversionLossKind.Flattened, LossSeverity.Major, "smartArt");
        GroupShape group = result.Find<GroupShape>("Steps");
        Assert.HasCount(2, group.Shapes);
        AssertPlace(group);
        Assert.AreEqual(4, ((AutoShape)group.Shapes[1]).GetEffectiveFrame().Value.Width.ToCentimeters(), 0.01);
    }

    [TestMethod]
    public void SmartArt_WithoutADrawing_IsLaidOut()
    {
        Result result = Save(static slide => AddDiagram(slide, hasDrawing: false, isStale: false), s_services);

        result.Expect("PS2244", ConversionLossKind.Flattened, LossSeverity.Major, "smartArt");
        Assert.HasCount(1, result.Find<GroupShape>("Steps").Shapes);
    }

    [TestMethod]
    public void SmartArt_WithAnOldDrawing_IsLaidOutOrReported()
    {
        Result renewed = Save(static slide => AddDiagram(slide, hasDrawing: true, isStale: true), s_services);
        Assert.HasCount(1, renewed.Find<GroupShape>("Steps").Shapes, "The service gives one shape, the old drawing has two.");
        Assert.IsFalse(renewed.Report.Losses.Any(static loss => loss.Feature == "smartArt.staleDrawing"));

        Result old = Save(static slide => AddDiagram(slide, hasDrawing: true, isStale: true), null);
        old.Expect("PS2244", ConversionLossKind.Approximated, LossSeverity.Major, "smartArt.staleDrawing");
        Assert.HasCount(2, old.Find<GroupShape>("Steps").Shapes);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SmartArt_WithoutAnything_IsLostData(bool hasService)
    {
        Result result = Save(static slide => AddDiagram(slide, hasDrawing: false, isStale: false), hasService ? s_failing : null);

        result.Expect("PS2244", ConversionLossKind.Dropped, LossSeverity.DataLoss, "smartArt");
        Assert.IsEmpty(result.Slide.Shapes.Shapes);
    }

    // ---- Ink, zooms and 3D models ----

    [TestMethod]
    [Requirement("FR-PPT-366")]
    public void Zoom_IsItsPreview_OrLostData()
    {
        Result shown = Save(static slide => AddZoom(slide).Image = Picture(slide), null);
        shown.Expect("PS2262", ConversionLossKind.Rasterized, LossSeverity.Major, "zoom");
        AssertPlace(shown.Find<PictureFrame>("Zoom"));

        Result empty = Save(static slide => AddZoom(slide).Image = null, null);
        empty.Expect("PS2262", ConversionLossKind.Dropped, LossSeverity.DataLoss, "zoom");
    }

    // A service draws the strokes only when they are no longer those of the picture.
    [TestMethod]
    [DataRow(DocumentFormat.Ppt, false)]
    [DataRow(DocumentFormat.Ppt, true)]
    [DataRow(DocumentFormat.Odp, false)]
    [DataRow(DocumentFormat.Odp, true)]
    [Requirement("FR-PPT-366")]
    [Requirement("FR-ODP-414")]
    public void Ink_OfAFileWithAPicture_IsThatPictureUntilItIsEdited(DocumentFormat format, bool isEdited)
    {
        using var source = Presentation.Create();
        _ = source.Slides.Add(Blank(source)).Shapes.Shapes.AddInk(Traces(), s_bounds);
        using var file = new MemoryStream();
        source.Save(file, DocumentFormat.Pptx);
        const string Picture = "<mc:Fallback><p:pic><p:nvPicPr><p:cNvPr id=\"9\" name=\"Ink\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rId90\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr/></p:pic></mc:Fallback>";
        byte[] edited = Pptx.Objects.ObjectDecks.Edit(
            file.ToArray(),
            static xml => System.Text.RegularExpressions.Regex.Replace(xml, "<mc:Fallback.*?(/>|</mc:Fallback>)", Picture, System.Text.RegularExpressions.RegexOptions.Singleline),
            Pptx.Objects.ObjectDecks.Relationship("rId90", Pptx.Objects.ObjectDecks.ImageType, "../media/ink.png"),
            ("ppt/media/ink.png", "image/png", s_png));
        using var presentation = Presentation.Load(new MemoryStream(edited, writable: false));
        var collector = new ConversionReportCollector();
        using var output = new MemoryStream();

        var service = new Renderer(s_png);
        if (isEdited)
        {
            _ = presentation.Slides[0].Shapes.Shapes.OfType<PowerSharp.Objects.InkShape>().Single().AddTrace(Traces()[0].Points, Traces()[0].Brush);
        }

        presentation.Save(output, format, new SaveOptions { Layout = new LayoutServices { InkSnapshot = service }, Ppt = new PptSaveOptions { ReportCollector = collector }, Odp = new PowerSharp.Formats.Odf.OdpSaveOptions { ReportCollector = collector } });
        output.Position = 0;

        var result = new Result(collector.Report!, Presentation.Load(output));
        Assert.AreEqual(isEdited ? 1 : 0, service.Count);
        result.Expect(format == DocumentFormat.Ppt ? "PS2261" : "PS2359", ConversionLossKind.Rasterized, LossSeverity.Major, format == DocumentFormat.Ppt ? "ink" : "graphicFrame.Ink");
        PictureFrame picture = result.Slide.Shapes.Shapes.OfType<PictureFrame>().Single();
        if (!isEdited)
        {
            AssertPlace(picture);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-366")]
    public void Ink_WithoutAPicture_IsLostData()
    {
        Result result = Save(
            static slide => slide.Shapes.Shapes.AddInk(Traces()),
            null);

        result.Expect("PS2261", ConversionLossKind.Dropped, LossSeverity.DataLoss, "ink");
        Assert.IsEmpty(result.Slide.Shapes.Shapes);
    }

    // The picture reaches beyond the frame, as the pen does.
    [TestMethod]
    [Requirement("FR-PPT-366")]
    public void Ink_WithoutAPicture_IsDrawnByTheService()
    {
        var service = new Renderer(s_png);

        Result result = Save(static slide => slide.Shapes.Shapes.AddInk(Traces(), s_bounds).Name = "Ink", new LayoutServices { InkSnapshot = service });

        result.Expect("PS2261", ConversionLossKind.Rasterized, LossSeverity.Major, "ink");
        Assert.AreEqual(1, service.Count);
        ShapeFrame frame = result.Find<PictureFrame>("Ink").GetEffectiveFrame().Value;
        Assert.AreEqual(1.2, frame.X.ToCentimeters(), 0.01);
        Assert.AreEqual(2, frame.Y.ToCentimeters(), 0.01);
        Assert.AreEqual(9.6, frame.Width.ToCentimeters(), 0.01);
        Assert.AreEqual(7, frame.Height.ToCentimeters(), 0.01);
    }

    [TestMethod]
    [Requirement("FR-PPT-366")]
    public void Ink_ThatTheServiceCannotDraw_IsLostData()
    {
        Result result = Save(static slide => slide.Shapes.Shapes.AddInk(Traces()), new LayoutServices { InkSnapshot = new Renderer([]) });

        result.Expect("PS2261", ConversionLossKind.Dropped, LossSeverity.DataLoss, "ink");
    }

    // The files have a picture of everything that older programs do not know.
    [TestMethod]
    [DataRow("powersharp-objects-resaved", "PS2262")]
    [DataRow("zoom-slide-section", "PS2262")]
    [DataRow("summary-zoom", "PS2262")]
    [DataRow("powerpoint-model3d", "PS2263")]
    [Requirement("FR-PPT-366")]
    public void DeckOfPowerPoint_HasThePictureOfTheFile(string deck, string code)
    {
        using Presentation presentation = PptCorpus.Load(deck);
        var forms = new FrameForms(presentation, null, ConversionLossPolicy.ApproximateAndReport, CancellationToken.None);
        FrameForm[] found = [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).Select(forms.Get).OfType<FrameForm>().Where(form => form.Losses[0].Code == code)];

        Assert.IsNotEmpty(found);
        foreach (FrameForm form in found)
        {
            Assert.IsTrue(form.HasForm, form.Losses[0].ToString());
            Assert.AreEqual(ConversionLossKind.Rasterized, form.Losses[0].Kind);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-360")]
    public void Math_OfAFileWithAFallbackPicture_IsThatPicture()
    {
        using var source = Presentation.Create();
        AddFormula(source.Slides.Add(Blank(source)));
        using var file = new MemoryStream();
        source.Save(file, DocumentFormat.Pptx, new SaveOptions { Layout = s_services });
        file.Position = 0;
        using var presentation = Presentation.Load(file);

        var forms = new FrameForms(presentation, null, ConversionLossPolicy.ApproximateAndReport, CancellationToken.None);
        FrameForm form = forms.Get(presentation.Slides[0].Shapes.Shapes.Single())!;

        Assert.AreEqual(FramePictureSource.Fallback, form.Picture!.Source);
        Assert.AreEqual(ConversionLossKind.Rasterized, form.Losses[0].Kind);
    }

    // ---- Policies ----

    [TestMethod]
    [Requirement("FR-PPT-351")]
    public void DropPolicy_LeavesOutWhatIsOnlyAPicture()
    {
        Result result = Save(
            static slide =>
            {
                slide.Shapes.Shapes.AddChart(ChartType.Pie, s_bounds).Name = "Chart";
                AddFormula(slide);
            },
            s_services,
            new PptSaveOptions { LossPolicy = ConversionLossPolicy.DropAndReport, WriteRoundTripRecords = false });

        result.Expect("PS2245", ConversionLossKind.Dropped, LossSeverity.Major, "chart");
        result.Expect("PS2260", ConversionLossKind.Dropped, LossSeverity.Major, "math");
        Assert.AreEqual("Half: ", ((AutoShape)result.Slide.Shapes.Shapes.Single()).TextBody!.GetPlainText());
    }

    [TestMethod]
    [Requirement("FR-PPT-351")]
    public void FailPolicy_WritesNothing()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(Blank(presentation)).Shapes.Shapes.AddChart(ChartType.Pie, s_bounds);
        using var stream = new MemoryStream();

        FeatureNotSupportedException error = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => presentation.Save(stream, DocumentFormat.Ppt, new SaveOptions { Layout = s_services, Ppt = new PptSaveOptions { LossPolicy = ConversionLossPolicy.Fail } }));

        Assert.AreEqual("PS2245", error.Code.ToString());
        Assert.AreEqual(0, stream.Length);
    }

    [TestMethod]
    [Requirement("IR-PPT-003")]
    public void Preview_WithTheServicesOfASave_GivesTheReportOfThatSave()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(Blank(presentation));
        _ = slide.Shapes.Shapes.AddChart(ChartType.Pie, s_bounds);
        _ = presentation.Slides.Add(Blank(presentation)).Shapes.Shapes.AddChart(ChartType.Pie, s_bounds);
        var collector = new ConversionReportCollector();
        var save = new SaveOptions { Layout = s_services, Ppt = new PptSaveOptions { ReportCollector = collector }, Slides = [slide] };

        ConversionReport preview = PptConversion.Preview(presentation, save, DocumentFormat.Ppt, CancellationToken.None);

        Assert.IsNull(collector.Report, "A preview does not call the collector of the save.");
        ConversionLoss chart = preview.Losses.Single(static loss => loss.Code == "PS2245");
        Assert.AreEqual(ConversionLossKind.Rasterized, chart.Kind);
        Assert.AreEqual(1, chart.Occurrences, "Only the slides of the save count.");
        presentation.Save(Stream.Null, DocumentFormat.Ppt, save);
        Assert.AreEqual(collector.Report!.ToJson(), preview.ToJson());
        Assert.AreEqual(ConversionLossKind.Dropped, PptConversion.Preview(presentation, DocumentFormat.Ppt).Losses.Single(static loss => loss.Code == "PS2245").Kind);

        // The operation uses the services of the batch.
        ApplyResult result = presentation.Apply([new PreviewConversionOperation { Format = "ppt" }], ApplyOptions.Default with { Layout = s_services });
        var report = ConversionReport.FromJson(result.Operations[0].Data!.Value.GetRawText());
        Assert.AreEqual(ConversionLossKind.Rasterized, report.Losses.Single(static loss => loss.Code == "PS2245").Kind);
    }

    [TestMethod]
    public void Save_ChangesNothing_AndDrawsOnce()
    {
        var renderer = new Renderer(s_png);
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(Blank(presentation));
        _ = slide.Shapes.Shapes.AddChart(ChartType.Pie, s_bounds);
        AddDiagram(slide, hasDrawing: true, isStale: false);
        long version = presentation.Version;
        int images = presentation.Images.Count;

        presentation.Save(Stream.Null, DocumentFormat.Ppt, new SaveOptions { Layout = new LayoutServices { ChartSnapshot = renderer } });

        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual(images, presentation.Images.Count);
        Assert.AreEqual(1, renderer.Count);
    }

    // ---- Decks ----

    private static InkTrace[] Traces()
    {
        var brush = new InkBrush(null, ColorSpec.FromHex("#FF0000"), new Length(18_000), new Length(18_000), default, default, false, false, false, true, default, null);
        return [new InkTrace(null, brush, [new InkPoint(s_bounds.X, s_bounds.Y, null, null), new InkPoint(s_bounds.Right, s_bounds.Bottom, null, null)], null, null)];
    }

    private static SlideLayout Blank(Presentation presentation)
    {
        return presentation.Masters[0].Layouts.First(static layout => layout.LayoutType == SlideLayoutType.Blank);
    }

    private static MathItem Formula()
    {
        return MathItem.FromContent(MathConverter.ParseLatex("\\frac{a}{2}", display: false));
    }

    private static void AddFormula(Slide slide)
    {
        AutoShape box = slide.Shapes.Shapes.AddTextBox(s_bounds, "Half: ");
        box.Name = "Formula";
        box.TextBody!.Paragraphs[0].InsertItem(1, Formula());
    }

    private static PictureFill Picture(Slide slide)
    {
        return new PictureFill(new Blip(new ImageReference(slide.Presentation!.Images.Add(s_png).Id)));
    }

    private static SlideZoomFrame AddZoom(Slide slide)
    {
        SlideZoomFrame zoom = slide.Shapes.Shapes.AddSlideZoom(slide.Presentation!.Slides.Add(slide.Layout!), s_bounds);
        zoom.Name = "Zoom";
        return zoom;
    }

    private static void AddDiagram(Slide slide, bool hasDrawing, bool isStale)
    {
        SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(s_bounds);
        frame.Name = "Steps";
        if (hasDrawing)
        {
            frame.Diagram.Load(Drawing(2));
        }

        if (isStale)
        {
            _ = frame.Diagram.Document.AddChild("One more");
            Assert.AreEqual(SmartArtDrawingState.Stale, frame.Diagram.DrawingState);
        }
    }

    private static SmartArtDrawing Drawing(int count)
    {
        return new SmartArtDrawing([.. Enumerable.Range(0, count).Select(static index => new SmartArtDrawingShape(
            index.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "Part",
            new SmartArtShapeProperties
            {
                Transform = new DeclaredTransform(new Point2D(Length.FromCentimeters(4 * index), Length.Zero), new Size2D(Length.FromCentimeters(4), Length.FromCentimeters(5)), null, null, null),
            }))]);
    }

    private static void AssertPlace(Shape shape)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        Assert.AreEqual(2, frame.X.ToCentimeters(), 0.01);
        Assert.AreEqual(3, frame.Y.ToCentimeters(), 0.01);
        Assert.AreEqual(8, frame.Width.ToCentimeters(), 0.01);
        Assert.AreEqual(5, frame.Height.ToCentimeters(), 0.01);
    }

    private static Result Save(Action<Slide> change, LayoutServices? services, PptSaveOptions? options = null)
    {
        using var presentation = Presentation.Create();
        change(presentation.Slides.Add(Blank(presentation)));
        var collector = new ConversionReportCollector();
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Ppt, new SaveOptions { Layout = services ?? LayoutServices.None, Ppt = (options ?? new PptSaveOptions()) with { ReportCollector = collector } });
        return new Result(collector.Report!, Presentation.Load(new MemoryStream(stream.ToArray())));
    }

    private sealed record Result(ConversionReport Report, Presentation Loaded)
    {
        internal Slide Slide => Loaded.Slides[0];

        internal void Expect(string code, ConversionLossKind kind, LossSeverity severity, string feature)
        {
            ConversionLoss loss = Report.Losses.FirstOrDefault(loss => loss.Code == code && loss.Feature == feature) ?? throw new AssertFailedException(code + " " + feature + " is not in " + Report.ToJson());
            Assert.AreEqual(kind, loss.Kind);
            Assert.AreEqual(severity, loss.Severity);
            Assert.IsNotNull(loss.Target);
        }

        internal T Find<T>(string name)
            where T : Shape
        {
            Shape shape = Slide.Shapes.FindByName(name).Single();
            Assert.IsInstanceOfType<T>(shape);
            return (T)shape;
        }
    }

    private sealed class Renderer(byte[] picture) : IChartSnapshotService, IMathSnapshotService, IInkSnapshotService
    {
        internal int Count { get; private set; }

        public ReadOnlyMemory<byte> RenderPicture(ChartFrame frame, int dotsPerInch, CancellationToken cancellationToken)
        {
            Count++;
            return picture;
        }

        public ReadOnlyMemory<byte> RenderPicture(Shape shape, int dotsPerInch, CancellationToken cancellationToken)
        {
            Count++;
            return picture;
        }

        public InkSnapshot? RenderPicture(PowerSharp.Objects.InkShape ink, int dotsPerInch, CancellationToken cancellationToken)
        {
            Count++;
            return picture.Length == 0 ? null : new InkSnapshot(picture, new RelativeRect(Ratio.FromPercent(-10), Ratio.FromPercent(-20), Ratio.FromPercent(-10), Ratio.FromPercent(-20)));
        }
    }

    private sealed class Layouter(int count) : ISmartArtLayoutService
    {
        public SmartArtLayoutResult Layout(SmartArtFrame frame, SmartArtLayoutRequest request, CancellationToken ct)
        {
            return new SmartArtLayoutResult(Drawing(count), [], []);
        }
    }
}
