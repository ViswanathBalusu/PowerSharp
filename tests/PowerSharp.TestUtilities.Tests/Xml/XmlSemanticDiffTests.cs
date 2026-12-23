// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Harness;

namespace PowerSharp.Testing.Tests.Xml;

/// <summary>T36.03.03 (TR-TST-001): for each normalization rule a pair that differs only by it and a pair with a real change next to it, then alignment, paths and limits.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TST-001")]
public sealed class XmlSemanticDiffTests
{
    private const string Namespaces = " xmlns:a='http://schemas.openxmlformats.org/drawingml/2006/main' xmlns:p='http://schemas.openxmlformats.org/presentationml/2006/main'"
        + " xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships' xmlns:mc='http://schemas.openxmlformats.org/markup-compatibility/2006'"
        + " xmlns:p14='http://schemas.microsoft.com/office/powerpoint/2010/main' xmlns:p15='http://schemas.microsoft.com/office/powerpoint/2012/main'";

    private static readonly XmlDiffOptions s_default = new(NormalizationProfile.Default);

    /// <summary>Gets or sets the context, for the measured time.</summary>
    public TestContext TestContext { get; set; } = null!;

    private static string Doc(string content, string attributes = "")
    {
        return "<p:sld" + Namespaces + attributes + ">" + content + "</p:sld>";
    }

    // The relationships of the two sides: rId1 and rId2 lead to the images 1 and 2 in the expected document and are exchanged in the actual one; rId9 is the first of two links.
    private static XmlDiffOptions WithRelationships()
    {
        return s_default with
        {
            ExpectedRelationships = static id => id switch { "rId1" => "image|/1.png", "rId2" => "image|/2.png", "rId9" => "link|x", _ => null },
            ActualRelationships = static id => id switch { "rId1" => "image|/2.png", "rId2" => "image|/1.png", "rId9" => "link|x", "rId7" => "link|y", _ => null },
        };
    }

    private static void AssertOnly(XmlDiffResult result, params string[] failures)
    {
        CollectionAssert.AreEqual(failures, result.Failures.Select(static d => d.Path + " " + d.Kind).ToArray(), result.ToString());
        Assert.AreEqual(failures.Length == 0, result.IsEquivalent);
    }

    // ---- one accepted and one rejected pair for each rule ------------------------------------------------------------------------------------

