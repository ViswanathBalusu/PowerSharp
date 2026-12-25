// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Conformance.DocumentModel;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.SmartArt;

/// <summary>Extensions of every anchor of the diagram parts are listed by the model and written back as they were (T18.01.06, FR-SMA-032, SR-SMA-031, SR-SMA-063).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-SMA-032")]
[Requirement("SR-SMA-031")]
[Requirement("SR-SMA-063")]
public sealed class ExtensionPayloadTests
{
    private const string Folder = "ppt/diagrams/";

    // A URI that no version of PowerPoint has, and one of [MS-ODRAWXML] that PowerSharp does not interpret in a diagram.
    private const string Future = "{0F0F0F0F-1111-2222-3333-444444444444}";
    private const string Known = "{28A0092B-C50C-407E-A947-70E740481C1C}";

    // One that declares every prefix it uses, so that nothing has to be added to it.
    private const string Complete = "{1E1E1E1E-1111-2222-3333-444444444444}";

    private static readonly XNamespace s_dgm = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    private static readonly XNamespace s_dsp = "http://schemas.microsoft.com/office/drawing/2008/diagram";
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly string[] s_parts = ["data1", "layout1", "colors1", "quickStyle1", "drawing1"];
    private static readonly XNamespace s_mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private static readonly XNamespace s_f = "urn:test:future";

    [TestMethod]
    public void EveryAnchor_ListsItsExtensions()
    {
        using Presentation presentation = FixtureRoundTrip.Load(Fixture());
        SmartArtDiagram diagram = SmartArtDecks.Frames(presentation).Single().Diagram;

        AssertListed(diagram.Data.Extensions, "data");
        Assert.IsNotEmpty(diagram.Data.Points);
        foreach (SmartArtPoint point in diagram.Data.Points)
        {
            AssertListed(point.Extensions, "pt " + point.ModelId);
        }

        Assert.IsNotEmpty(diagram.Data.Connections);
        foreach (SmartArtConnection connection in diagram.Data.Connections)
        {
            AssertListed(connection.Extensions, "cxn " + connection.ModelId);
        }

        AssertListed(diagram.Definitions!.Layout!.Extensions, "layout");
        AssertListed(diagram.Definitions.Layout.Root.Extensions, "layoutNode");
        AssertListed(diagram.Definitions.Colors!.Extensions, "colors");
        AssertListed(diagram.Definitions.QuickStyle!.Extensions, "quickStyle");
        Assert.IsNotEmpty(diagram.Drawing!.Shapes);
        foreach (SmartArtDrawingShape shape in diagram.Drawing.Shapes)
        {
            AssertListed(shape.Extensions, "sp " + shape.ModelId);
        }
    }

