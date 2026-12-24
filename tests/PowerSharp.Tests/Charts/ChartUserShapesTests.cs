// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Charts;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts;

/// <summary>The first user shape of a chart, through the API and as an operation (T16.15.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-111")]
public sealed class ChartUserShapesTests
{
    private const string Drawing = "ppt/drawings/drawing1.xml";
    private static readonly XNamespace s_cdr = "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing";
    private static readonly XNamespace s_c = ChartDeck.C;
    private static readonly ChartShapeAnchor s_corner = new(ChartShapeAnchorKind.RelativeSize, 0.5, 0.25, 0.75, 0.5, null, null);

    private static AutoShape AddNote(Chart chart, string text = "Launch")
    {
        ChartUserShapes drawing = chart.GetOrCreateUserShapes();
        AutoShape note = drawing.Shapes.AddTextBox(default, text);
        drawing.SetAnchor(note, s_corner);
        return note;
    }

    private static string[] Entries(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package));
        return [.. archive.Entries.Select(static entry => entry.FullName).Where(static name => name.Contains("drawing", StringComparison.Ordinal))];
    }

    private static string Texts(Chart chart)
    {
        return string.Join('|', (chart.UserShapes?.Shapes ?? Enumerable.Empty<Shape>()).OfType<AutoShape>().Select(static shape => shape.TextBody!.GetPlainText()));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFirstShape_MakesTheDrawingPart(bool isLoaded)
    {
        // A new chart, and one of a file.
        using Presentation deck = isLoaded ? ChartOps.Load(ChartOps.Package()) : PowerSharp.Tests.Charts.Data.DataCharts.Small().Presentation!;
        Chart chart = ChartOps.ChartOf(deck);
        Assert.IsNull(chart.UserShapes);

        _ = AddNote(chart);
        byte[] saved = ChartDeck.Save(deck);

        CollectionAssert.Contains(Entries(saved), Drawing);
        XElement anchor = XElement.Parse(ChartDeck.Text(saved, Drawing)).Elements().Single();
        Assert.AreEqual(s_cdr + "relSizeAnchor", anchor.Name);
        Assert.AreEqual("0.5 0.25 0.75 0.5", string.Join(' ', anchor.Descendants().Where(static one => one.Name == s_cdr + "x" || one.Name == s_cdr + "y").Select(static one => one.Value)));
        XElement reference = XElement.Parse(ChartDeck.Text(saved, "ppt/charts/chart1.xml")).Elements(s_c + "userShapes").Single();
        string id = reference.Attributes().Single(static one => one.Name.LocalName == "id").Value;
        StringAssert.Contains(ChartDeck.Text(saved, "ppt/charts/_rels/chart1.xml.rels"), "Id=\"" + id + "\"", StringComparison.Ordinal);
        Chart again = ChartOps.ChartOf(ChartOps.Load(saved));
        Assert.AreEqual("Launch", Texts(again));
        Assert.AreEqual(s_corner, again.UserShapes!.GetAnchor(again.UserShapes.Shapes[0]));
        CollectionAssert.AreEqual(saved, ChartDeck.Save(deck), "A second save writes the same file.");
        CollectionAssert.AreEqual(ChartDeck.Bytes(saved, Drawing), ChartDeck.Bytes(ChartDeck.Save(ChartOps.Load(saved)), Drawing), "The part of the file is copied.");
    }

    [TestMethod]
    public void Undo_RemovesTheDrawingAgain()
    {
        byte[] package = ChartOps.Package();
        using Presentation deck = ChartOps.Load(package);
        _ = deck.EnableHistory(HistoryOptions.Default);
        ApplyResult result = ChartOps.Apply(deck, """{ "op": "addChartShape", "target": "@", "kind": "textBox", "from": { "x": 0.5, "y": 0.25 }, "to": { "x": 0.75, "y": 0.5 }, "text": "Launch" }""");
        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        CollectionAssert.Contains(Entries(ChartDeck.Save(deck)), Drawing);

        Assert.IsNotNull(deck.History!.Undo());

        Assert.IsNull(ChartOps.ChartOf(deck).UserShapes);
        CollectionAssert.DoesNotContain(Entries(ChartDeck.Save(deck)), Drawing);
        Assert.IsNotNull(deck.History.Redo());
        Assert.AreEqual("Launch", Texts(ChartOps.ChartOf(ChartOps.Load(ChartDeck.Save(deck)))));
    }

    [TestMethod]
    public void ADrawingWithoutShapes_IsNotWritten()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        Chart chart = ChartOps.ChartOf(deck);
        AutoShape note = AddNote(chart);
        _ = chart.UserShapes!.Shapes.Remove(note);

        byte[] saved = ChartDeck.Save(deck);

        CollectionAssert.DoesNotContain(Entries(saved), Drawing);
        Assert.IsFalse(ChartDeck.Text(saved, "ppt/charts/chart1.xml").Contains("userShapes", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ACopyOfTheSlide_HasTheNewShape_InADrawingOfItsOwn()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        Chart chart = ChartOps.ChartOf(deck);
        AutoShape note = AddNote(chart);
        Slide copy = deck.Slides.AddClone(deck.Slides[0]);
        note.TextBody!.SetText("First");

        byte[] saved = ChartDeck.Save(deck);

        Assert.HasCount(2, Entries(saved).Where(static name => !name.Contains("_rels", StringComparison.Ordinal)).ToArray());
        Chart[] charts = [.. ChartOps.Load(saved).Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<ChartFrame>().Select(static frame => frame.Chart)];
        Assert.AreEqual("First Launch", string.Join(' ', charts.Select(Texts).Order(StringComparer.Ordinal)));
        Assert.AreEqual("Launch", Texts(copy.Shapes.Descendants().OfType<ChartFrame>().Single().Chart));
    }

    [TestMethod]
    public void AnExtendedChart_AndOneThatCannotBeRead_TakeNoShapes()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package(ChartType.Treemap));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => ChartOps.ChartOf(deck).GetOrCreateUserShapes());
        _ = ChartOps.Refused("""{ "op": "addChartShape", "target": "@", "kind": "textBox", "from": { "x": 0, "y": 0 }, "to": { "x": 1, "y": 1 } }""", "PSA1617", "/target", ChartType.Treemap);
        Chart broken = new ChartDeck { Xml = "<c:nothing xmlns:c=\"" + ChartDeck.C + "\"/>" }.LoadChart();
        Assert.IsFalse(broken.IsReadable);
        _ = Assert.ThrowsExactly<InvalidOperationException>(broken.GetOrCreateUserShapes);
    }

    [TestMethod]
    public void TheOperation_SavesTheSameFileAsTheTypedCalls()
    {
        ChartOps.Same(
            """{ "op": "addChartShape", "target": "@", "kind": "autoShape", "preset": "ellipse", "from": { "x": 0.5, "y": 0.25 }, "to": { "x": 0.75, "y": 0.5 }, "name": "Ring", "altText": "The best quarter" }""",
            static chart =>
            {
                ChartUserShapes drawing = chart.GetOrCreateUserShapes();
                Shape ring = drawing.Shapes.AddAutoShape(PresetShape.Ellipse, s_corner.GetBounds(drawing.FrameSize));
                drawing.SetAnchor(ring, s_corner);
                ring.Name = "Ring";
                ring.AltText = "The best quarter";
            });
    }

    [TestMethod]
    public void ALine_KeepsItsDirection()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        _ = ChartOps.Apply(deck, """{ "op": "addChartShape", "target": "@", "kind": "line", "from": { "x": 0.75, "y": 0.25 }, "to": { "x": 0.5, "y": 0.5 } }""");
        ChartUserShapes drawing = ChartOps.ChartOf(ChartOps.Load(ChartDeck.Save(deck))).UserShapes!;
        ShapeFrame frame = drawing.Shapes[0].GetEffectiveFrame().Value;
        Assert.IsTrue(frame.FlipHorizontal);
        Assert.IsFalse(frame.FlipVertical);
        Assert.AreEqual(s_corner, drawing.GetAnchor(drawing.Shapes[0]));
    }

    [TestMethod]
    [DataRow("\"kind\": \"textBox\", \"from\": { \"x\": 0, \"y\": -0.1 }, \"to\": { \"x\": 1, \"y\": 1 }", "PSA3806", "/from/y")]
    [DataRow("\"kind\": \"line\", \"from\": { \"x\": 0, \"y\": 0 }, \"to\": { \"x\": 1, \"y\": 1 }, \"text\": \"x\"", "PSA1602", "/text")]
    [DataRow("\"kind\": \"textBox\", \"preset\": \"ellipse\", \"from\": { \"x\": 0, \"y\": 0 }, \"to\": { \"x\": 1, \"y\": 1 }", "PSA1602", "/preset")]
    [DataRow("\"kind\": \"autoShape\", \"preset\": \"elipse\", \"from\": { \"x\": 0, \"y\": 0 }, \"to\": { \"x\": 1, \"y\": 1 }", "PSA0901", "/preset")]
    public void AWrongOperation_IsRefused(string members, string code, string member)
    {
        _ = ChartOps.Refused("{ \"op\": \"addChartShape\", \"target\": \"@\", " + members + " }", code, member);
    }

    [TestMethod]
    public void ThePresentationsLimit_IsAnErrorOfTheValidation()
    {
        using var deck = Presentation.Load(new MemoryStream(ChartOps.Package()), new LoadOptions { Limits = PowerSharp.Primitives.Limits.ResourceLimits.Server with { MaxChartUserShapes = 1 } });
        const string Note = """{ "op": "addChartShape", "target": "@", "kind": "textBox", "from": { "x": 0, "y": 0 }, "to": { "x": 1, "y": 1 } }""";
        Assert.AreEqual(ApplyStatus.Applied, ChartOps.Apply(deck, Note).Status);
        ApplyResult refused = ChartOps.Apply(deck, Note);
        Assert.AreEqual(ApplyStatus.Rejected, refused.Status);
        Assert.AreEqual("PSA1619", refused.Errors.Single().Code);
    }

    [TestMethod]
    [Requirement("FR-CHM-420")]
    public void OtherOperations_ReachTheShapeThroughItsRef()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        AutoShape note = AddNote(ChartOps.ChartOf(deck));
        string text = ElementRef.Of(note).ToString();
        Assert.AreEqual(ElementRef.Of(ChartOps.ChartOf(deck)) + "/shape:" + note.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), text);
        Assert.AreSame(note, ElementRef.Parse(text).Resolve(deck).Node);
        Assert.IsFalse(ElementRef.Parse(ElementRef.Of(ChartOps.ChartOf(deck)) + "/shape:99").Resolve(deck).Succeeded);

        ApplyResult result = ChartOps.Apply(deck, "{ \"op\": \"setAltText\", \"target\": \"" + text + "\", \"altText\": \"A note\" }");
        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Assert.AreEqual("A note", note.AltText);
        ApplyResult moved = ChartOps.Apply(deck, "{ \"op\": \"setBounds\", \"target\": \"" + text + "\", \"x\": \"1in\" }");
        Assert.AreEqual(ApplyStatus.Rejected, moved.Status, "Its anchor places it.");
        ApplyResult gone = ChartOps.Apply(deck, "{ \"op\": \"deleteElement\", \"targets\": [ \"" + text + "\" ] }");
        Assert.AreEqual(ApplyStatus.Applied, gone.Status, ChartOps.Errors(gone));
        Assert.HasCount(0, ChartOps.ChartOf(deck).UserShapes!.Shapes);
    }

    [TestMethod]
    [Requirement("FR-CHM-421")]
    public void TheDeckView_ListsTheShapes()
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        Assert.DoesNotContain("\"shapes\":[{\"ref\":\"" + ElementRef.Of(ChartOps.ChartOf(deck)), deck.Describe(new DescribeOptions(DetailLevel.Content)).ToJson());
        AutoShape note = AddNote(ChartOps.ChartOf(deck));

        string json = deck.Describe(new DescribeOptions(DetailLevel.Content)).ToJson();

        using var view = System.Text.Json.JsonDocument.Parse(json);
        StringAssert.Contains(json.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal), "\"ref\":\"" + ElementRef.Of(note) + "\"", StringComparison.Ordinal);
        StringAssert.Contains(json, "Launch", StringComparison.Ordinal);
    }
}
