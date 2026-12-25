// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Pptx;

/// <summary>The definitions that PowerSharp saves for the built-in table styles are those of PowerPoint (FR-TBL-060, FR-TBL-064). The deck is described in corpus/tables/builtin-styles.</summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("FR-TBL-060")]
[Requirement("FR-TBL-064")]
public sealed class BuiltInTableStyleConformanceTests
{
    private const string Deck = "team-authored/table-builtin-styles";

    [TestMethod]
    public void EveryDefinition_IsThatOfPowerPoint()
    {
        CorpusFile? file = Corpus.Query("format:pptx and not malformed").FirstOrDefault(static candidate => candidate.Id == Deck);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck " + Deck + " is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        foreach (BuiltInTableStyle style in Enum.GetValues<BuiltInTableStyle>())
        {
            _ = slide.Shapes.Shapes.AddTable(1, 1, style);
        }

        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        Dictionary<string, XElement> expected = Styles(new MemoryStream(file.ReadAllBytes()));
        Dictionary<string, XElement> actual = Styles(saved);

        Assert.HasCount(74, expected);
        CollectionAssert.AreEquivalent(expected.Keys, actual.Keys);
        foreach ((string id, XElement style) in expected)
        {
            Assert.IsTrue(XNode.DeepEquals(style, actual[id]), style + "\n\n" + actual[id]);
        }
    }

    private static Dictionary<string, XElement> Styles(Stream package)
    {
        package.Position = 0;
        using var zip = new ZipArchive(package, ZipArchiveMode.Read);
        using Stream part = zip.GetEntry("ppt/tableStyles.xml")!.Open();
        return XElement.Load(part).Elements().Select(Plain).ToDictionary(static style => style.Attribute("styleId")!.Value, StringComparer.Ordinal);
    }

    // Without namespace declarations and with the attributes in one order.
    private static XElement Plain(XElement element)
    {
        return new XElement(
            element.Name,
            element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).OrderBy(static attribute => attribute.Name.LocalName, StringComparer.Ordinal),
            element.Elements().Select(Plain));
    }
}