    [TestMethod]
    public void WithoutExtensions_TheListsAreEmpty()
    {
        using Presentation presentation = FixtureRoundTrip.Load(SmartArtDecks.Build());
        SmartArtDiagram diagram = SmartArtDecks.Frames(presentation).Single().Diagram;

        // The link to the drawing is in the extension list of the data model, but it belongs to the save.
        Assert.IsEmpty(diagram.Data.Extensions);
        Assert.IsTrue(diagram.Data.Points.All(static point => point.Extensions.Count == 0) && diagram.Data.Connections.All(static connection => connection.Extensions.Count == 0));
        Assert.IsEmpty(diagram.Definitions!.Layout!.Extensions);
        Assert.IsTrue(diagram.Drawing!.Shapes.All(static shape => shape.Extensions.Count == 0));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "written from the model")]
    [DataRow(true, DisplayName = "after an edit of the data and the drawing")]
    public void EveryAnchor_IsWrittenBackUnchanged(bool isEdited)
    {
        byte[] input = Fixture();
        Dictionary<string, string[]> before = Extensions(input);
        using Presentation presentation = FixtureRoundTrip.Load(input);
        if (isEdited)
        {
            SmartArtDiagram diagram = SmartArtDecks.Frames(presentation).Single().Diagram;
            diagram.Drawing!.Shapes[0].Text!.SetText("Edited in the drawing");
            diagram.Data.Background.Fill = PowerSharp.Formatting.Fill.None;
        }

        byte[] output = isEdited
            ? FixtureRoundTrip.Save(presentation, new SaveOptions { Pptx = new Formats.Pptx.PptxSaveOptions { ForceRewrite = true, SmartArtDrawing = Formats.Pptx.SmartArtSavePolicy.KeepStale } })
            : SmartArtRoundTripTests.Save(presentation, forceRewrite: true);

        Dictionary<string, string[]> after = Extensions(output);
        Assert.HasCount(5, before);
        foreach ((string part, string[] expected) in before)
        {
            Assert.IsNotEmpty(expected);
            Assert.AreSequenceEqual(expected, after[part], part);

            // Character by character, when no declaration has to move.
            string[] complete = CompleteTexts(input, part);
            Assert.HasCount(expected.Length / 3, complete, part);
            Assert.AreSequenceEqual(complete, CompleteTexts(output, part), part);
        }

        // A second round trip has nothing left to change.
        using Presentation again = FixtureRoundTrip.Load(output);
        byte[] second = SmartArtRoundTripTests.Save(again, forceRewrite: true);
        foreach (string part in before.Keys)
        {
            Assert.AreEqual(FixtureRoundTrip.Part(output, Folder + part + ".xml"), FixtureRoundTrip.Part(second, Folder + part + ".xml"), part);
        }
    }

    [TestMethod]
    public void UnchangedParts_AreCopiedByteForByte()
    {
        byte[] input = Fixture();
        using Presentation presentation = FixtureRoundTrip.Load(input);
        byte[] output = FixtureRoundTrip.Save(presentation);

        foreach (string part in s_parts)
        {
            Assert.AreEqual(FixtureRoundTrip.Part(input, Folder + part + ".xml"), FixtureRoundTrip.Part(output, Folder + part + ".xml"), part);
        }
    }

    // Each extension that the fixture added, with the element that has it. A namespace declaration is no content: a writer may make it at another element.
    private static Dictionary<string, string[]> Extensions(byte[] package)
    {
        return s_parts.ToDictionary(static part => part, part => SmartArtDecks.Read(package, Folder + part + ".xml").Descendants(s_a + "ext")
            .Where(static ext => (string?)ext.Attribute("uri") is Known or Future or Complete)
            .Select(static ext =>
            {
                XElement owner = ext.Parent!.Parent!;
                var copy = new XElement(ext);
                copy.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
                return owner.Name.LocalName + " " + (string?)owner.Attribute("modelId") + " " + copy.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
            }).ToArray());
    }

    private static string[] CompleteTexts(byte[] package, string part)
    {
        return [.. System.Text.RegularExpressions.Regex.Matches(FixtureRoundTrip.Part(package, Folder + part + ".xml"), "<e:ext [^>]*uri=\"" + Complete + "\".*?</e:ext>", System.Text.RegularExpressions.RegexOptions.CultureInvariant).Select(static match => match.Value)];
    }

    private static void AssertListed(IReadOnlyList<ExtensionPayload> extensions, string anchor)
    {
        Assert.AreSequenceEqual(new[] { Known, Future, Complete }, extensions.Select(static extension => extension.Uri).ToArray(), anchor);
        ExtensionPayload future = extensions[1];
        Assert.AreEqual(Future, future.ToString());
        Assert.Contains("<f:later", future.Xml);

        // The text can be read by itself.
        var parsed = XElement.Parse(future.Xml, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        Assert.AreEqual(s_a + "ext", parsed.Name, anchor);
        Assert.AreEqual(" kept  as it is ", parsed.Element(s_f + "later")!.Element(s_f + "text")!.Value, anchor);

        // The prefix t is only in the value of mc:Ignorable, so its declaration, which the file makes outside, is listed.
        Assert.AreSequenceEqual(new[] { new PreservedNamespace("t", "urn:test:token") }, extensions[0].Namespaces.Where(static declared => declared.Prefix == "t").ToArray(), anchor);
    }

    // A diagram with two extensions at each place that the schemas give an extension list.
    private static byte[] Fixture()
    {
        byte[] package = SmartArtDecks.Build();
        package = SmartArtDecks.Change(package, Folder + "data1.xml", static data =>
        {
            foreach (XElement item in data.Descendants(s_dgm + "pt").Concat(data.Descendants(s_dgm + "cxn")).ToArray())
            {
                Extend(item, s_dgm);
            }

            Extend(data, s_dgm);
        });
        package = SmartArtDecks.Change(package, Folder + "layout1.xml", static layout =>
        {
            Extend(layout.Element(s_dgm + "layoutNode")!, s_dgm);
            Extend(layout, s_dgm);
        });
        package = SmartArtDecks.Change(package, Folder + "colors1.xml", static colors => Extend(colors, s_dgm));
        package = SmartArtDecks.Change(package, Folder + "quickStyle1.xml", static style => Extend(style, s_dgm));
        return SmartArtDecks.Change(package, Folder + "drawing1.xml", static drawing =>
        {
            foreach (XElement shape in drawing.Descendants(s_dsp + "sp").ToArray())
            {
                Extend(shape, s_dsp);
            }
        });
    }

    private static void Extend(XElement owner, XNamespace list)
    {
        XElement? extensions = owner.Element(list + "extLst");
        if (extensions is null)
        {
            owner.Add(extensions = new XElement(list + "extLst"));
        }

        // The first names a prefix of the root in a value.
        XElement root = owner.AncestorsAndSelf().Last();
        root.SetAttributeValue(XNamespace.Xmlns + "t", "urn:test:token");
        extensions.Add(
            new XElement(s_a + "ext", new XAttribute("uri", Known), new XElement(s_a + "known", new XAttribute(XNamespace.Xmlns + "mc", s_mc.NamespaceName), new XAttribute(s_mc + "Ignorable", "t"))),
            new XElement(
                s_a + "ext",
                new XAttribute("uri", Future),
                new XElement(s_f + "later", new XAttribute(XNamespace.Xmlns + "f", s_f.NamespaceName), new XAttribute("b", "2"), new XAttribute("a", "1"), new XElement(s_f + "text", " kept  as it is "))),
            new XElement(
                s_a + "ext",
                new XAttribute(XNamespace.Xmlns + "e", s_a.NamespaceName),
                new XAttribute("uri", Complete),
                new XElement(s_f + "own", new XAttribute(XNamespace.Xmlns + "f", s_f.NamespaceName), new XAttribute("b", "2"), new XAttribute("a", "1"), "& kept")));
    }
}
