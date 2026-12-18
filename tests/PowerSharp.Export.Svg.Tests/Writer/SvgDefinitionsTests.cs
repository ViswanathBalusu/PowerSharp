// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of the definitions registry (T29.01.03, FR-SVG-013, FR-SVG-014, FR-SVG-032): structural interning, numbering per kind in first-use
/// order, the ID prefix, and the placement of <c>&lt;defs&gt;</c> after <c>&lt;title&gt;</c> and <c>&lt;desc&gt;</c> and before the buffered body.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgDefinitionsTests
{
    private static SvgPageBuffer LinearGradient(string endColor = "#00f", double x2 = 1d)
    {
        return new SvgPageBuffer()
            .StartElement("linearGradient").Attribute("x1", 0d).Attribute("x2", x2)
            .StartElement("stop").Attribute("offset", 0d).Attribute("stop-color", "#f00").EndElement()
            .StartElement("stop").Attribute("offset", 1d).Attribute("stop-color", endColor).EndElement()
            .EndElement();
    }

    private static SvgPageBuffer Radial()
    {
        return new SvgPageBuffer().StartElement("radialGradient").Attribute("r", 0.5).EndElement();
    }

    private static string Defs(SvgDefinitions definitions)
    {
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg");
            definitions.WriteTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        return text.ToString();
    }

    // ------------------------------------------------------------------ IDs (FR-SVG-014)

    [TestMethod]
    [Requirement("FR-SVG-014")]
    public void EveryKind_HasItsTwoLetterCode_AndIsNumberedFromOne()
    {
        (SvgDefinitionKind Kind, string Code)[] expected =
        [
            (SvgDefinitionKind.LinearGradient, "lg"),
            (SvgDefinitionKind.RadialGradient, "rg"),
            (SvgDefinitionKind.Pattern, "pt"),
            (SvgDefinitionKind.ClipPath, "cp"),
            (SvgDefinitionKind.Mask, "mk"),
            (SvgDefinitionKind.Filter, "fl"),
            (SvgDefinitionKind.Image, "im"),
            (SvgDefinitionKind.SharedSubList, "sy"),
            (SvgDefinitionKind.Glyph, "gl"),
        ];
        Assert.HasCount(expected.Length, Enum.GetValues<SvgDefinitionKind>());

        var definitions = new SvgDefinitions();
        foreach ((SvgDefinitionKind kind, string code) in expected)
        {
            Assert.AreEqual(code, SvgDefinitions.GetCode(kind));
            string id = definitions.GetOrAdd(kind, new SvgPageBuffer().StartElement("g").Attribute("data-kind", code).EndElement());
            Assert.AreEqual(code + "1", id);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-014")]
    public void Numbers_CountPerKind_InTheOrderOfFirstUse()
    {
        var definitions = new SvgDefinitions();

        string a = definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient("#00f"));
        string b = definitions.GetOrAdd(SvgDefinitionKind.RadialGradient, Radial());
        string c = definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient("#0f0"));
        string d = definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient("#ff0"));

        string[] expectedIds = ["lg1", "rg1", "lg2", "lg3"];
        CollectionAssert.AreEqual(expectedIds, new[] { a, b, c, d });
        Assert.AreEqual(4, definitions.Count);
    }

    [TestMethod]
    [Requirement("FR-SVG-014")]
    public void ThePrefix_StartsEveryGeneratedId()
    {
        var definitions = new SvgDefinitions("deck_1-");

        Assert.AreEqual("deck_1-lg1", definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient()));
        Assert.AreEqual("deck_1-cp1", definitions.GetOrAdd(SvgDefinitionKind.ClipPath, new SvgPageBuffer().StartElement("clipPath").EndElement()));
        Assert.AreEqual("deck_1-", definitions.IdPrefix);
        Assert.Contains("<linearGradient id=\"deck_1-lg1\"", Defs(definitions));
    }

    [TestMethod]
    [Requirement("FR-SVG-014")]
    public void PrefixRule_IsAnEmptyTextOrALetterAndUpToThirtyOneLettersDigitsUnderscoresOrHyphens()
    {
        string[] valid = ["", "a", "Z", "s-", "a_b-9", "a" + new string('b', 31)];
        string[] invalid = ["1a", "-a", "_a", "a b", "a.b", "a:b", "\u00E4", "a" + new string('b', 32), "a/"];

        foreach (string prefix in valid)
        {
            Assert.IsTrue(SvgDefinitions.IsValidPrefix(prefix), prefix);
            Assert.AreEqual(prefix, new SvgDefinitions(prefix).IdPrefix);
        }

        foreach (string prefix in invalid)
        {
            Assert.IsFalse(SvgDefinitions.IsValidPrefix(prefix), prefix);
            _ = Assert.ThrowsExactly<ArgumentException>(() => new SvgDefinitions(prefix));
        }
    }

    // ------------------------------------------------------------------ interning (FR-SVG-032)

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void StructurallyEqualDefinitions_AreDefinedOnce_AndShareTheirId()
    {
        var definitions = new SvgDefinitions();

        string first = definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient());
        string again = definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient());

        Assert.AreEqual("lg1", first);
        Assert.AreEqual(first, again);
        Assert.AreEqual(1, definitions.Count);
        Assert.AreEqual(1, XDocument.Parse(Defs(definitions)).Descendants().Count(static e => e.Name.LocalName == "linearGradient"));
    }

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void DefinitionsThatDifferInAnyCall_AreDefinedSeparately()
    {
        var definitions = new SvgDefinitions();
        string baseline = definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient());

        string[] others =
        [
            definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient(endColor: "#00e")),
            definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient(x2: 0.5)),
            definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, new SvgPageBuffer().StartElement("linearGradient").Attribute("x1", 0d).Attribute("x2", 1d).EndElement()),
            definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, new SvgPageBuffer().StartElement("linearGradient").Attribute("x2", 1d).Attribute("x1", 0d).EndElement()),
            definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, new SvgPageBuffer().StartElement("linearGradient").Text("x").EndElement()),
        ];

        Assert.AreEqual("lg1", baseline);
        string[] expectedIds = ["lg2", "lg3", "lg4", "lg5", "lg6"];
        CollectionAssert.AreEqual(expectedIds, others);
    }

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void TheSameMarkupOfTwoKinds_IsKeptSeparate()
    {
        var definitions = new SvgDefinitions();

        string clip = definitions.GetOrAdd(SvgDefinitionKind.ClipPath, new SvgPageBuffer().StartElement("g").Attribute("a", "1").EndElement());
        string mask = definitions.GetOrAdd(SvgDefinitionKind.Mask, new SvgPageBuffer().StartElement("g").Attribute("a", "1").EndElement());

        Assert.AreEqual("cp1", clip);
        Assert.AreEqual("mk1", mask);
        Assert.AreEqual(2, definitions.Count);
    }

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void ValuesAreComparedAfterFormatting_SoEqualNumbersAreEqualDefinitions()
    {
        var definitions = new SvgDefinitions();

        string a = definitions.GetOrAdd(SvgDefinitionKind.RadialGradient, new SvgPageBuffer(coordinateDecimals: 2).StartElement("radialGradient").Attribute("r", 0.5).EndElement());
        string b = definitions.GetOrAdd(SvgDefinitionKind.RadialGradient, new SvgPageBuffer(coordinateDecimals: 2).StartElement("radialGradient").Attribute("r", 0.5000001).EndElement());

        Assert.AreEqual(a, b, "Both write r=\"0.5\".");
    }

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void OuterDefinitionsThatUseTheSameInnerOne_AreEqual_AndTheInnerOneComesFirst()
    {
        var definitions = new SvgDefinitions();

        string inner = definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient());
        string pattern = definitions.GetOrAdd(SvgDefinitionKind.Pattern, new SvgPageBuffer().StartElement("pattern").StartElement("rect").Attribute("fill", "url(#" + inner + ")").EndElement().EndElement());
        string innerAgain = definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient());
        string patternAgain = definitions.GetOrAdd(SvgDefinitionKind.Pattern, new SvgPageBuffer().StartElement("pattern").StartElement("rect").Attribute("fill", "url(#" + innerAgain + ")").EndElement().EndElement());

        Assert.AreEqual("lg1", inner);
        Assert.AreEqual("pt1", pattern);
        Assert.AreEqual(pattern, patternAgain);
        string defs = Defs(definitions);
        Assert.IsLessThan(defs.IndexOf("<pattern", StringComparison.Ordinal), defs.IndexOf("<linearGradient", StringComparison.Ordinal));
        Assert.Contains("fill=\"url(#lg1)\"", defs);
    }

    // ------------------------------------------------------------------ output (FR-SVG-013)

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void WriteTo_WritesOneDefsElement_WithTheDefinitionsInFirstUseOrderAndTheirIdsFirst()
    {
        var definitions = new SvgDefinitions();
        _ = definitions.GetOrAdd(SvgDefinitionKind.RadialGradient, Radial());
        _ = definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient());
        _ = definitions.GetOrAdd(SvgDefinitionKind.RadialGradient, Radial());
        _ = definitions.GetOrAdd(SvgDefinitionKind.ClipPath, new SvgPageBuffer().StartElement("clipPath").StartElement("rect").Attribute("width", 10).EndElement().EndElement());

        Assert.AreEqual(
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><defs>"
            + "<radialGradient id=\"rg1\" r=\"0.5\" />"
            + "<linearGradient id=\"lg1\" x1=\"0\" x2=\"1\"><stop offset=\"0\" stop-color=\"#f00\" /><stop offset=\"1\" stop-color=\"#00f\" /></linearGradient>"
            + "<clipPath id=\"cp1\"><rect width=\"10\" /></clipPath>"
            + "</defs></svg>",
            Defs(definitions));
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void WriteTo_WithoutDefinitions_WritesNothing()
    {
        Assert.AreEqual("<svg xmlns=\"http://www.w3.org/2000/svg\" />", Defs(new SvgDefinitions()));
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void TitleDescAndDefs_PrecedeTheBufferedBody_EvenThoughTheBodyWasRecordedFirst()
    {
        var definitions = new SvgDefinitions("p");
        var body = new SvgPageBuffer();

        // The emitter walks the page once: the body is recorded as it goes and the definitions are found while it does.
        string clip = definitions.GetOrAdd(SvgDefinitionKind.ClipPath, new SvgPageBuffer().StartElement("clipPath").StartElement("rect").Attribute("width", 5).EndElement().EndElement());
        _ = body.StartElement("g").Attribute("clip-path", "url(#" + clip + ")");
        string gradient = definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient());
        _ = body.StartElement("rect").Attribute("fill", "url(#" + gradient + ")").EndElement().EndElement();

        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = SvgRootWriter.Start(writer, SvgProfile.Svg2, new SvgSizing(SvgUnit.Point), 100d, 50d);
            _ = writer.StartElement("title").Text("T").EndElement().StartElement("desc").Text("D").EndElement();
            definitions.WriteTo(writer);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        XElement root = XDocument.Parse(text.ToString()).Root!;
        string[] expectedOrder = ["title", "desc", "defs", "g"];
        CollectionAssert.AreEqual(expectedOrder, root.Elements().Select(static e => e.Name.LocalName).ToArray());
        Assert.AreEqual(1, root.Descendants().Count(static e => e.Name.LocalName == "defs"));
        Assert.AreEqual("url(#pcp1)", (string?)root.Elements().Last().Attribute("clip-path"));
        Assert.AreEqual("url(#plg1)", (string?)root.Elements().Last().Elements().Single().Attribute("fill"));
    }

    [TestMethod]
    [Requirement("FR-SVG-004")]
    public void TwoRuns_WriteTheSameBytes()
    {
        static string Run()
        {
            var definitions = new SvgDefinitions("x");
            _ = definitions.GetOrAdd(SvgDefinitionKind.Filter, new SvgPageBuffer().StartElement("filter").AttributeMatrix("transform", 1, 0, 0, 1, 0.5, 0.25).EndElement());
            _ = definitions.GetOrAdd(SvgDefinitionKind.LinearGradient, LinearGradient());
            _ = definitions.GetOrAdd(SvgDefinitionKind.Filter, new SvgPageBuffer().StartElement("filter").AttributeMatrix("transform", 1, 0, 0, 1, 0.5, 0.25).EndElement());
            return Defs(definitions);
        }

        Assert.AreEqual(Run(), Run());
    }

    // ------------------------------------------------------------------ misuse

    [TestMethod]
    [Requirement("FR-SVG-014")]
    public void ADefinitionWithAnIdOfItsOwn_IsRefused_BecauseTheIdIsGenerated()
    {
        var definitions = new SvgDefinitions();

        _ = Assert.ThrowsExactly<ArgumentException>(() => definitions.GetOrAdd(SvgDefinitionKind.Mask, new SvgPageBuffer().StartElement("mask").Attribute("x", 0d).Attribute("id", "mine").EndElement()));
        Assert.AreEqual(0, definitions.Count);

        // An id on an inner element is the business of its author.
        Assert.AreEqual("mk1", definitions.GetOrAdd(SvgDefinitionKind.Mask, new SvgPageBuffer().StartElement("mask").StartElement("rect").Attribute("id", "inner").EndElement().EndElement()));
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void ContentThatIsNotOneClosedElement_IsRefused()
    {
        var definitions = new SvgDefinitions();

        _ = Assert.ThrowsExactly<ArgumentException>(() => definitions.GetOrAdd(SvgDefinitionKind.Glyph, new SvgPageBuffer()));
        _ = Assert.ThrowsExactly<ArgumentException>(() => definitions.GetOrAdd(SvgDefinitionKind.Glyph, new SvgPageBuffer().StartElement("path").EndElement().StartElement("path").EndElement()));
        _ = Assert.ThrowsExactly<ArgumentException>(() => definitions.GetOrAdd(SvgDefinitionKind.Glyph, new SvgPageBuffer().Text("loose")));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => definitions.GetOrAdd(SvgDefinitionKind.Glyph, new SvgPageBuffer().StartElement("path")));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => definitions.GetOrAdd(SvgDefinitionKind.Glyph, null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => definitions.GetOrAdd((SvgDefinitionKind)42, new SvgPageBuffer().StartElement("path").EndElement()));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgDefinitions.GetCode((SvgDefinitionKind)(-1)));
        Assert.AreEqual(0, definitions.Count);
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void AddedContent_IsSealed_SoItCannotChangeAfterwards()
    {
        var definitions = new SvgDefinitions();
        SvgPageBuffer content = Radial();

        _ = definitions.GetOrAdd(SvgDefinitionKind.RadialGradient, content);

        Assert.IsTrue(content.IsSealed);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => content.StartElement("x"));
    }
}
