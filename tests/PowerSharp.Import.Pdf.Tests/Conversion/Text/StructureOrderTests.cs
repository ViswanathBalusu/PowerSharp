// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Import.Pdf.Tests.Fixtures.TaggedFile;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Text;

/// <summary>Tests of the order and the paragraphs that the structure gives (T31.21.02), and of lists that start anew.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-109")]
[Requirement("FR-IMP-313")]
public sealed class StructureOrderTests
{
    private static string ImportFile(byte[] file, bool usesStructure = true)
    {
        using var presentation = Presentation.Create();
        return Texts(TaggedFile.ImportFile(presentation, file, new PdfImportOptions { UseStructureTree = usesStructure }).Slides[0]);
    }

    // The bullet of each paragraph: its level, its character or number, and its text.
    private static string Lists(byte[] file)
    {
        using var presentation = Presentation.Create();
        return string.Join('|', TaggedFile.ImportFile(presentation, file).Slides[0].Shapes.Shapes.OfType<AutoShape>().Select(static shape => string.Join('/', shape.TextBody!.Paragraphs.Select(Describe))));

        static string Describe(Paragraph paragraph)
        {
            string bullet = paragraph.Properties.Bullet switch
            {
                Bullet.Character character => character.Char,
                Bullet.AutoNumber number => $"{number.Scheme}{number.StartAt}",
                _ => "-",
            };
            return $"{paragraph.Properties.Level ?? 0}{bullet} {string.Concat(paragraph.Runs.Select(static run => run.Text))}";
        }
    }

    [TestMethod]
    [DataRow(true, "right|left")]
    [DataRow(false, "left|right")]
    public void TheStructure_GivesTheOrder(bool usesStructure, string expected)
    {
        byte[] file = Create(Show(0, 10, 200, "left") + Show(1, 250, 200, "right"), E("Document", E("P", 1), E("P", 0)));
        Assert.AreEqual(expected, ImportFile(file, usesStructure));
    }

    [TestMethod]
    public void ContentWithoutElement_ComesLast()
    {
        byte[] file = Create(Show(null, 10, 280, "stray") + Show(0, 10, 100, "second") + Show(1, 10, 200, "first") + Show(9, 10, 20, "lost"), E("Document", E("P", 1), E("P", 0)));
        Assert.AreEqual("first|second|stray|lost", ImportFile(file));
    }

    [TestMethod]
    public void AParagraph_StaysOne()
    {
        // The space between the lines would separate them.
        const string Long = "a line that is long enough for all of it";
        byte[] file = Create(Show(0, 10, 200, Long) + Show(1, 10, 182, Long) + Show(2, 10, 170, Long), E("Document", new TagNode("P", [0, 1]), E("P", 2)));
        Assert.AreEqual($"{Long} {Long}/{Long}", ImportFile(file));
        Assert.AreNotEqual($"{Long} {Long}/{Long}", ImportFile(file, usesStructure: false));
    }

    [TestMethod]
    public void AnArtifactInAnElement_IsNoPartOfIt()
    {
        byte[] file = Create(Show(0, 10, 200, "one") + "/Artifact BMC " + Show(null, 10, 188, "page 7") + "EMC " + Show(1, 10, 100, "two"), E("Document", E("P", 0), E("P", 1)));
        Assert.AreEqual("one|two|page 7", ImportFile(file));
    }

    [TestMethod]
    public void ATitle_HasATextBoxOfItsOwn()
    {
        byte[] file = Create(Show(0, 10, 200, "title") + Show(1, 10, 188, "one") + Show(2, 10, 176, "two"), E("Document", E("H1", 0), E("P", 1), E("P", 2)));
        Assert.AreEqual("title|one/two", ImportFile(file));
    }

    [TestMethod]
    [Requirement("FR-IMP-315")]
    public void Lists_HaveTheLevelsOfTheirNesting()
    {
        // The dash is no certain bullet, and the inner list is not indented.
        string content = Show(0, 10, 200, "-") + Show(1, 40, 200, "one") + Show(2, 10, 188, "-") + Show(3, 40, 188, "inner") + Show(4, 10, 176, "-") + Show(5, 40, 176, "two");
        TagNode inner = E("L", E("LI", E("Lbl", 2), E("LBody", E("P", 3))));
        byte[] file = Create(content, E("L", E("LI", E("Lbl", 0), E("LBody", E("P", 1), inner)), E("LI", E("Lbl", 4), E("LBody", 5))));
        Assert.AreEqual("0- one/1- inner/0- two", Lists(file));
    }

    [TestMethod]
    [Requirement("FR-IMP-315")]
    [DataRow(true)]
    [DataRow(false)]
    public void AListThatStartsAnew_IsATextBoxOfItsOwn(bool isTagged)
    {
        string[] texts = ["1. one", "2. two", "1. three", "2. four"];
        string content = string.Concat(texts.Select((text, i) => Show(isTagged ? i : null, 10, 200 - (12 * i), text)));
        byte[] file = Create(content, isTagged ? E("Document", [.. texts.Select(static (_, i) => E("P", i))]) : E("Document"));
        Assert.AreEqual("0ArabicPeriod1 one/0ArabicPeriod1 two|0ArabicPeriod1 three/0ArabicPeriod1 four", Lists(file));
    }

    [TestMethod]
    public void ElementsNestedDeeply_AreReadInOrder()
    {
        const int Count = 200;
        TagNode tree = E("P", 0);
        for (int i = 1; i <= Count; i++)
        {
            tree = E("Div", E("P", i), tree);
        }

        string content = string.Concat(Enumerable.Range(0, Count + 1).Select(static i => FormattableString.Invariant($"/P << /MCID {i} >> BDC BT /F 1 Tf {10 + (i % 10 * 30)} {290 - (i / 10 * 12)} Td (t{i}) Tj ET EMC ")));
        string[] texts = ImportFile(Create(content, tree)).Split('|', '/');
        CollectionAssert.AreEqual(Enumerable.Range(0, Count + 1).Reverse().Select(static i => $"t{i}").ToArray(), texts);
    }
}
