// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Import.Pdf.Tests.Fixtures.TaggedFile;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Text;

/// <summary>Tests of the language of text (T31.21.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-109")]
[Requirement("SR-IMP-013")]
public sealed class LanguageTagsTests
{
    private static string Language(string content, TagNode tree, string catalog = "/Lang (en-US)")
    {
        using var presentation = Presentation.Create();
        var shape = (AutoShape)ImportFile(presentation, Create(content, tree, string.Empty, catalog)).Slides[0].Shapes.Shapes.Single();
        return string.Join(' ', shape.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Runs).Select(static run => run.Properties.Language ?? "-"));
    }

    [TestMethod]
    [DataRow("", "", "", "en-US")]
    [DataRow("/Lang (de)", "", "", "de")]
    [DataRow("/Lang (de)", "/Lang (fr-CA)", "", "fr-CA")]
    [DataRow("/Lang (de)", "/Lang (fr-CA)", "/Lang (it)", "it")]
    [DataRow("/Lang (de)", "/Lang (not a tag)", "", "de")]
    [DataRow("/Lang (de)", "/Lang (x)", "/Lang (12-de)", "de")]
    [DataRow("/Lang (de)", "/Lang ()", "", "-")]
    public void TheNearestValidStatement_Counts(string outer, string inner, string sequence, string expected)
    {
        TagNode tree = E("Sect", E("P", 0) with { Entries = inner }) with { Entries = outer };
        Assert.AreEqual(expected, Language(Show(0, 10, 200, "text", more: sequence), tree));
    }

    [TestMethod]
    public void SequencesInsideAndOutsideOfTheElement_AreToldApart()
    {
        string content = "/Span << /Lang (sv) >> BDC " + Show(0, 10, 200, "one").Replace("BT", "/Span << /Lang (da) >> BDC BT", System.StringComparison.Ordinal) + "EMC EMC ";
        Assert.AreEqual("da", Language(content, E("P", 0) with { Entries = "/Lang (de)" }));
        content = "/Span << /Lang (sv) >> BDC " + Show(0, 10, 200, "one") + "EMC ";
        Assert.AreEqual("de", Language(content, E("P", 0) with { Entries = "/Lang (de)" }));
        Assert.AreEqual("sv", Language(content, E("P", 0)));
    }

    [TestMethod]
    [DataRow("en", "en")]
    [DataRow(" zh-Hant-TW ", "zh-Hant-TW")]
    [DataRow("", "")]
    [DataRow(null, null)]
    [DataRow("e", null)]
    [DataRow("en_US", null)]
    [DataRow("en--US", null)]
    [DataRow("en-toolongpart", null)]
    [DataRow("aa-bbbbbbbb-cccccccc-dddddddd-eeeeeeee", null)]
    public void Tags_AreChecked(string? value, string? expected)
    {
        Assert.AreEqual(expected, LanguageTag.Check(value));
    }
}