    /// <summary>Rule, expected document, a document that differs only by the rule, a document with a real change of the same sort, and the failures that must be reported for it.</summary>
    public static IEnumerable<(string Rule, string Expected, string Accepted, string Rejected, string Failures)> RulePairs()
    {
        const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        const string Ep = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";
        yield return (
            "NR-36-01",
            "<a:off xmlns:a='" + A + "' x='1' y='2'/>",
            "<off xmlns='" + A + "' x='1' y='2'/>",
            "<a:off xmlns:a='http://purl.oclc.org/ooxml/drawingml/main' x='1' y='2'/>",
            "/ RootElement");
        yield return ("NR-36-02", Doc("<a:off x='1' y='2'/>"), Doc("<a:off y='2' x='1'/>"), Doc("<a:off y='1' x='2'/>"), "/p:sld/a:off@x AttributeValue;/p:sld/a:off@y AttributeValue");
        yield return ("NR-36-03", Doc("<p:ph type='obj' idx='4'/>"), Doc("<p:ph idx='4' sz='full'/>"), Doc("<p:ph idx='4' sz='half'/>"), "/p:sld/p:ph@sz UnexpectedAttribute");
        yield return ("NR-36-04", Doc("<a:blur rad='10' grow='1'/>"), Doc("<a:blur rad='+010' grow='true'/>"), Doc("<a:blur rad='+011' grow='true'/>"), "/p:sld/a:blur@rad AttributeValue");
        yield return ("NR-36-05", Doc("<a:blip r:embed='rId1'/>"), Doc("<a:blip r:embed='rId2'/>"), Doc("<a:blip r:embed='rId1'/>"), "/p:sld/a:blip@r:embed AttributeValue");
        yield return (
            "NR-36-06",
            "<Properties xmlns='" + Ep + "'><Words>3</Words><Slides>1</Slides></Properties>",
            "<Properties xmlns='" + Ep + "'><Slides>1</Slides><Words>3</Words></Properties>",
            "<Properties xmlns='" + Ep + "'><Slides>1</Slides><Words>4</Words></Properties>",
            "/ep:Properties/ep:Words/text() Text");
        yield return (
            "NR-36-07",
            Doc(string.Empty, " mc:Ignorable='p14 p15'"),
            Doc(string.Empty, " mc:Ignorable='q p14' xmlns:q='http://schemas.microsoft.com/office/powerpoint/2012/main'"),
            Doc(string.Empty, " mc:Ignorable='p14'"),
            "/p:sld@mc:Ignorable AttributeValue");
        yield return ("NR-36-08", Doc("<a:p><a:r><a:t> </a:t></a:r></a:p>"), Doc("\n <a:p>\n  <a:r><a:t> </a:t></a:r></a:p>\n"), Doc("\n<a:p><a:r><a:t>  </a:t></a:r></a:p>"), "/p:sld/a:p/a:r/a:t/text() Text");
        yield return (
            "NR-36-09",
            "<?xml version='1.0' encoding='UTF-8' standalone='yes'?><a:t xmlns:a='" + A + "'>text<!--x--></a:t>",
            "<a:t xmlns:a='" + A + "'>te<?y z?>xt</a:t>",
            "<a:t xmlns:a='" + A + "'>te<?y z?>x</a:t>",
            "/a:t/text() Text");
        yield return ("NR-36-13", Doc("<a:lumMod val='33.33349%'/>"), Doc("<a:lumMod val='33.333%'/>"), Doc("<a:lumMod val='33.334%'/>"), "/p:sld/a:lumMod@val AttributeValue");
    }

    [TestMethod]
    [DynamicData(nameof(RulePairs))]
    [Requirement("FR-TST-092")]
    public void Compare_PairOfEachRule_IsAcceptedByThatRuleOnly(string rule, string expected, string accepted, string rejected, string failures)
    {
        XmlDiffOptions options = WithRelationships();

        XmlDiffResult result = XmlSemanticDiff.Compare(expected, accepted, options);
        AssertOnly(result);
        Assert.IsTrue(result.AcceptedCounts.ContainsKey(rule), "The accepted difference is listed with its rule: " + result);
        Assert.IsTrue(result.Accepted.Any(d => d.AcceptedByRule == rule));

        XmlDiffResult strict = XmlSemanticDiff.Compare(expected, accepted, options with { Profile = NormalizationProfile.Default.Without(rule) });
        Assert.IsFalse(strict.IsEquivalent, "Without the rule the same difference is a failure.");

        AssertOnly(XmlSemanticDiff.Compare(expected, rejected, options), failures.Split(';'));
    }

    [TestMethod]
    public void RulePairs_CoverEveryRuleThatConcernsXml()
    {
        // The other rules concern the package and have their pairs in PowerSharp.Conformance.Tests.
        string[] rules = [.. RulePairs().Select(static p => p.Rule), "NR-36-10", "NR-36-11", "NR-36-12"];
        CollectionAssert.AreEquivalent(NormalizationProfile.Default.Rules.Where(static r => r.Chapter == 36).Select(static r => r.Id).ToArray(), rules);
    }

