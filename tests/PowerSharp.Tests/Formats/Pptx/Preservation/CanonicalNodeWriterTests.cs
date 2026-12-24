// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Formatting;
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
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Tests.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>
/// Tests of the edits of shapes that were read from an <c>mc:AlternateContent</c> block, through a load, an edit and a save of a package (T21.23.01, FR-PPTX-106, SR-PPTX-041, SR-SHP-071,
/// SR-SHP-072): an edit of any group of members is in the selected branch of the file and the stale fallback is reported, and a block without an edit goes back as it was.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-106")]
[Requirement("SR-PPTX-041")]
[Requirement("SR-SHP-071")]
public sealed class CanonicalNodeWriterTests
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Fallback = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Old\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:sp>";
    private const string Beside = "<p:sp><p:nvSpPr><p:cNvPr id=\"90\" name=\"Beside\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";

    private static readonly ColorSpec s_blue = ColorSpec.FromSrgb(0, 0, 0xFF);

    // The kind of the shape, the edit, and what the edited shape says after the save and a new load.
    private static readonly Dictionary<string, (string Kind, Action<Shape> Edit, Func<Shape, bool> IsEdited)> s_edits = new()
    {
        ["text"] = ("auto shape", static s => FirstRun(s).Text = "Edited", static s => FirstRun(s).Text == "Edited"),
        ["run properties"] = ("auto shape", static s => FirstRun(s).Properties.Italic = true, static s => FirstRun(s).Properties.Italic == true),
        ["paragraph properties"] = ("auto shape", static s => Body(s).Paragraphs[0].Properties.Alignment = TextAlignment.Right, static s => Body(s).Paragraphs[0].Properties.Alignment == TextAlignment.Right),
        ["body properties"] = ("auto shape", static s => Body(s).Properties.Anchor = TextAnchor.Bottom, static s => Body(s).Properties.Anchor == TextAnchor.Bottom),
        ["a paragraph"] = ("auto shape", static s => Body(s).AddParagraph("More"), static s => TextOf(Body(s).Paragraphs[^1]) == "More"),
        ["geometry"] = ("auto shape", static s => ((AutoShape)s).Geometry = PresetGeometry.Create(PresetShape.Ellipse), static s => ((AutoShape)s).Geometry is PresetGeometry { Preset: PresetShape.Ellipse }),
        ["fill"] = ("auto shape", static s => ((AutoShape)s).Format.Fill = Fill.Solid(s_blue), static s => Equals(((AutoShape)s).Format.Fill, Fill.Solid(s_blue))),
        ["line"] = (
            "auto shape",
            static s => ((AutoShape)s).Format.Line = ((AutoShape)s).Format.Line! with { Width = new Length(12_700) },
            static s => ((AutoShape)s).Format.Line!.Width == new Length(12_700)),
        ["effects"] = ("auto shape", static s => ((AutoShape)s).Format.Effects = null, static s => ((AutoShape)s).Format.Effects is null),
        ["3D"] = ("auto shape", static s => ((AutoShape)s).Format.Shape3D = null, static s => ((AutoShape)s).Format.Shape3D is null),
        ["style"] = ("auto shape", static s => ((AutoShape)s).Style = null, static s => ((AutoShape)s).Style is null),
        ["black and white mode"] = ("auto shape", static s => s.BlackWhiteMode = BlackWhiteMode.White, static s => s.BlackWhiteMode == BlackWhiteMode.White),
        ["locks"] = ("auto shape", static s => s.Locks = ShapeLockFlags.None, static s => s.Locks == ShapeLockFlags.None),
        ["click action"] = ("auto shape", static s => s.ClickAction = null, static s => s.ClickAction is null),
        ["application properties"] = ("auto shape", static s => s.IsUserDrawn = false, static s => !s.IsUserDrawn),
        ["background fill"] = ("auto shape", static s => ((AutoShape)s).UseBackgroundFill = false, static s => !((AutoShape)s).UseBackgroundFill),
        ["preserved content"] = ("auto shape", static s => s.Preserved.Clear(), static s => !s.Preserved.Any(static p => p.Text?.Contains("first", StringComparison.Ordinal) == true)),
        ["connection"] = ("connector", static s => ((Connector)s).Start = new ConnectionEnd(90, 1), static s => ((Connector)s).Start == new ConnectionEnd(90, 1)),
        ["connector line"] = ("connector", static s => ((Connector)s).Format.Line = new LineProperties { Width = new Length(6_350) }, static s => ((Connector)s).Format.Line!.Width == new Length(6_350)),
        ["picture geometry"] = (
            "picture",
            static s => ((PictureFrame)s).Geometry = PresetGeometry.Create(PresetShape.Rectangle),
            static s => ((PictureFrame)s).Geometry is PresetGeometry { Preset: PresetShape.Rectangle }),
        ["picture fill"] = ("picture", static s => ((PictureFrame)s).Fill = ((PictureFrame)s).Fill with { Dpi = 150 }, static s => ((PictureFrame)s).Fill.Dpi == 150),
        ["cell text"] = ("table", static s => ((Table)s).SetText(1, 1, "Edited"), static s => TextOf(((Table)s).Rows[1].Cells[1].TextBody!.Paragraphs[0]) == "Edited"),
        ["table options"] = ("table", static s => ((Table)s).Options = ((Table)s).Options with { LastRow = true }, static s => ((Table)s).Options.LastRow == true),
        ["row height"] = ("table", static s => ((Table)s).Rows[1].Height = new Length(500_000), static s => ((Table)s).Rows[1].Height == new Length(500_000)),
        ["group fill"] = ("group", static s => ((GroupShape)s).Format.Fill = Fill.Solid(s_blue), static s => Equals(((GroupShape)s).Format.Fill, Fill.Solid(s_blue))),
        ["a shape in a group"] = ("group", static s => ((GroupShape)s).Shapes[0].Name = "Edited", static s => ((GroupShape)s).Shapes[0].Name == "Edited"),
        ["a removed shape of a group"] = ("group", static s => ((GroupShape)s).Shapes.RemoveAt(0), static s => ((GroupShape)s).Shapes.Count == 1),
        ["frame lock"] = ("unknown graphic frame", static s => s.Locks = ShapeLockFlags.None, static s => s.Locks == ShapeLockFlags.None),
    };

    public static IEnumerable<object[]> Edits => s_edits.Keys.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Edits))]
    public void Save_AnEditOfAShapeOfABlock_IsInTheFile_AndTheStaleFallbackIsReported(string name)
    {
        (string kind, Action<Shape> edit, Func<Shape, bool> isEdited) = s_edits[name];
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(Block(kind) + Beside));
        Shape shape = deck.Slides[0].Shapes.Shapes[0];
        Assert.IsNotNull(shape.AlternateContent);
        Assert.IsFalse(isEdited(shape), "The edit changes nothing.");
        edit(shape);

        (byte[] saved, RecordingDiagnosticsSink sink) = Save(deck);

        XElement block = FindBlock(saved);
        Assert.IsNotNull(block.Element(XName.Get("Choice", Mc)));
        Assert.IsTrue(XNode.DeepEquals(Parse(Fallback), Clean(block.Element(XName.Get("Fallback", Mc))!.Elements().Single())), "The fallback stays as it was.");
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.ToString() == "PS0905"));
        using Presentation again = PageRoundTrip.Load(saved);
        Shape read = again.Slides[0].Shapes.Shapes[0];
        Assert.IsNotNull(read.AlternateContent);
        Assert.IsTrue(isEdited(read), "The edit is lost.");
    }

    [TestMethod]
    [DynamicData(nameof(ShapeCloneXmlTests.KindNames), typeof(ShapeCloneXmlTests))]
    public void Save_AnUneditedBlockOnAnEditedPage_IsWrittenAsItWasRead(string kind)
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(Block(kind) + Beside));
        deck.Slides[0].Shapes.Shapes[1].Name = "Edited";

        // What reads the model must not count as an edit.
        _ = deck.Slides[0].Shapes.Shapes[0].GetEffectiveFrame();

        (byte[] saved, RecordingDiagnosticsSink sink) = Save(deck);

        Assert.IsTrue(XNode.DeepEquals(Parse(Block(kind)), Clean(FindBlock(saved))), FindBlock(saved).ToString());
        Assert.IsFalse(sink.Diagnostics.Any(static d => d.Code.ToString() is "PS0905" or "PS2112"));
    }

    /// <summary>Found by the fuzz target scene-build: the comparison of such a shape did not end, which ended the process.</summary>
    [TestMethod]
    [DataRow("<a:blipFill><a:blip r:embed=\"rId99\"/><a:stretch/></a:blipFill>", "<a:rPr/>")]
    [DataRow("<a:blipFill><a:blip r:link=\"rId99\"><a:extLst><a:ext uri=\"{X}\"><x:y r:id=\"rId98\"/></a:ext></a:extLst></a:blip></a:blipFill>", "<a:rPr/>")]
    [DataRow("<a:noFill/>", "<a:rPr><a:hlinkClick r:id=\"rId99\"/></a:rPr>")]
    [DataRow("<a:noFill/>", "<a:rPr><a:blipFill><a:blip r:embed=\"rId99\"/></a:blipFill></a:rPr>")]
    public void Save_ABlockWhoseRelationshipLeadsNowhere_IsWrittenAsItWasRead(string fill, string run)
    {
        string block = Wrap("<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"New\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>" + fill + "</p:spPr>"
            + "<p:txBody><a:bodyPr/><a:p><a:r>" + run + "<a:t>Text</a:t></a:r></a:p></p:txBody></p:sp>");
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(block + Beside));
        deck.Slides[0].Shapes.Shapes[1].Name = "Edited";

        (byte[] saved, _) = Save(deck);

        Assert.IsTrue(XNode.DeepEquals(Parse(block), Clean(FindBlock(saved))), FindBlock(saved).ToString());
    }

    [TestMethod]
    [Requirement("SR-SHP-072")]
    public void Save_EditsOfTheNameAndTheFrame_AreInEveryBranch_AndNothingIsReported()
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(Block("auto shape")));
        Shape shape = deck.Slides[0].Shapes.Shapes[0];
        shape.Name = "Edited";
        shape.Transform = shape.Transform! with { Offset = new Point2D(new Length(5), new Length(6)) };

        (byte[] saved, RecordingDiagnosticsSink sink) = Save(deck);

        XElement block = FindBlock(saved);
        Assert.AreEqual("Edited Edited", string.Join(' ', block.Descendants(XName.Get("cNvPr", RepairDeck.P)).Select(static e => e.Attribute("name")!.Value)));
        Assert.AreEqual("5 5", string.Join(' ', block.Descendants(XName.Get("off", RepairDeck.A)).Select(static e => e.Attribute("x")!.Value)));
        Assert.IsFalse(sink.Diagnostics.Any(static d => d.Code.ToString() is "PS0905" or "PS2112"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Save_TheTextOfAShapeWithAnEquation_IsInTheFile(bool editTwice)
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.Build("math"));
        var shape = (AutoShape)deck.Slides[0].Shapes.Shapes[0];
        _ = shape.TextBody!.AddParagraph("Edited");
        (byte[] saved, _) = Save(deck);
        if (editTwice)
        {
            // The second save of the same model starts from the block as it was read, not as the first save wrote it.
            _ = shape.TextBody!.AddParagraph("Again");
            (saved, _) = Save(deck);
        }

        using Presentation again = PageRoundTrip.Load(saved);
        TextBody body = ((AutoShape)again.Slides[0].Shapes.Shapes[0]).TextBody!;
        Assert.AreEqual(editTwice ? "Again" : "Edited", TextOf(body.Paragraphs[^1]));
        Assert.HasCount(editTwice ? 3 : 2, body.Paragraphs);
    }

    [TestMethod]
    public void Save_AnUndoneEdit_WritesTheBlockAsItWasRead()
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(Block("auto shape")));
        Run run = FirstRun(deck.Slides[0].Shapes.Shapes[0]);
        string text = run.Text;
        run.Text = "Edited";
        run.Text = text;

        (byte[] saved, RecordingDiagnosticsSink sink) = Save(deck);

        Assert.IsTrue(XNode.DeepEquals(Parse(Block("auto shape")), Clean(FindBlock(saved))));
        Assert.IsFalse(sink.Diagnostics.Any(static d => d.Code.ToString() is "PS0905" or "PS2112"));
    }

    [TestMethod]
    public void Save_AnotherLayoutFrame_DoesNotChangeABlockOfAPlaceholder()
    {
        const string Placeholder = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"T\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:p><a:r><a:t>x</a:t></a:r></a:p></p:txBody></p:sp>";
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(Wrap(Placeholder)));
        foreach (Shape shape in deck.Slides[0].Layout!.Shapes.Shapes.Concat(deck.Slides[0].Layout!.Master!.Shapes.Shapes))
        {
            shape.Transform = new DeclaredTransform(new Point2D(new Length(1), new Length(2)), new Size2D(new Length(3), new Length(4)), null, null, null);
        }

        deck.Slides[0].Name = "Edited";
        (byte[] saved, RecordingDiagnosticsSink sink) = Save(deck);

        Assert.IsTrue(XNode.DeepEquals(Parse(Wrap(Placeholder)), Clean(FindBlock(saved))));
        Assert.IsFalse(sink.Diagnostics.Any(static d => d.Code.ToString() is "PS0905" or "PS2112"));
    }

    [TestMethod]
    [DataRow("auto shape", 0, false)]
    [DataRow("auto shape", 1, false)]
    [DataRow("auto shape", 0, true)]
    [DataRow("auto shape", 1, true)]
    [DataRow("picture", 1, false)]
    [DataRow("table", 1, false)]
    [DataRow("connector", 0, false)]
    [DataRow("group", 1, false)]
    [DataRow("ink", 1, false)]
    [DataRow("unknown graphic frame", 1, false)]
    public void Save_AClone_ReportsAStaleFallbackOnlyWhenItsContentIsEdited(string kind, int target, bool isEdited)
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(Block(kind) + Beside));
        ShapeCollection shapes = deck.Slides[target].Shapes.Shapes;
        Shape clone = shapes.InsertClone(shapes.Count, deck.Slides[0].Shapes.Shapes[0]);
        clone.Name = "Clone";
        if (isEdited)
        {
            FirstRun(clone).Text = "Edited";
        }

        (byte[] saved, RecordingDiagnosticsSink sink) = Save(deck);

        Assert.AreEqual(isEdited ? 1 : 0, sink.Diagnostics.Count(static d => d.Code.ToString() == "PS0905"));
        Assert.IsTrue(XNode.DeepEquals(Parse(Block(kind)), Clean(FindBlock(saved))), "The original stays as it was.");
        using Presentation again = PageRoundTrip.Load(saved);
        Shape read = again.Slides[target].Shapes.Shapes[^1];
        Assert.IsNotNull(read.AlternateContent);
        Assert.AreEqual("Clone", read.Name);
    }

    [TestMethod]
    public void Save_AnEditOfTheNameAndOfTheText_ReportsTheStaleFallback()
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(Block("auto shape")));
        Shape shape = deck.Slides[0].Shapes.Shapes[0];
        shape.Name = "Edited";
        FirstRun(shape).Text = "Edited";

        (byte[] saved, RecordingDiagnosticsSink sink) = Save(deck);

        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.ToString() == "PS0905"));
        Assert.AreEqual("Edited Edited", string.Join(' ', FindBlock(saved).Descendants(XName.Get("cNvPr", RepairDeck.P)).Select(static e => e.Attribute("name")!.Value)));
    }

    private static string TextOf(Paragraph paragraph)
    {
        return string.Concat(paragraph.Items.OfType<Run>().Select(static run => run.Text));
    }

    private static TextBody Body(Shape shape)
    {
        return ((AutoShape)shape).TextBody!;
    }

    private static Run FirstRun(Shape shape)
    {
        return Body(shape).Paragraphs[0].Items.OfType<Run>().First();
    }

    private static string Block(string kind)
    {
        return Wrap(ShapeCloneXmlTests.Kinds[kind]);
    }

    private static string Wrap(string shape)
    {
        return "<mc:AlternateContent xmlns:mc=\"" + Mc + "\" xmlns:a16=\"http://schemas.microsoft.com/office/drawing/2014/main\"><mc:Choice Requires=\"a16\">" + shape + "</mc:Choice><mc:Fallback>" + Fallback + "</mc:Fallback></mc:AlternateContent>";
    }

    private static (byte[] Package, RecordingDiagnosticsSink Sink) Save(Presentation deck)
    {
        var sink = new RecordingDiagnosticsSink();
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        return (output.ToArray(), sink);
    }

    private static XElement FindBlock(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using Stream stream = zip.GetEntry(RepairDeck.Slide1[1..])!.Open();
        return XDocument.Load(stream).Descendants(XName.Get("AlternateContent", Mc)).First();
    }

    private static XElement Parse(string xml)
    {
        const string Root = "<root xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\" xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" "
            + "xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\" xmlns:x=\"urn:test:x\">";
        return Clean(XElement.Parse(Root + xml + "</root>").Elements().Single());
    }

    // Without the declarations, whose place has no meaning.
    private static XElement Clean(XElement element)
    {
        var copy = new XElement(element);
        copy.DescendantsAndSelf().Attributes().Where(static a => a.IsNamespaceDeclaration).Remove();
        return copy;
    }
}
