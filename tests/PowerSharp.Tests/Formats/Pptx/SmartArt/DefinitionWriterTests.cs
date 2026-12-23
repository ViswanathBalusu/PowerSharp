// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives.Colors;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-SMA-050")]
[Requirement("SR-SMA-080")]
[Requirement("SR-SMA-090")]
[Requirement("SR-SMA-120")]
public sealed class DefinitionWriterTests
{
    private const string DiagramTag = "ct:application/vnd.openxmlformats-officedocument.drawingml.diagramLayout+xml";

    private static readonly string[] s_kinds = ["layoutDef", "colorsDef", "styleDef"];

    [TestMethod]
    public void NewDefinitions_AreWrittenInSchemaOrder()
    {
        var layout = new LayoutDefinition(new LayoutNode
        {
            Name = "row",
            Children =
            [
                new AlgorithmElement { Type = AlgorithmType.Linear, Parameters = [new AlgorithmParameter(ParameterId.LinearDirection, "fromR")] },
                new ShapeElement(),
                new ConstraintListElement { Constraints = [new Constraint(ConstraintType.Width, ConstraintRelationship.Child, "box", Factor: 0.5)] },
                new RuleListElement { Rules = [new Rule(ConstraintType.PrimaryFontSize, Value: 5)] },
            ],
        })
        {
            UniqueId = "urn:test:row",
            Titles = [new LocalizedText(string.Empty, "Row")],
            Categories = [new DefinitionCategory("list", 400)],
            SampleData = new SampleDataModel { UseDefault = true },
        };
        Assert.AreEqual(
            DataModelWriterTests.Normalize(XElement.Parse(DefinitionXml.Root(
                "layoutDef",
                "<dgm:title val=\"Row\"/><dgm:catLst><dgm:cat type=\"list\" pri=\"400\"/></dgm:catLst><dgm:sampData useDef=\"1\"/><dgm:layoutNode name=\"row\"><dgm:alg type=\"lin\"><dgm:param type=\"linDir\" val=\"fromR\"/></dgm:alg><dgm:shape/>"
                + "<dgm:constrLst><dgm:constr type=\"w\" for=\"ch\" forName=\"box\" fact=\"0.5\"/></dgm:constrLst><dgm:ruleLst><dgm:rule type=\"primFontSz\" val=\"5\"/></dgm:ruleLst></dgm:layoutNode>",
                "uniqueId=\"urn:test:row\""))),
            DataModelWriterTests.Normalize(DefinitionXml.Write(layout, LayoutDefinitionWriter.Write)));

        var colors = new ColorsDefinition
        {
            Labels = [new ColorStyleLabel { Name = "node1", TextFill = new ColorList(ColorApplicationMethod.Repeat, HueDirection.Clockwise, [ColorSpec.FromScheme(SchemeColor.Light1)]) }],
        };
        Assert.AreEqual(
            DataModelWriterTests.Normalize(XElement.Parse(DefinitionXml.Root("colorsDef", "<dgm:styleLbl name=\"node1\"><dgm:txFillClrLst meth=\"repeat\"><a:schemeClr val=\"lt1\"/></dgm:txFillClrLst></dgm:styleLbl>"))),
            DataModelWriterTests.Normalize(DefinitionXml.Write(colors, ColorsDefinitionWriter.Write)));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // It reads every deck of the corpus with a diagram, so it grows with it.
    public void EveryDefinitionOfTheCorpus_IsWrittenAsItWasRead()
    {
        int count = 0;
        foreach (CorpusFile file in Corpus.Query("format:pptx and not malformed").Where(static file => file.IsCached && file.HasTag(DiagramTag)))
        {
            foreach ((string name, XElement part) in ReadDefinitions(file))
            {
                Assert.AreEqual(
                    DataModelWriterTests.Normalize(part),
                    DataModelWriterTests.Normalize(DefinitionXml.RoundTrip(part.ToString(System.Xml.Linq.SaveOptions.DisableFormatting))),
                    file.Id + name);
                count++;
            }
        }

        if (count == 0)
        {
            Assert.Inconclusive("The corpus has no deck with a diagram here.");
        }
    }

    private static List<(string Name, XElement Part)> ReadDefinitions(CorpusFile file)
    {
        var parts = new List<(string, XElement)>();
        using var archive = new ZipArchive(new MemoryStream(file.ReadAllBytes()));
        foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.FullName.Contains("/diagrams/", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using Stream content = entry.Open();
            var part = XElement.Load(content);
            if (part.Name.NamespaceName == SmartArtDeck.Dgm && s_kinds.Contains(part.Name.LocalName))
            {
                parts.Add((entry.FullName, part));
            }
        }

        return parts;
    }
}