    // ---- what the rules must not hide -------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("<p:ph type='title'/>", "<p:ph/>", "/p:sld/p:ph@type MissingAttribute", DisplayName = "NR-36-03: a value that is not the default")]
    [DataRow("<a:rPr cap='none'/>", "<a:rPr/>", "/p:sld/a:rPr@cap MissingAttribute", DisplayName = "NR-36-03: an inherited attribute")]
    [DataRow("<p:cNvPr id='1' name='x' descr=''/>", "<p:cNvPr id='1' name='x'/>", "/p:sld/p:cNvPr@descr MissingAttribute", DisplayName = "NR-36-03: an empty alternative text")]
    [DataRow("<a:ln w='9525'/>", "<a:ln/>", "/p:sld/a:ln@w MissingAttribute", DisplayName = "NR-36-03: an attribute without a listed default")]
    [DataRow("<a:ext uri='{aa}'/>", "<a:ext uri='{AA}'/>", "/p:sld/a:ext@uri AttributeValue", DisplayName = "NR-36-04: case of an untyped value")]
    [DataRow("<a:off x='914400' y='0'/>", "<a:off x='1in' y='0'/>", "/p:sld/a:off@x AttributeValue", DisplayName = "NR-36-04: a measure in another unit")]
    [DataRow("<a:t>1</a:t>", "<a:t>01</a:t>", "/p:sld/a:t/text() Text", DisplayName = "NR-36-04: a number in a text")]
    [DataRow("<a:effectLst><a:glow/><a:softEdge rad='1'/></a:effectLst>", "<a:effectLst><a:softEdge rad='1'/><a:glow/></a:effectLst>", "/p:sld/a:effectLst/a:glow ChildOrder", DisplayName = "NR-36-06: order in a sequence")]
    [DataRow("<a:p><a:r><a:t>a </a:t></a:r></a:p>", "<a:p><a:r><a:t>a</a:t></a:r></a:p>", "/p:sld/a:p/a:r/a:t/text() Text", DisplayName = "NR-36-08: a trailing space of a text")]
    [DataRow("<a:p><a:r><a:t> </a:t></a:r></a:p>", "<a:p><a:r><a:t/></a:r></a:p>", "/p:sld/a:p/a:r/a:t/text() Text", DisplayName = "NR-36-08: a text of one space")]
    [DataRow("<x xmlns='urn:custom'> <y/></x>", "<x xmlns='urn:custom'><y/></x>", "/p:sld/Q{urn:custom}x/text() Text", DisplayName = "NR-36-08: whitespace in an unknown vocabulary")]
    [DataRow("<a:p xml:space='preserve'> <a:r/></a:p>", "<a:p xml:space='preserve'><a:r/></a:p>", "/p:sld/a:p/text() Text", DisplayName = "NR-36-08: xml:space=preserve")]
    [DataRow("<a:lumMod val='33.333%'/>", "<a:lumMod val='33.33349%'/>", "/p:sld/a:lumMod@val AttributeValue", DisplayName = "NR-36-13: precision from nowhere")]
    public void Compare_ADifferenceThatMatters_IsReported(string expected, string actual, string failure)
    {
        AssertOnly(XmlSemanticDiff.Compare(Doc(expected), Doc(actual)), failure);
    }

    [TestMethod]
    [Requirement("FR-TST-116")]
    public void Compare_RelationshipIds_AreComparedThroughTheirTargets()
    {
        XmlDiffOptions options = WithRelationships();

        // The same spelling, another image: the case that a literal comparison hides.
        XmlDifference same = XmlSemanticDiff.Compare(Doc("<a:blip r:embed='rId1'/>"), Doc("<a:blip r:embed='rId1'/>"), options).Failures.Single();
        Assert.AreEqual("rId1 = image|/1.png", same.Expected);
        Assert.AreEqual("rId1 = image|/2.png", same.Actual);

        AssertOnly(XmlSemanticDiff.Compare(Doc("<a:blip r:embed='rId9'/>"), Doc("<a:blip r:embed='rId9'/>"), options));
        AssertOnly(XmlSemanticDiff.Compare(Doc("<a:hlinkClick r:id=''/>"), Doc("<a:hlinkClick r:id=''/>"), options));
        AssertOnly(XmlSemanticDiff.Compare(Doc("<a:hlinkClick r:id='rId8'/>"), Doc("<a:hlinkClick r:id='rId8'/>"), options));
        AssertOnly(XmlSemanticDiff.Compare(Doc("<a:hlinkClick r:id='rId7'/>"), Doc("<a:hlinkClick r:id='rId7'/>"), options), "/p:sld/a:hlinkClick@r:id AttributeValue");
        AssertOnly(XmlSemanticDiff.Compare(Doc("<a:blip r:embed='rId1'/>"), Doc("<a:blip r:embed='rId2'/>")), "/p:sld/a:blip@r:embed AttributeValue");
    }

