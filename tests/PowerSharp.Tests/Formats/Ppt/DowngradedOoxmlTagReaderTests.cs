// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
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
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Media;
using PowerSharp.Tests.Media.Models;
using PowerSharp.Tests.Pictures;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>The private tag gives back what the binary format cannot hold, while nobody has changed the slide (T22.23.02, FR-PPT-370).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-370")]
public sealed class DowngradedOoxmlTagReaderTests
{
    private static readonly EffectList s_glow = new(Glow: new Glow(ColorSpec.FromHex("FFC000"), new Length(63_500)));

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Shape_ComesBackInItsPlace_WithItsId(bool writesRoundTripRecords)
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        _ = AddShape(slide, "Behind");
        AutoShape glowing = AddShape(slide, "Glowing");
        glowing.Format.Effects = s_glow;
        glowing.TextBody!.SetText("text");
        _ = AddShape(slide, "Front");

        using Presentation read = Load(SaveFile(presentation, writesRoundTripRecords: writesRoundTripRecords), out string[] codes);

        ShapeCollection shapes = read.Slides[0].Shapes.Shapes;
        Assert.AreEqual("Behind Glowing Front", string.Join(' ', shapes.Select(static shape => shape.Name)));
        Assert.AreEqual(s_glow, EffectsOf(shapes[1]));
        Assert.AreEqual(glowing.Id, shapes[1].Id);
        Assert.AreEqual(glowing.DeclaredTransform, shapes[1].DeclaredTransform);
        Assert.AreEqual("text", ((AutoShape)shapes[1]).TextBody!.GetPlainText());
        Assert.DoesNotContain("PS2211", codes);
        Assert.DoesNotContain("PS2212", codes);
    }

    [TestMethod]
    public void ChangedSlide_IsReadFromItsRecords()
    {
        using var presentation = Presentation.Create();
        AutoShape glowing = AddShape(AddSlide(presentation), "Glowing");
        glowing.Format.Effects = s_glow;
        byte[] file = SaveFile(presentation, writesRoundTripRecords: false);

        using Presentation read = Load(Replace(file, "Glowing", "Changed"), out string[] codes);

        Shape shape = read.Slides[0].Shapes.Shapes.Single();
        Assert.AreEqual("Changed", shape.Name);
        Assert.IsNull(EffectsOf(shape)?.Glow);
        Assert.Contains("PS2211", codes);
    }

    [TestMethod]
    public void ChangedHash_AndBrokenPackage_LeaveTheRecords()
    {
        using var presentation = Presentation.Create();
        AddShape(AddSlide(presentation), "Glowing").Format.Effects = s_glow;
        byte[] file = SaveFile(presentation, writesRoundTripRecords: false);
        int data = file.AsSpan().IndexOf(Encoding.Unicode.GetBytes(DowngradedOoxmlTagWriter.TagName)) + (DowngradedOoxmlTagWriter.TagName.Length * 2) + RecordHeader.Size;

        byte[] otherHash = [.. file];
        otherHash[data] ^= 1;
        using Presentation first = Load(otherHash, out string[] codes);
        Assert.IsNull(EffectsOf(first.Slides[0].Shapes.Shapes.Single())?.Glow);
        Assert.Contains("PS2211", codes);

        byte[] noPackage = [.. file];
        noPackage.AsSpan(data + 32, 300).Fill(0xFF);
        using Presentation second = Load(noPackage, out codes);
        Assert.IsNull(EffectsOf(second.Slides[0].Shapes.Shapes.Single())?.Glow);
        Assert.Contains("PS2212", codes);
    }

    [TestMethod]
    public void WithoutTheRoundTripRecords_TheTagDoesNotCount()
    {
        using var presentation = Presentation.Create();
        AddShape(AddSlide(presentation), "Glowing").Format.Effects = s_glow;

        using Presentation read = LoadRecords(SaveFile(presentation));

        Assert.IsNull(EffectsOf(read.Slides[0].Shapes.Shapes.Single())?.Glow);
    }

    // The slide without the glow has the records that it had with it, so an old tag would bring the glow back.
    [TestMethod]
    public void LaterSaveWithoutTheOption_HasNoTag()
    {
        using var presentation = Presentation.Create();
        AddShape(AddSlide(presentation), "Glowing").Format.Effects = s_glow;
        using Presentation read = Load(SaveFile(presentation), out _);
        ((AutoShape)read.Slides[0].Shapes.Shapes.Single()).Format.Effects = null;

        byte[] file = SaveFile(read, isOn: false);

        Assert.IsLessThan(0, file.AsSpan().IndexOf(Encoding.Unicode.GetBytes(DowngradedOoxmlTagWriter.TagName)));
        using Presentation again = Load(file, out _);
        Assert.IsNull(EffectsOf(again.Slides[0].Shapes.Shapes.Single())?.Glow);
    }

    [TestMethod]
    public void Links_Pictures_AndCharts_ComeBack()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        ChartFrame chart = slide.Shapes.Shapes.AddChart(ChartType.Pie, PictureDeck.Box(0, 0, 900_000, 900_000));
        PictureFrame picture = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(PictureDeck.Png(1, 1)).Reference, PictureDeck.Box(0, 0, 914_400, 914_400));
        picture.Format.Effects = s_glow;
        picture.ClickAction = Hyperlink.ToSlide(second);
        AutoShape text = AddShape(slide, "Text");
        text.Format.Effects = s_glow;
        text.TextBody!.SetText("go");
        text.TextBody.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToSlide(second);

        using Presentation read = Load(SaveFile(presentation), out _);

        ShapeCollection shapes = read.Slides[0].Shapes.Shapes;
        Assert.AreEqual(chart.Chart.Series.Count, ((ChartFrame)shapes[0]).Chart.Series.Count);
        var image = (PictureFrame)shapes[1];
        Assert.AreEqual(s_glow, image.Format.Effects);
        Assert.AreSame(read.Slides[1], image.ClickAction!.TargetSlide);
        CollectionAssert.AreEqual(PictureDeck.Png(1, 1), read.Images.FindForUse(image.Fill.Blip.Image!.Value)!.ReadAllBytes().ToArray());
        Assert.AreSame(read.Slides[1], ((AutoShape)shapes[2]).TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink!.TargetSlide);
        using var output = new MemoryStream();
        read.Save(output, DocumentFormat.Pptx);
        using var saved = Presentation.Load(output.ToArray());
        Assert.HasCount(3, saved.Slides[0].Shapes.Shapes);
    }

    [TestMethod]
    public void ShapeInAGroup_ComesBackInTheGroup_AndConnectorsStayGlued()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        AutoShape first = AddShape(slide, "First");
        AutoShape glowing = AddShape(slide, "Glowing");
        glowing.Format.Effects = s_glow;
        AutoShape free = AddShape(slide, "Free");
        free.Format.Effects = s_glow;
        GroupShape group = slide.Shapes.Group([first, glowing]);
        Connector connector = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(free, 1), ConnectorEndpoint.At(new Point2D(Length.Zero, Length.Zero)));
        Assert.AreEqual(new ConnectionEnd(free.Id, 1), connector.Start);

        using Presentation read = Load(SaveFile(presentation), out _);

        ShapeCollection shapes = read.Slides[0].Shapes.Shapes;
        GroupShape restored = shapes.OfType<GroupShape>().Single();
        Assert.AreEqual(group.Id, restored.Id);
        Assert.AreEqual(s_glow, EffectsOf(restored.Shapes.Single(static shape => shape.Name == "Glowing")));
        Assert.AreEqual(new ConnectionEnd(free.Id, 1), shapes.OfType<Connector>().Single().Start);
        Assert.AreEqual(s_glow, EffectsOf(read.Slides[0].Shapes.FindById(free.Id)!));
        Shape added = read.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, PictureDeck.Box(0, 0, 914_400, 914_400));
        Assert.AreEqual(1, read.Slides[0].Shapes.Descendants().Count(shape => shape.Id == added.Id));
    }

    // The policy leaves out what can only be approximated, so the slide has no records for some of the shapes.
    [TestMethod]
    public void ShapeWithoutRecords_GoesWhereItWas()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        _ = AddShape(slide, "Behind");
        _ = slide.Shapes.Shapes.AddChart(ChartType.Pie, PictureDeck.Box(0, 0, 900_000, 900_000));
        _ = AddShape(slide, "Front");
        byte[] file = SaveFile(presentation, policy: ConversionLossPolicy.DropAndReport);
        using (Presentation records = LoadRecords(file))
        {
            Assert.IsFalse(records.Slides[0].Shapes.Shapes.Any(static shape => shape is ChartFrame));
        }

        using Presentation read = Load(file, out _);

        CollectionAssert.AreEqual(
            slide.Shapes.Shapes.Select(static shape => (shape.Name, shape.Id, shape.GetType())).ToArray(),
            read.Slides[0].Shapes.Shapes.Select(static shape => (shape.Name, shape.Id, shape.GetType())).ToArray());
    }

    [TestMethod]
    public void TransitionAndComments_ComeBack()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        slide.GetOrCreateTransition().Set(TransitionKind.Vortex);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = slide.Comments.Add(ada, "question", new CommentOptions { Storage = CommentStorage.Modern });
        _ = comment.AddReply(presentation.CommentAuthors.Add("Ben", "B"), "answer");
        Slide second = AddSlide(presentation);
        _ = second.Comments.Add(ada, "other", new CommentOptions { Storage = CommentStorage.Modern }).AddReply(ada, "same");

        using Presentation read = Load(SaveFile(presentation), out string[] codes);

        Assert.AreEqual(TransitionKind.Vortex, read.Slides[0].Transition!.Kind);
        Comment restored = read.Slides[0].Comments.Single();
        Assert.AreEqual("question", restored.Text);
        Assert.AreEqual(CommentStorage.Modern, restored.Storage);
        Assert.AreEqual("answer", restored.Replies.Single().Text);
        Assert.AreEqual("Ben", restored.Replies.Single().Author.Name);
        Assert.AreEqual("same", read.Slides[1].Comments.Single().Replies.Single().Text);
        Assert.AreSame(restored.Author, read.Slides[1].Comments.Single().Author);
        Assert.AreEqual("Ada Ben", string.Join(' ', read.CommentAuthors.Select(static author => author.Name)));
        Assert.DoesNotContain("PS2212", codes);
        using var output = new MemoryStream();
        read.Save(output, DocumentFormat.Pptx);
        using var saved = Presentation.Load(output.ToArray());
        Assert.AreEqual(TransitionKind.Vortex, saved.Slides[0].Transition!.Kind);
        Assert.AreEqual("answer", saved.Slides[0].Comments.Single().Replies.Single().Text);
    }

    [TestMethod]
    public void SecondRoundTrip_IsTheSame()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        AddShape(slide, "Glowing").Format.Effects = s_glow;
        slide.GetOrCreateTransition().Set(TransitionKind.Vortex);
        slide.CustomData.Tags.Add("KEY", "value");
        slide.Shapes.Shapes[0].CustomData.Tags.Add("SHAPE", "tag");
        using Presentation read = Load(SaveFile(presentation), out _);

        using Presentation again = Load(SaveFile(read), out _);

        Assert.AreEqual(s_glow, EffectsOf(again.Slides[0].Shapes.Shapes.Single()));
        Assert.AreEqual("tag", again.Slides[0].Shapes.Shapes.Single().CustomData.Tags["SHAPE"]);
        Assert.AreEqual("value", again.Slides[0].CustomData.Tags["KEY"]);
        Assert.AreEqual(TransitionKind.Vortex, again.Slides[0].Transition!.Kind);
    }

    // The package of the tag is gone after the load, so the media is in the presentation by then.
    [TestMethod]
    public void Media_ComesBackWithItsBytes()
    {
        byte[] bytes = OdfPackageRun.Mp4();
        using var presentation = Presentation.Create();
        VideoFrame video = AddSlide(presentation).Shapes.Shapes.AddVideo(bytes, PictureDeck.Box(0, 0, 914_400, 914_400));
        video.Name = "Clip";

        using Presentation read = Load(SaveFile(presentation), out _);

        var restored = (VideoFrame)read.Slides[0].Shapes.Shapes.Single();
        Assert.AreEqual("Clip", restored.Name);
        CollectionAssert.AreEqual(bytes, ReadMedia(restored));
        using var output = new MemoryStream();
        read.Save(output, DocumentFormat.Pptx);
        using var saved = Presentation.Load(output.ToArray());
        CollectionAssert.AreEqual(bytes, ReadMedia((VideoFrame)saved.Slides[0].Shapes.Shapes.Single()));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Sections_ComeBack_AndGoWithTheOption(bool writesRoundTripRecords)
    {
        using var presentation = Presentation.Create();
        Slide[] slides = [AddSlide(presentation), AddSlide(presentation), AddSlide(presentation)];
        Section first = presentation.Sections.Add("First", slides[0]);
        Section second = presentation.Sections.Add("Second & <last>", slides[1]);
        _ = presentation.Sections.Append("Empty");

        byte[] file = SaveFile(presentation, writesRoundTripRecords: writesRoundTripRecords);
        using Presentation read = Load(file, out string[] codes);

        CollectionAssert.AreEqual(
            presentation.Sections.Select(static section => (section.Name, section.Id, section.Slides.Count)).ToArray(),
            read.Sections.Select(static section => (section.Name, section.Id, section.Slides.Count)).ToArray());
        Assert.AreSame(read.Slides[1], read.Sections[1].FirstSlide);
        Assert.AreEqual(first.Id, read.Sections[0].Id);
        Assert.AreEqual(second.Id, read.Sections[1].Id);
        Assert.DoesNotContain("PS2211", codes);
        Assert.DoesNotContain("PS2212", codes);

        using Presentation later = Load(SaveFile(read, isOn: false), out codes);
        Assert.IsEmpty(later.Sections);
        Assert.DoesNotContain("PS2211", codes);
    }

    [TestMethod]
    public void SectionsOfAnotherSlideList_DoNotCount()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Sections.Add("First", AddSlide(presentation));
        byte[] file = SaveFile(presentation);
        int data = file.AsSpan().IndexOf(Encoding.Unicode.GetBytes(DowngradedOoxmlTagWriter.TagName)) + (DowngradedOoxmlTagWriter.TagName.Length * 2) + RecordHeader.Size;
        file[data] ^= 1;

        using Presentation read = Load(file, out string[] codes);

        Assert.IsEmpty(read.Sections);
        Assert.Contains("PS2211", codes);
    }

    // What is read on the first use, and what has a part of its own: both have to outlive the package of the tag.
    [TestMethod]
    public void ModelsAndInk_ComeBack_AndAreWrittenToOtherFiles()
    {
        byte[] glb = AddModel3DTests.Glb("0,0,0", "1,1,0");
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        _ = slide.Shapes.Shapes.AddModel3D(new MemoryStream(glb), PictureDeck.Box(0, 0, 914_400, 914_400));
        InkPoint[] points = [new(new Length(100_000), new Length(200_000), null, null), new(new Length(460_000), new Length(920_000), null, null)];
        var pen = new InkBrush(null, ColorSpec.FromHex("FF0000"), new Length(18_000), new Length(18_000), InkTip.Ellipse, new Ratio(0), false, false, false, true, InkEffect.None, null);
        InkShape ink = slide.Shapes.Shapes.AddInk([new InkTrace(null, pen, points, null, null)]);

        using Presentation read = Load(SaveFile(presentation), out _);
        using var output = new MemoryStream();
        read.Save(output, DocumentFormat.Pptx);
        using var saved = Presentation.Load(output.ToArray());

        foreach (Presentation item in (Presentation[])[read, saved])
        {
            var model = (Model3DFrame)item.Slides[0].Shapes.Shapes[0];
            using Stream content = item.Blobs.Get(model.Model).OpenRead();
            using var bytes = new MemoryStream();
            content.CopyTo(bytes);
            CollectionAssert.AreEqual(glb, bytes.ToArray());
            var restored = (InkShape)item.Slides[0].Shapes.Shapes[1];
            Assert.AreEqual(ink.Name, restored.Name);
            CollectionAssert.AreEqual(ink.Traces.Single().Points.ToArray(), restored.Traces.Single().Points.ToArray());
        }
    }

    // None of these is reported as a loss, because the slide looks the same.
    [TestMethod]
    public void SilentReductions_ComeBackToo()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        Table table = slide.Shapes.Shapes.AddTable(2, 2, PictureDeck.Box(0, 0, 1_828_800, 914_400));
        table.DeclaredTransform = table.DeclaredTransform! with { Rotation = Angle.FromDegrees(30), FlipHorizontal = true };
        table.HasReadRotation = true;
        AddShape(slide, "Date").TextBody!.Paragraphs[0].AppendField(FieldType.DateTimeFormat(1)).CachedText = "1/2/2003";

        using Presentation read = Load(SaveFile(presentation), out _);

        ShapeCollection shapes = read.Slides[0].Shapes.Shapes;
        Assert.AreEqual(table.DeclaredTransform, shapes[0].DeclaredTransform);
        Assert.IsTrue(shapes[0].HasReadRotation);
        TextField field = ((AutoShape)shapes[1]).TextBody!.Paragraphs[0].Items.OfType<TextField>().Single();
        Assert.AreEqual("1/2/2003", field.CachedText);
        Assert.AreEqual(FieldKind.DateTime, field.Type.Kind);
    }

    // The shapes of the group that stands for a summary zoom are not on the slide, so their identifiers must not get in the way of those that are.
    [TestMethod]
    public void SummaryZoom_ReplacesTheGroupThatStoodForIt()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        Section section = presentation.Sections.Add("First", slide);
        _ = AddShape(slide, "Before");
        Shape zoom = slide.Shapes.Shapes.AddSummaryZoom([section], PictureDeck.Box(0, 0, 1_828_800, 914_400));

        using Presentation read = Load(SaveFile(presentation), out _);

        CollectionAssert.AreEqual(
            slide.Shapes.Shapes.Select(static shape => (shape.Id, shape.Name, shape.GetType())).ToArray(),
            read.Slides[0].Shapes.Shapes.Select(static shape => (shape.Id, shape.Name, shape.GetType())).ToArray());
        Assert.AreEqual(zoom.Id, read.Slides[0].Shapes.Shapes[1].Id);
    }

    [TestMethod]
    public void Place_IsReadFromTheIdOfTheRelationship()
    {
        var place = new DowngradedShapePlace(12, 3, 4);

        Assert.AreEqual(place, DowngradedShapePlace.TryParse(place.ToString()));
        foreach (string id in (string[])["rId1", "shape1_2", "shape1_2_x", "shape-1_0_0", "shape1_2_3_4", string.Empty])
        {
            Assert.IsNull(DowngradedShapePlace.TryParse(id), id);
        }
    }

    private static Slide AddSlide(Presentation presentation)
    {
        return presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.LayoutType == SlideLayoutType.Blank));
    }

    private static byte[] ReadMedia(VideoFrame frame)
    {
        using Stream content = frame.Source.EmbeddedAsset!.OpenRead();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    private static AutoShape AddShape(Slide slide, string name)
    {
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, PictureDeck.Box(1_270_000, 1_270_000, 2_540_000, 1_270_000));
        shape.Name = name;
        return shape;
    }

    private static byte[] SaveFile(
        Presentation presentation, bool isOn = true, bool writesRoundTripRecords = true, ConversionLossPolicy policy = ConversionLossPolicy.ApproximateAndReport)
    {
        using var output = new MemoryStream();
        var options = new PptSaveOptions { PreserveDowngradedOoxml = isOn, WriteRoundTripRecords = writesRoundTripRecords, LossPolicy = policy };
        presentation.Save(output, DocumentFormat.Ppt, new SaveOptions { Ppt = options });
        return output.ToArray();
    }

    private static Presentation Load(byte[] file, out string[] codes)
    {
        var sink = new CollectingDiagnosticsSink();
        var read = Presentation.Load(file, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
        return read;
    }

    private static Presentation LoadRecords(byte[] file)
    {
        return PptPresentationLoader.Load(new MemoryStream(file), DocumentFormat.Ppt, new LoadOptions(), pptOptions: new PptLoadOptions { UseRoundTripRecords = false });
    }

    private static EffectList? EffectsOf(Shape shape)
    {
        return shape switch
        {
            AutoShape automatic => automatic.Format.Effects as EffectList,
            PictureFrame picture => picture.Format.Effects as EffectList,
            _ => null,
        };
    }

    // The name is in the records of the slide in UTF-16; the package is compressed.
    private static byte[] Replace(byte[] file, string text, string other)
    {
        byte[] changed = [.. file];
        int at = changed.AsSpan().IndexOf(Encoding.Unicode.GetBytes(text));
        Assert.IsGreaterThan(0, at);
        Encoding.Unicode.GetBytes(other).CopyTo(changed.AsSpan(at));
        return changed;
    }
}
