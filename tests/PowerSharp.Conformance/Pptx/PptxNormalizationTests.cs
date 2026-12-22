// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Harness;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// The PPTX normalizations of the semantic diff (T21.16.01, TR-PPTX-002): for each a pair of PPTX snippets that differ only in the way the rule accepts, and a
/// pair with a change that it must not hide.
/// </summary>
[TestClass]
[Requirement("TR-PPTX-002")]
public sealed class PptxNormalizationTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Ep = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";
    private const string Root = "xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\"";

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [DataRow("NR-36-01", "<p:sp " + Root + "/>", "<q:sp xmlns:q=\"" + P + "\"/>", "<p:pic " + Root + "/>")]
    [DataRow("NR-36-02", "<a:off " + Root + " x=\"1\" y=\"2\"/>", "<a:off " + Root + " y=\"2\" x=\"1\"/>", "<a:off " + Root + " y=\"1\" x=\"2\"/>")]
    [DataRow("NR-36-03", "<a:xfrm " + Root + "/>", "<a:xfrm " + Root + " rot=\"0\"/>", "<a:xfrm " + Root + " rot=\"60000\"/>")]
    [DataRow("NR-36-04", "<p:cNvPr " + Root + " hidden=\"1\"/>", "<p:cNvPr " + Root + " hidden=\"true\"/>", "<p:cNvPr " + Root + " hidden=\"0\"/>")]
    [DataRow("NR-36-06", "<Properties xmlns=\"" + Ep + "\"><Slides>1</Slides><Words>2</Words></Properties>", "<Properties xmlns=\"" + Ep + "\"><Words>2</Words><Slides>1</Slides></Properties>", "<Properties xmlns=\"" + Ep + "\"><Words>3</Words><Slides>1</Slides></Properties>")]
    [DataRow("NR-36-07", "<p:sld " + Root + " xmlns:mc=\"" + Mc + "\" xmlns:x=\"urn:x\" xmlns:y=\"urn:y\" mc:Ignorable=\"x y\"/>", "<p:sld " + Root + " xmlns:mc=\"" + Mc + "\" xmlns:x=\"urn:x\" xmlns:y=\"urn:y\" mc:Ignorable=\"y x\"/>", "<p:sld " + Root + " xmlns:mc=\"" + Mc + "\" xmlns:x=\"urn:x\" xmlns:y=\"urn:y\" mc:Ignorable=\"x\"/>")]
    [DataRow("NR-36-08", "<a:p " + Root + "><a:r><a:t> </a:t></a:r></a:p>", "<a:p " + Root + ">\n  <a:r>\n    <a:t> </a:t>\n  </a:r>\n</a:p>", "<a:p " + Root + "><a:r><a:t>  </a:t></a:r></a:p>")]
    [DataRow("NR-36-09", "<?xml version=\"1.0\" standalone=\"yes\"?><p:sld " + Root + "/>", "<p:sld " + Root + "><!--note--></p:sld>", "<p:sld " + Root + "><p:cSld/></p:sld>")]
    [DataRow("NR-36-13", "<a:alpha " + Root + " val=\"33.33333%\"/>", "<a:alpha " + Root + " val=\"33.333%\"/>", "<a:alpha " + Root + " val=\"33.334%\"/>")]
    public void XmlRule_AcceptsItsDifferenceOnly(string rule, string expected, string normalized, string changed)
    {
        XmlDiffResult accepted = XmlSemanticDiff.Compare(expected, normalized, new XmlDiffOptions(PptxNormalizations.Profile));

        Assert.IsTrue(accepted.IsEquivalent, accepted.ToString());
        if (rule is not ("NR-36-01" or "NR-36-09") || accepted.AcceptedCounts.Count > 0)
        {
            Assert.IsTrue(accepted.AcceptedCounts.ContainsKey(rule), rule + ": " + accepted);
        }

        Assert.IsFalse(XmlSemanticDiff.Compare(expected, changed, new XmlDiffOptions(PptxNormalizations.Profile)).IsEquivalent, rule);
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [DataRow("NR-21-01", "<p:bgPr " + Root + "/>", "<p:bgPr " + Root + "><a:effectLst/></p:bgPr>", "<p:bgPr " + Root + "><a:effectLst><a:softEdge rad=\"1\"/></a:effectLst></p:bgPr>")]
    [DataRow("NR-21-01", "<p:bgPr " + Root + "/>", "<p:bgPr " + Root + "><a:effectLst/></p:bgPr>", "<p:spPr " + Root + "><a:effectLst/></p:spPr>")]
    [DataRow("NR-21-02", "<p:txBody " + Root + "><a:p/></p:txBody>", "<p:txBody " + Root + "><a:lstStyle/><a:p/></p:txBody>", "<p:txBody " + Root + "><a:lstStyle/></p:txBody>")]
    [DataRow("NR-21-04", "<a:theme " + Root + "/>", "<a:theme " + Root + "><a:objectDefaults/><a:extraClrSchemeLst/></a:theme>", "<a:theme " + Root + "><a:custClrLst/></a:theme>")]
    public void AddedElementRule_AcceptsTheEmptyElementInItsParentOnly(string rule, string expected, string normalized, string changed)
    {
        XmlDiffResult accepted = XmlSemanticDiff.Compare(expected, normalized, new XmlDiffOptions(PptxNormalizations.Profile));

        Assert.IsTrue(accepted.IsEquivalent, accepted.ToString());
        Assert.IsTrue(accepted.AcceptedCounts.ContainsKey(rule), rule + ": " + accepted);
        Assert.IsFalse(XmlSemanticDiff.Compare(expected, changed, new XmlDiffOptions(PptxNormalizations.Profile)).IsEquivalent, rule);
        Assert.IsFalse(XmlSemanticDiff.Compare(normalized, expected, new XmlDiffOptions(PptxNormalizations.Profile)).IsEquivalent, "A lost element is not accepted: " + rule);
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    public void Package_AddedSettingsPart_IsAcceptedAndAnyOtherIsNot()
    {
        byte[] original = Deck("rId1", "rId2", reversed: false);
        const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";

        PackageComparison settings = PackageComparer.Compare(original, Deck("rId1", "rId2", reversed: false, added: (R + "/viewProps", "viewProps.xml", Pml + "viewProps+xml")), PptxNormalizations.Profile);
        PackageComparison other = PackageComparer.Compare(original, Deck("rId1", "rId2", reversed: false, added: (R + "/tags", "tags.xml", Pml + "tags+xml")), PptxNormalizations.Profile);
        PackageComparison lost = PackageComparer.Compare(Deck("rId1", "rId2", reversed: false, added: (R + "/viewProps", "viewProps.xml", Pml + "viewProps+xml")), original, PptxNormalizations.Profile);

        Assert.AreEqual(0, settings.Failures.Count, string.Join('\n', settings.Failures));
        Assert.AreEqual(2, settings.AcceptedCounts["NR-21-03"]);
        Assert.AreEqual(2, other.Failures.Count, string.Join('\n', other.Failures));
        Assert.AreNotEqual(0, lost.Failures.Count);
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    public void Package_RenumberedAndReorderedRelationships_AreAccepted()
    {
        byte[] original = Deck("rId1", "rId2", reversed: false);

        PackageComparison renumbered = PackageComparer.Compare(original, Deck("rId7", "rId9", reversed: false), PptxNormalizations.Profile);
        PackageComparison reordered = PackageComparer.Compare(original, Deck("rId1", "rId2", reversed: true), PptxNormalizations.Profile);
        PackageComparison swapped = PackageComparer.Compare(original, Deck("rId2", "rId1", reversed: false), PptxNormalizations.Profile);

        Assert.AreEqual(0, renumbered.Failures.Count, string.Join('\n', renumbered.Failures));
        Assert.IsTrue(renumbered.AcceptedCounts.ContainsKey("NR-36-05"));
        Assert.AreEqual(0, reordered.Failures.Count, string.Join('\n', reordered.Failures));
        Assert.IsTrue(reordered.AcceptedCounts.ContainsKey("NR-36-12"));
        Assert.AreEqual(0, swapped.Failures.Count, "IDs that are swapped together with their references name the same parts.");
        Assert.AreNotEqual(0, PackageComparer.Compare(original, Deck("rId1", "rId2", reversed: false, crossed: true), PptxNormalizations.Profile).Failures.Count);
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    public void Package_OtherContainerAndContentTypeForm_AreAccepted()
    {
        byte[] original = Deck("rId1", "rId2", reversed: false);

        PackageComparison container = PackageComparer.Compare(original, Deck("rId1", "rId2", reversed: false, last: true), PptxNormalizations.Profile);
        PackageComparison form = PackageComparer.Compare(original, Deck("rId1", "rId2", reversed: false, byDefault: true), PptxNormalizations.Profile);

        Assert.AreEqual(0, container.Failures.Count, string.Join('\n', container.Failures));
        Assert.IsTrue(container.AcceptedCounts.ContainsKey("NR-36-10"));
        Assert.AreEqual(0, form.Failures.Count, string.Join('\n', form.Failures));
        Assert.IsTrue(form.AcceptedCounts.ContainsKey("NR-36-11"));
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    public void Documented_ListsEveryRuleOfTheProfileAsTheDocumentDoes()
    {
        CollectionAssert.AreEqual(
            PptxNormalizations.Profile.Rules.Select(static rule => rule.Id).Order(StringComparer.Ordinal).ToArray(),
            PptxNormalizations.Documented.Select(static entry => entry.RuleId).ToArray());

        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "PowerSharp.slnx")))
        {
            root = Path.GetDirectoryName(root)!;
        }

        string document = File.ReadAllText(Path.Combine(root, "docs", "testing", "pptx-normalizations.md"));
        foreach (PptxNormalization entry in PptxNormalizations.Documented)
        {
            StringAssert.Contains(document, "| " + entry.RuleId + " |");
        }
    }

    // A presentation part that names two slides by relationship ID.
    private static byte[] Deck(string first, string second, bool reversed, bool crossed = false, bool last = false, bool byDefault = false, (string Type, string Target, string ContentType)? added = null)
    {
        const string Main = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
        const string Slide = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
        var builder = new OpcBuilder { ContentTypesLast = last };
        _ = builder.AddPackageRelationship(R + "/officeDocument", "ppt/presentation.xml", id: "rId1");
        var main = new OpcPart(
            "/ppt/presentation.xml",
            Main,
            $"<p:presentation xmlns:p=\"{P}\" xmlns:r=\"{R}\"><p:sldIdLst><p:sldId id=\"256\" r:id=\"{first}\"/><p:sldId id=\"257\" r:id=\"{second}\"/></p:sldIdLst></p:presentation>");
        (string Id, string Target)[] slides = [(first, crossed ? "slides/slide2.xml" : "slides/slide1.xml"), (second, crossed ? "slides/slide1.xml" : "slides/slide2.xml")];
        foreach ((string id, string target) in reversed ? slides.Reverse() : slides)
        {
            _ = main.AddRelationship(R + "/slide", target, id: id);
        }

        if (added is { } part)
        {
            _ = main.AddRelationship(part.Type, part.Target, id: "rId50");
            _ = builder.AddPart("/ppt/" + part.Target, part.ContentType, "<x/>");
        }

        _ = builder.AddPart(main);
        _ = builder.AddPart("/ppt/slides/slide1.xml", Slide, $"<p:sld xmlns:p=\"{P}\"><p:cSld name=\"one\"/></p:sld>");
        _ = builder.AddPart("/ppt/slides/slide2.xml", Slide, $"<p:sld xmlns:p=\"{P}\"><p:cSld name=\"two\"/></p:sld>");
        var picture = new OpcPart("/ppt/media/image1.png", "image/png", new byte[] { 1, 2, 3 });
        picture.Registration = byDefault ? OpcContentTypeRegistration.Default : OpcContentTypeRegistration.Override;

        _ = builder.AddPart(picture);
        return builder.Build();
    }
}