    [TestMethod]
    [Requirement("FR-TST-116")]
    public void Compare_AnIdInAnAttributeThatNoTableLists_IsReportedWhenItsTargetChanged()
    {
        XmlDifference failure = XmlSemanticDiff.Compare(Doc("<p:new ref='rId1'/>"), Doc("<p:new ref='rId1'/>"), WithRelationships()).Failures.Single();
        Assert.AreEqual("/p:sld/p:new@ref", failure.Path);
        StringAssert.Contains(failure.Expected, "relationshipId");
        AssertOnly(XmlSemanticDiff.Compare(Doc("<p:new ref='rId9'/>"), Doc("<p:new ref='rId9'/>"), WithRelationships()));
    }

    [TestMethod]
    [Requirement("FR-TST-117")]
    public void Compare_PrefixListsWithTheSameText_AreReportedWhenAPrefixMeansSomethingElse()
    {
        const string Expected = "<mc:AlternateContent><mc:Choice xmlns:v='urn:1' Requires='v'/></mc:AlternateContent>";

        AssertOnly(XmlSemanticDiff.Compare(Doc(Expected), Doc(Expected.Replace(":v='urn:1' Requires='v'", ":w='urn:1' Requires='w'", StringComparison.Ordinal))));
        AssertOnly(
            XmlSemanticDiff.Compare(Doc(Expected), Doc(Expected.Replace("urn:1", "urn:2", StringComparison.Ordinal))),
            "/p:sld/mc:AlternateContent/mc:Choice@Requires AttributeValue");
        AssertOnly(
            XmlSemanticDiff.Compare(Doc(Expected), Doc(Expected.Replace(" xmlns:v='urn:1'", string.Empty, StringComparison.Ordinal))),
            "/p:sld/mc:AlternateContent/mc:Choice@Requires AttributeValue");
    }

    [TestMethod]
    [Requirement("FR-TST-118")]
    public void Compare_Tolerance_AppliesOnlyToTheAttributesAndPartsOfItsRule()
    {
        NormalizationProfile profile = NormalizationProfile.Default.With("test.json", """
            { "rules": [ { "id": "NR-99-01", "chapter": 99, "normalization": "tolerance", "tolerance": 2, "description": "d", "justification": "j",
                "scope": { "contentTypes": ["slide"], "elements": ["a:off"], "attributes": ["x"] } } ] }
            """);
        XmlDiffOptions options = new(profile) { ContentType = "slide" };
        string expected = Doc("<a:off x='100' y='100'/>");

        XmlDiffResult accepted = XmlSemanticDiff.Compare(expected, Doc("<a:off x='102' y='100'/>"), options);
        AssertOnly(accepted);
        Assert.AreEqual("NR-99-01", accepted.Accepted.Single().AcceptedByRule);
        AssertOnly(XmlSemanticDiff.Compare(expected, Doc("<a:off x='103' y='100'/>"), options), "/p:sld/a:off@x AttributeValue");
        AssertOnly(XmlSemanticDiff.Compare(expected, Doc("<a:off x='100' y='101'/>"), options), "/p:sld/a:off@y AttributeValue");
        AssertOnly(XmlSemanticDiff.Compare(expected, Doc("<a:off x='101' y='100'/>"), options with { ContentType = "layout" }), "/p:sld/a:off@x AttributeValue");
        AssertOnly(XmlSemanticDiff.Compare(expected, Doc("<a:off x='101' y='100'/>")), "/p:sld/a:off@x AttributeValue");
    }

