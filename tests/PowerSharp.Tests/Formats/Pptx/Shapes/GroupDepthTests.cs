// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of a slide with 40 groups inside each other (T09.09.05, FR-SHP-206, FR-SHP-302), loaded as a package. The default limit is 64 levels, the Untrusted preset has the 32 levels of spec 09 section 8. Both
/// write the slide as it was.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-206")]
[Requirement("FR-SHP-302")]
public sealed class GroupDepthTests
{
    private const int Levels = 40;

    [TestMethod]
    public void TheDefaultLimit_ModelsAllGroups_AndTheSlideIsWrittenAsItWas()
    {
        AssertRoundTrip(new ResourceLimits(), modeled: Levels, reported: false);
    }

    [TestMethod]
    public void TheUntrustedLimit_KeepsTheRestAsXmlOfTheDeepestGroup_AndTheSlideIsWrittenAsItWas()
    {
        AssertRoundTrip(ResourceLimits.Untrusted, modeled: 32, reported: true);
    }

    // Every level has a shape behind and in front of the next group, so that a wrong place shows.
    private static string Nested()
    {
        string content = Sp(1000);
        for (int level = Levels; level >= 1; level--)
        {
            string id = (level + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            content = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"" + id + "\" name=\"Level " + level + "\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"10\" cy=\"10\"/>"
                + "<a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"10\" cy=\"10\"/></a:xfrm></p:grpSpPr>" + Sp(100 + level) + content + Sp(200 + level) + "</p:grpSp>";
        }

        return content;
    }

    private static string Sp(int id)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id + "\" name=\"S" + id + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
    }

    private static void AssertRoundTrip(ResourceLimits limits, int modeled, bool reported)
    {
        var sink = new CollectingDiagnosticsSink();
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(Nested()), new LoadOptions { Limits = limits, Diagnostics = new DiagnosticsOptions { Sink = sink } });
        SlideBase page = PageRoundTrip.PagesOf(deck).Select(static p => p.Key).OfType<Slide>().First();

        var deepest = (GroupShape)page.Shapes.Shapes.Single();
        int depth = 1;
        while (deepest.Shapes.OfType<GroupShape>().SingleOrDefault() is { } inner)
        {
            deepest = inner;
            depth++;
        }

        Assert.AreEqual(modeled, depth);
        Assert.AreEqual(reported ? 1 : 0, sink.Diagnostics.Count(static d => d.Code.Value == "PS0911"));
        PreservedPayload[] opaque = [.. deepest.Preserved.Where(static p => p.LocalName == "grpSp")];
        Assert.HasCount(reported ? 1 : 0, opaque);
        if (reported)
        {
            Assert.Contains("name=\"Level 33\"", opaque[0].Text!);
            Assert.Contains("name=\"Level 40\"", opaque[0].Text!);
        }

        byte[] written = PageRoundTrip.Write(page, out RelationshipCollection relationships);
        string[] differences = [.. PageRoundTrip.Compare(PageRoundTrip.ReadSource(page), relationships, XElement.Load(new MemoryStream(written)), relationships)];
        Assert.IsEmpty(differences, string.Join("\n", differences));
    }
}
