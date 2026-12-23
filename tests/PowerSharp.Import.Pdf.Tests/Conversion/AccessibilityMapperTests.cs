// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Import.Pdf.Tests.Fixtures.TaggedFile;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of decorative graphics and alt texts (T31.21.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-302")]
[Requirement("SR-IMP-020")]
public sealed class AccessibilityMapperTests
{
    private const string Image = "q 20 0 0 20 10 10 cm BI /W 1 /H 1 /CS /G /BPC 8 ID a EI Q ";
    private const string Rectangle = "1 0 0 rg 50 50 20 30 re f ";
    private const string Triangle = "0 1 0 rg 90 50 m 120 50 l 100 90 l f ";
    private const string Line = "0 0 1 RG 5 200 m 90 200 l S ";

    private static string Describe(string content, TagNode tree)
    {
        using var presentation = Presentation.Create();
        return string.Join('|', ImportFile(presentation, Create(content, tree)).Slides[0].Shapes.Shapes
            .Select(static shape => $"{shape.Name.Split(' ')[0]}:{(shape.IsDecorative ? "decorative" : shape.AltText ?? "-")}"));
    }

    private static string Marked(int mark, string content, string more = "")
    {
        return $"/Figure << /MCID {mark} {more} >> BDC {content}EMC ";
    }

    [TestMethod]
    public void UntaggedLinesAndRectangles_AreDecorative()
    {
        Assert.AreEqual("Rectangle:decorative|Freeform:-|Straight:decorative|Picture:-", Describe(Rectangle + Triangle + Line + Image, E("Document")));
    }

    [TestMethod]
    public void Artifacts_AreDecorative()
    {
        Assert.AreEqual("Freeform:decorative|Picture:decorative", Describe($"/Artifact BMC {Triangle}{Image}EMC", E("Document")));
        Assert.AreEqual("Freeform:decorative", Describe(Marked(0, Triangle), E("Artifact", 0)));
    }

    [TestMethod]
    [DataRow("/Alt (a cat)", "", "a cat")]
    [DataRow("/ActualText (cat)", "", "cat")]
    [DataRow("/Alt (a cat) /ActualText (cat)", "", "a cat")]
    [DataRow("", "/Alt (inline)", "inline")]
    [DataRow("/Alt ( )", "", "-")]
    public void Figures_GiveTheirAltText(string element, string sequence, string expected)
    {
        Assert.AreEqual($"Picture:{expected}", Describe(Marked(0, Image, sequence), E("Document", E("Figure", 0) with { Entries = element })));
    }

    [TestMethod]
    public void TaggedRectangles_AreNotDecorative()
    {
        Assert.AreEqual("Rectangle:a bar", Describe(Marked(0, Rectangle), E("Figure", 0) with { Entries = "/Alt (a bar)" }));
    }

    [TestMethod]
    public void AnArtifactAndContentThatLookTheSame_AreNotJoined()
    {
        Assert.AreEqual("Freeform:decorative|Freeform:-", Describe($"/Artifact BMC {Triangle}EMC 0 0 1 rg 0 1 0 rg 190 50 m 220 50 l 200 90 l f ", E("Document")));
    }
}
