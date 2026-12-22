// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Conformance.DocumentModel;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.SmartArt;

/// <summary>What PowerPoint writes in drawing parts (docs/smartart/engine-notes.md, T18.06.05), read from every team-authored deck of PowerPoint that has one, and that a drawing of PowerSharp has the same form.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-SMA-107")]
[Requirement("SR-SMA-126")]
public sealed class DrawingConventionTests
{
    private static readonly XNamespace s_dsp = "http://schemas.microsoft.com/office/drawing/2008/diagram";
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    [TestMethod]
    [DataRow("smartart:row")]
    [DataRow("smartart:position")]
    [DataRow("smartart:pictures")]
    public void DrawingsOfPowerPoint_HaveTheRecordedForm(string tag)
    {
        foreach (CorpusFile deck in FixtureRoundTrip.PowerPointFixtures(tag))
        {
            CheckDrawings(deck.ReadAllBytes(), deck.Id);
        }
    }

    [TestMethod]
    [DataRow("smartart:row")]
    [DataRow("smartart:pictures")]
    public void WrittenDrawing_HasTheRecordedForm(string tag)
    {
        CorpusFile deck = FixtureRoundTrip.PowerPointFixtures(tag)[0];
        using Presentation presentation = FixtureRoundTrip.Load(deck.ReadAllBytes());
        SmartArtFrame frame = presentation.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single();
        frame.Diagram.Drawing!.Shapes.First(static shape => shape.Text is not null).Text!.SetText("Edited");
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);

        Assert.Contains("Edited", CheckDrawings(output.ToArray(), deck.Id));
    }

    private static string CheckDrawings(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package));
        ZipArchiveEntry[] parts = [.. zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/diagrams/drawing", StringComparison.Ordinal))];
        Assert.IsNotEmpty(parts, name);
        string text = string.Empty;
        foreach (ZipArchiveEntry part in parts)
        {
            using Stream content = part.Open();
            var drawing = XElement.Load(content);
            text += drawing.Value;

            // The header of the group, and no group inside.
            XElement tree = drawing.Elements().Single();
            Assert.AreEqual((s_dsp + "drawing", s_dsp + "spTree"), (drawing.Name, tree.Name), name);
            Assert.AreEqual("cNvPr id=0 name=,cNvGrpSpPr", Describe(tree.Elements().First()), name);
            Assert.IsTrue(tree.Element(s_dsp + "grpSpPr") is { HasElements: false } properties && properties.Attributes().All(static attribute => attribute.IsNamespaceDeclaration), name);
            Assert.IsTrue(tree.Elements().Skip(2).All(static element => element.Name == s_dsp + "sp"), name);

            foreach (XElement shape in tree.Elements(s_dsp + "sp"))
            {
                Assert.IsTrue(Guid.TryParseExact(shape.Attribute("modelId")!.Value, "B", out _), name);
                Assert.AreEqual("cNvPr id=0 name=,cNvSpPr", Describe(shape.Elements().First()), name);
                string children = string.Join(' ', shape.Elements().Select(static element => element.Name.LocalName));
                Assert.Contains(children, (string[])["nvSpPr spPr style", "nvSpPr spPr style txBody txXfrm"], name);
            }

            // No extension anywhere, and images by plain relationships of the drawing part.
            Assert.IsEmpty(drawing.Descendants().Where(static element => element.Name.LocalName is "extLst"), name);
            Assert.IsTrue(drawing.Descendants(s_a + "blip").All(static blip => blip.Attribute(s_r + "embed") is not null), name);
        }

        return text;
    }

    private static string Describe(XElement element)
    {
        return string.Join(',', element.Elements().Select(static child => string.Join(' ', child.Attributes().Select(static attribute => attribute.Name.LocalName + "=" + attribute.Value).Prepend(child.Name.LocalName))));
    }
}
