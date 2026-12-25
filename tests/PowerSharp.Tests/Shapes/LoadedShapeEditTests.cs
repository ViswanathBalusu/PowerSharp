// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests that grouping, ungrouping and moving shapes of a loaded deck lose nothing of them (T09.08.08, T09.09.01, T09.09.02): one shape of each kind of <see cref="ShapeCloneXmlTests.Kinds"/> goes into a group and
/// out again, and is written as it was read.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-208")]
[Requirement("FR-SHP-259")]
public sealed class LoadedShapeEditTests
{
    private const string Partner = "<p:sp><p:nvSpPr><p:cNvPr id=\"90\" name=\"Partner\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"5\" y=\"6\"/><a:ext cx=\"70\" cy=\"80\"/></a:xfrm></p:spPr></p:sp>";

    public static IEnumerable<object[]> KindNames => ShapeCloneXmlTests.Kinds.Keys.Select(static kind => new object[] { kind });

    private static XElement[] Write(SlideBase page, out RelationshipCollection relationships)
    {
        var part = XElement.Load(new MemoryStream(PageRoundTrip.Write(page, out relationships)));
        return [.. part.Descendants(XName.Get("spTree", NewShapeXml.P)).Single().Elements().Skip(2)];
    }

    [TestMethod]
    [DynamicData(nameof(KindNames))]
    public void AShapeThatWasGrouped_IsWrittenAsItWasRead_InTheGroupAndAfterwards(string kind)
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(ShapeCloneXmlTests.Kinds[kind] + Partner));
        SlideBase page = PageRoundTrip.PagesOf(deck).Select(static p => p.Key).OfType<Slide>().First();
        XElement before = Write(page, out RelationshipCollection first)[0];
        Shape shape = page.Shapes.Shapes[0];

        GroupShape group = page.Shapes.Group([shape, page.Shapes.Shapes[1]]);
        XElement inside = Write(page, out RelationshipCollection second).Single().Elements().Skip(2).First();
        string[] differences = [.. PageRoundTrip.Compare(before, first, inside, second)];
        Assert.IsEmpty(differences, "In the group: " + string.Join("\n", differences));

        _ = page.Shapes.Ungroup(group);
        XElement[] after = Write(page, out RelationshipCollection third);
        differences = [.. PageRoundTrip.Compare(before, first, after[0], third)];
        Assert.HasCount(2, after);
        Assert.IsEmpty(differences, "After ungrouping: " + string.Join("\n", differences));
    }
}