    // ---- alignment and paths -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-TST-120")]
    public void Compare_Paths_HaveTheFormOfTheSpecification()
    {
        const string Runs = "<p:cSld><p:spTree><p:sp/><p:sp/><p:sp><p:txBody><a:p><a:r/><a:r><a:rPr sz='1800'/></a:r></a:p><a:p/></p:txBody></p:sp></p:spTree></p:cSld>";

        XmlDifference failure = XmlSemanticDiff.Compare(Doc(Runs), Doc(Runs.Replace("1800", "2000", StringComparison.Ordinal))).Failures.Single();

        Assert.AreEqual("/p:sld/p:cSld/p:spTree/p:sp[3]/p:txBody/a:p[1]/a:r[2]/a:rPr@sz", failure.Path);
        Assert.AreEqual("/p:sld/p:cSld/p:spTree/p:sp[3]/p:txBody/a:p[1]/a:r[2]/a:rPr@sz: AttributeValue, expected \"1800\", actual \"2000\"", failure.ToString());
    }

    [TestMethod]
    [Requirement("FR-TST-112")]
    [DataRow("<a:p/><a:gs pos='1'/><a:gs pos='2'/><a:gs pos='3'/>", "<a:p/><a:gs pos='2'/><a:gs pos='3'/>", "/p:sld/a:gs[1] MissingElement", DisplayName = "one removed at the front is one difference")]
    [DataRow("<a:gs pos='1'/><a:gs pos='2'/>", "<a:gs pos='1'/><a:gs pos='1'/><a:gs pos='2'/>", "/p:sld/a:gs[2] UnexpectedElement", DisplayName = "a duplicate")]
    [DataRow("<a:gs pos='1'/><a:gs pos='2'/><a:gs pos='3'/>", "<a:gs pos='3'/><a:gs pos='1'/><a:gs pos='2'/>", "/p:sld/a:gs[3] ChildOrder", DisplayName = "one that moved is one difference")]
    [DataRow("<a:gs pos='1'/><a:gs pos='2'/><a:gs pos='3'/>", "<a:gs pos='1'/><a:gs pos='3'/><a:gs pos='4'/>", "/p:sld/a:gs[2] ChildOrder;/p:sld/a:gs[2]@pos AttributeValue", DisplayName = "a removed and an added one")]
    [DataRow("<a:r/><a:br/>", "<a:r/><a:fld/>", "/p:sld/a:br MissingElement;/p:sld/a:fld UnexpectedElement", DisplayName = "another element in the place")]
    [DataRow("<a:t>x</a:t>", "<a:t/>", "/p:sld/a:t/text() Text", DisplayName = "a text that is gone")]
    public void Compare_Children_AreLinedUpSoThatTheReportIsShort(string expected, string actual, string failures)
    {
        AssertOnly(XmlSemanticDiff.Compare(Doc(expected), Doc(actual)), failures.Split(';'));
    }

    [TestMethod]
    [Requirement("FR-TST-112")]
    public void Compare_AMoveUnderAnUnorderedElement_StillComparesTheContent()
    {
        const string Expected = "<cp:coreProperties xmlns:cp='http://schemas.openxmlformats.org/package/2006/metadata/core-properties' xmlns:dc='http://purl.org/dc/elements/1.1/'><dc:title>T</dc:title><dc:creator>C</dc:creator></cp:coreProperties>";
        string moved = Expected.Replace("<dc:title>T</dc:title><dc:creator>C</dc:creator>", "<dc:creator>C</dc:creator><dc:title>T</dc:title><cp:revision>1</cp:revision>", StringComparison.Ordinal);

        AssertOnly(XmlSemanticDiff.Compare(Expected, moved), "/cp:coreProperties/cp:revision UnexpectedElement");
    }

