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
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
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
