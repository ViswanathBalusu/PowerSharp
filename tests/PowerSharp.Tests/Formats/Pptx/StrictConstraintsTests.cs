// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>Tests of what a save as Strict drops (T21.07.03, FR-PPTX-184, spec 21 section 6.9). The constructs are those that the Transitional schemas have and the Strict schemas do not.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StrictConstraintsTests
{
    private const string Ns = "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\""
        + " xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\" xmlns:q=\"urn:test\"";

    private static readonly string[] s_legacyVerifier =
    [
        "algIdExt", "algIdExtSource", "cryptAlgorithmClass", "cryptAlgorithmSid", "cryptAlgorithmType", "cryptProvider", "cryptProviderType", "cryptProviderTypeExt", "cryptProviderTypeExtSource", "hashData", "saltData",
        "spinCount",
    ];

    [TestMethod]
    [Requirement("FR-PPTX-184")]
    [DataRow("<p:oleObj spid=\"s1\"><p:embed/><p:pic/></p:oleObj>", "<p:oleObj><p:embed/><p:pic/></p:oleObj>", "p:oleObj/@spid")]
    [DataRow("<p:oleObj name=\"x\"/>", "<p:oleObj name=\"x\"/>", "p:oleObj without p:pic")]
    [DataRow("<p:oleObj><p:embed><p:pic/></p:embed></p:oleObj>", "<p:oleObj><p:embed><p:pic/></p:embed></p:oleObj>", "p:oleObj without p:pic")]
    [DataRow("<p:control spid=\"s1\" name=\"x\"/>", "<p:control name=\"x\"/>", "p:control/@spid")]
    [DataRow("<p:spTgt spid=\"4\"/>", "<p:spTgt spid=\"4\"/>", null)]
    [DataRow("<p:webPr clr=\"none\"><p:extLst/></p:webPr><p:showPr/>", "<p:showPr/>", "p:webPr")]
    [DataRow("<p:htmlPubPr/>", "", "p:htmlPubPr")]
    [DataRow("<c:pageSetup/><c:legacyDrawingHF/>", "<c:pageSetup/>", "c:legacyDrawingHF")]
    [DataRow("<q:a><v:shape><o:lock/></v:shape>t</q:a>", "<q:a>t</q:a>", "v:shape")]
    public void Strict_TransitionalConstruct_IsDroppedAndReported(string body, string expected, string? construct)
    {
        var dropped = new List<string>();

        string result = Body(body, dropped);

        Assert.AreEqual(expected, result);
        CollectionAssert.AreEqual(construct is null ? Array.Empty<string>() : [construct], dropped);
    }

    [TestMethod]
    [Requirement("FR-PPTX-184")]
    public void Strict_ModifyVerifier_KeepsTheIsoFormAndLosesTheFirstEditionForm()
    {
        const string Iso = "algorithmName=\"SHA-512\" hashValue=\"aGFzaA==\" saltValue=\"c2FsdA==\" spinValue=\"100000\"";
        string legacy = string.Concat(s_legacyVerifier.Select(static name => " " + name + "=\"1\""));
        var dropped = new List<string>();

        Assert.AreEqual("<p:modifyVerifier " + Iso + "/>", Body("<p:modifyVerifier " + Iso + legacy + "/>", dropped));
        CollectionAssert.AreEqual(s_legacyVerifier.Select(static name => "p:modifyVerifier/@" + name).ToArray(), dropped);

        dropped.Clear();
        Assert.AreEqual(string.Empty, Body("<p:modifyVerifier" + legacy + "/>", dropped));
        Assert.HasCount(1, dropped);
    }

    [TestMethod]
    [Requirement("FR-PPTX-184")]
    [DataRow("<mc:AlternateContent><mc:Choice Requires=\"v\"><q:a/></mc:Choice><mc:Fallback><q:b/><q:c/></mc:Fallback></mc:AlternateContent><q:d/>", "<q:b/><q:c/><q:d/>")]
    [DataRow("<mc:AlternateContent><mc:Choice Requires=\"v\"><q:a/></mc:Choice></mc:AlternateContent><q:d/>", "<q:d/>")]
    [DataRow("<mc:AlternateContent> <mc:Choice Requires=\"q v\"><q:a/></mc:Choice> <mc:Choice Requires=\"q\"><q:b/></mc:Choice><mc:Fallback/></mc:AlternateContent>", "<mc:AlternateContent><mc:Choice Requires=\"q\"><q:b/></mc:Choice><mc:Fallback/></mc:AlternateContent>")]
    public void Strict_ChoiceThatRequiresVml_GoesAndTheFallbackTakesThePlaceOfABlockWithoutChoices(string body, string expected)
    {
        var dropped = new List<string>();

        Assert.AreEqual(expected, Body(body, dropped));
        Assert.AreEqual("mc:Choice Requires=v", dropped.Single());
    }

    [TestMethod]
    [Requirement("FR-PPTX-184")]
    public void Save_DeckWithVml_DropsThePartWithPs2116()
    {
        var sink = new RecordingDiagnosticsSink();
        using Presentation presentation = Load(DeckWithVml());

        byte[] strict = ConformanceSelectionTests.Save(presentation, new PptxSaveOptions { Conformance = OoxmlConformance.Strict }, sink);

        Dictionary<string, string> parts = ConformanceSelectionTests.ReadParts(strict);
        Assert.IsFalse(parts.Keys.Any(static name => name.Contains("vml", StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain("vmlDrawing", parts["ppt/slides/_rels/slide1.xml.rels"]);
        Assert.AreEqual("/ppt/drawings/vmlDrawing1.vml", sink.Diagnostics.Single(static diagnostic => diagnostic.Code.ToString() == "PS2116").Location?.PartName);

        // The same deck keeps the part in the class that has it.
        Assert.IsTrue(ConformanceSelectionTests.ReadParts(ConformanceSelectionTests.Save(presentation, new PptxSaveOptions())).ContainsKey("ppt/drawings/vmlDrawing1.vml"));
    }

    [TestMethod]
    [Requirement("FR-PPTX-184")]
    [DataRow(true)]
    [DataRow(false)]
    public void Save_WithThePolicyFail_WritesNothing(bool inPart)
    {
        byte[] deck = inPart
            ? DeckWithVml()
            : new RepairDeck().With(RepairDeck.PresProps, "<p:presentationPr xmlns:p=\"" + RepairDeck.P + "\"><p:webPr/></p:presentationPr>").Build().Build();
        using Presentation presentation = Load(deck);
        using var output = new MemoryStream();
        var options = new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict, StrictContent = StrictContentPolicy.Fail } };

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(output, DocumentFormat.Pptx, options));

        Assert.AreEqual("PS2116", exception.Code.ToString());
        Assert.AreEqual(0L, output.Length);
    }

    internal static byte[] DeckWithVml()
    {
        OpcBuilder builder = new RepairDeck().Build();
        _ = builder.AddPart("/ppt/drawings/vmlDrawing1.vml", "application/vnd.openxmlformats-officedocument.vmlDrawing", Encoding.UTF8.GetBytes("<xml xmlns:v=\"urn:schemas-microsoft-com:vml\"><v:shape id=\"s1\"/></xml>"));
        _ = builder.Parts.Single(static part => part.PartName == RepairDeck.Slide1).AddRelationship(RepairDeck.R + "/vmlDrawing", "../drawings/vmlDrawing1.vml", id: "rId90");
        return builder.Build();
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    // The translated content of a root that declares every prefix.
    private static string Body(string content, List<string> dropped)
    {
        string xml = StrictWriterTests.Translate("<q:root " + Ns + ">" + content + "</q:root>", OoxmlConformance.Strict, dropped);
        int start = xml.IndexOf('>', xml.IndexOf("<q:root", StringComparison.Ordinal)) + 1;
        int end = xml.LastIndexOf("</q:root>", StringComparison.Ordinal);
        return end < 0 ? string.Empty : xml[start..end];
    }
}