    // ---- limits, errors and the assertion ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-TST-119")]
    public void Compare_MoreFailuresThanTheCap_StopsAndSaysSo()
    {
        string expected = Doc(string.Concat(Enumerable.Range(0, 50).Select(static i => "<a:off x='" + i + "'/>")));
        string actual = Doc(string.Concat(Enumerable.Range(0, 50).Select(static i => "<a:off x='" + (i + 1000) + "'/>")));

        XmlDiffResult capped = XmlSemanticDiff.Compare(expected, actual, s_default with { MaxDifferences = 10 });
        Assert.HasCount(10, capped.Failures);
        Assert.IsTrue(capped.IsTruncated);
        Assert.IsFalse(capped.IsEquivalent);

        XmlDiffResult exact = XmlSemanticDiff.Compare(expected, actual, s_default with { MaxDifferences = 50 });
        Assert.HasCount(50, exact.Failures);
        Assert.IsFalse(exact.IsTruncated, "The cap was reached but not passed, so the list is complete.");
    }

    [TestMethod]
    [Requirement("FR-TST-119")]
    public void Compare_ManyAcceptedDifferences_DoNotHideAFailureAfterThem()
    {
        string expected = Doc(string.Concat(Enumerable.Repeat("<a:blur grow='1'/>", 50)) + "<a:off x='1'/>");
        string actual = Doc(string.Concat(Enumerable.Repeat("<a:blur grow='true'/>", 50)) + "<a:off x='2'/>");

        XmlDiffResult result = XmlSemanticDiff.Compare(expected, actual, s_default with { MaxDifferences = 5 });

        AssertOnly(result, "/p:sld/a:off@x AttributeValue");
        Assert.HasCount(5, result.Accepted);
        Assert.AreEqual(50, result.AcceptedCounts["NR-36-04"]);
    }

    [TestMethod]
    [DataRow("<a>", "<a/>", "/ NotWellFormed")]
    [DataRow("<a/>", "<!DOCTYPE a><a/>", "/ NotWellFormed")]
    [DataRow("", "", "/ NotWellFormed;/ NotWellFormed", DisplayName = "two documents that cannot be read are not equal")]
    public void Compare_ADocumentThatCannotBeRead_IsAFailure(string expected, string actual, string failures)
    {
        AssertOnly(XmlSemanticDiff.Compare(expected, actual), failures.Split(';'));
    }

    [TestMethod]
    public void Compare_Streams_DecodeTheirOwnEncodings()
    {
        const string Body = "<a:t xmlns:a='http://schemas.openxmlformats.org/drawingml/2006/main'>é</a:t>";
        using var utf8 = new MemoryStream(Encoding.UTF8.GetBytes("<?xml version='1.0' encoding='UTF-8'?>" + Body));
        using var latin1 = new MemoryStream(Encoding.Latin1.GetBytes("<?xml version='1.0' encoding='ISO-8859-1'?>" + Body));

        XmlDiffResult result = XmlSemanticDiff.Compare(utf8, latin1, s_default);

        AssertOnly(result);
        Assert.AreEqual(1, result.AcceptedCounts["NR-36-09"]);
    }

    [TestMethod]
    [Requirement("FR-TST-120")]
    public void AssertEquivalent_FailsWithTheDifferencesAndTheirPaths()
    {
        XmlSemanticDiff.AssertEquivalent(Doc("<a:off y='1' x='1'/>"), Doc("<a:off x='1' y='1'/>"));

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => XmlSemanticDiff.AssertEquivalent(Doc("<a:off x='1'/>"), Doc("<a:off x='2'/>"), message: "The slide"));
        StringAssert.Contains(failure.Message, "The slide: 1 differences\n  /p:sld/a:off@x: AttributeValue, expected \"1\", actual \"2\"");
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DoNotParallelize] // It measures time: the tests of other classes must not take the processors meanwhile.
    [Requirement("NFR-TST-005")]
    public void Compare_TwoSheetsOfTenMegabytes_TakesUnderASecond()
    {
        // The limit is one second on a machine with nothing else to do. The test takes the best of some runs and allows three seconds, because the suites run in parallel.
        StringBuilder text = new(Doc(string.Empty)[..^"</p:sld>".Length]);
        for (int i = 0; text.Length < 10_000_000; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"<p:sp><p:nvSpPr><p:cNvPr id=\"{i}\" name=\"Shape {i}\"/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{i * 7}\" y=\"{i * 3}\"/></a:xfrm></p:spPr><p:txBody><a:p><a:r><a:t>Text {i}</a:t></a:r></a:p></p:txBody></p:sp>");
        }

        string expected = text.Append("</p:sld>").ToString();
        string actual = expected.Replace("name=\"Shape 500\"", "name=\"Shape x\"", StringComparison.Ordinal);
        TimeSpan best = TimeSpan.MaxValue;
        for (int run = 0; run < 5 && best > TimeSpan.FromSeconds(1); run++)
        {
            long start = Stopwatch.GetTimestamp();
            AssertOnly(XmlSemanticDiff.Compare(expected, actual), "/p:sld/p:sp[501]/p:nvSpPr/p:cNvPr@name AttributeValue");
            TimeSpan time = Stopwatch.GetElapsedTime(start);
            best = time < best ? time : best;
        }

        TestContext.WriteLine("best run: " + best.TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture) + " ms");
        Assert.IsLessThan(TimeSpan.FromSeconds(3), best);
    }

    // ---- every single damage is found ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-TST-092")]
    public void Compare_EverySingleEditOfARealisticSlide_IsFound()
    {
        // Independent of the rules: each edit below changes the meaning, so each must give at least one failure.
        string slide = MinimalPptx.GetPartXml(MinimalPptxVariant.Transitional, MinimalPptx.SlidePartName);
        var document = XDocument.Parse(slide, LoadOptions.PreserveWhitespace);
        int count = document.Descendants().Count();
        List<string> missed = [];
        int edits = 0;
        for (int i = 1; i < count; i++)
        {
            Try(i, "remove", static e => e.Remove());
            Try(i, "duplicate", static e => e.AddAfterSelf(new XElement(e)));
            Try(i, "rename", static e => e.Name = e.Name.Namespace + (e.Name.LocalName + "x"));
            Try(i, "add attribute", static e => e.SetAttributeValue("added", "1"));
            Try(i, "add text", static e => e.Add("x"));
            if (document.Descendants().ElementAt(i).ElementsAfterSelf().FirstOrDefault() is { } next && !XNode.DeepEquals(next, document.Descendants().ElementAt(i)))
            {
                Try(i, "swap with the next", static e =>
                {
                    XElement after = e.ElementsAfterSelf().First();
                    e.Remove();
                    after.AddAfterSelf(e);
                });
            }

            foreach (XAttribute attribute in document.Descendants().ElementAt(i).Attributes().Where(static a => !a.IsNamespaceDeclaration))
            {
                Try(i, "change @" + attribute.Name.LocalName, e => e.Attribute(attribute.Name)!.Value += "7");
                if (NormalizationProfile.Default.GetDefault(attribute.Parent!.Name, attribute.Name) is null)
                {
                    Try(i, "remove @" + attribute.Name.LocalName, e => e.Attribute(attribute.Name)!.Remove());
                }
            }
        }

        Assert.IsGreaterThan(200, edits);
        Assert.IsEmpty(missed, string.Join('\n', missed));

        void Try(int index, string name, Action<XElement> edit)
        {
            edits++;
            XDocument damaged = new(document);
            XElement element = damaged.Descendants().ElementAt(index);
            string path = element.Name.LocalName;
            edit(element);
            if (XmlSemanticDiff.Compare(slide, damaged.ToString(SaveOptions.DisableFormatting)).IsEquivalent)
            {
                missed.Add(name + " at element " + index + " (" + path + ")");
            }
        }
    }
}
