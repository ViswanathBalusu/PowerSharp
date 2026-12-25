// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// The outline, fill, effects and underline formatting of run properties in files (T11.28.02, SR-TXT-094, SR-TXT-097, FR-TXT-086, FR-TXT-088). The fixtures are written by hand from <c>CT_TextCharacterProperties</c>
/// of ECMA-376 Part 1 section 21.1.2.3.9.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TXT-094")]
[Requirement("SR-TXT-097")]
[Requirement("FR-TXT-086")]
[Requirement("FR-TXT-088")]
public sealed class RunFormattingMappingTests
{
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\" /></a:solidFill>";

    private const string WordArt =
        "<a:ln w=\"12700\" cap=\"rnd\"><a:solidFill><a:schemeClr val=\"accent2\" /></a:solidFill><a:prstDash val=\"solid\" /></a:ln>"
        + "<a:gradFill><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FF0000\" /></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"0000FF\" /></a:gs></a:gsLst><a:lin ang=\"5400000\" scaled=\"0\" /></a:gradFill>"
        + "<a:effectLst><a:outerShdw blurRad=\"38100\" dist=\"19050\" dir=\"2700000\" algn=\"tl\" rotWithShape=\"0\"><a:srgbClr val=\"000000\"><a:alpha val=\"40000\" /></a:srgbClr></a:outerShdw></a:effectLst>"
        + "<a:uFill><a:solidFill><a:srgbClr val=\"00B050\" /></a:solidFill></a:uFill>";

    [TestMethod]
    public void WordArt_IsRead()
    {
        using Presentation deck = Load(WordArt, " u=\"sng\"");
        RunProperties run = Properties(deck);

        Assert.AreEqual(12_700, run.Outline!.Width!.Value.Emu);
        Assert.AreEqual(SchemeColor.Accent2, ((SolidFill)run.Outline.Fill!).Color.Scheme);
        Assert.HasCount(2, ((GradientFill)run.Fill!).Stops);
        Assert.AreEqual(38_100, ((EffectList)run.Effects!).OuterShadow!.BlurRadius.Emu);
        Assert.AreEqual(new UnderlineFill.Explicit(Fill.Solid(ColorSpec.FromHex("00B050"))), run.UnderlineFill);
        Assert.IsNull(run.UnderlineLine);
        Assert.IsFalse(run.HasPreserved);
    }

    [TestMethod]
    [DataRow(WordArt)]
    [DataRow("<a:noFill /><a:effectLst /><a:uLnTx /><a:uFillTx />")]
    [DataRow("<a:grpFill /><a:uLn w=\"25400\">" + Red + "</a:uLn>")]
    [DataRow("<a:pattFill prst=\"pct20\"><a:fgClr><a:srgbClr val=\"FF0000\" /></a:fgClr><a:bgClr><a:srgbClr val=\"FFFFFF\" /></a:bgClr></a:pattFill><a:effectDag type=\"tree\"><a:glow rad=\"63500\"><a:srgbClr val=\"FF0000\" /></a:glow></a:effectDag>")]
    public void EveryElement_ComesBackInTheSameSlide_InTheThreePlaces(string children)
    {
        using Presentation deck = Load(children);
        Properties(deck).Bold = true;

        string slide = TextPropertiesWriteHarness.WithoutDeclarations(Encoding.UTF8.GetString(PageRoundTrip.Write(deck.Slides[0], out _)));

        Assert.Contains("<a:rPr b=\"1\">" + children + "<a:latin typeface=\"A\" /></a:rPr>", slide);
        Assert.Contains("<a:defRPr>" + children + "<a:latin typeface=\"A\" /></a:defRPr>", slide);
        Assert.Contains("<a:endParaRPr>" + children + "<a:latin typeface=\"A\" /></a:endParaRPr>", slide);
    }

    [TestMethod]
    public void PictureFills_KeepTheirImage()
    {
        const string Children = "<a:blipFill><a:blip r:embed=\"rId10\" /><a:stretch><a:fillRect /></a:stretch></a:blipFill><a:uFill><a:blipFill><a:blip r:embed=\"rId11\" /><a:stretch><a:fillRect /></a:stretch></a:blipFill></a:uFill>";
        using Presentation deck = Load(Children);
        RunProperties run = Properties(deck);
        PresentationImage first = deck.Images.Find(((PictureFill)run.Fill!).Blip.Image!.Value)!;
        PresentationImage second = deck.Images.Find(((PictureFill)((UnderlineFill.Explicit)run.UnderlineFill!).Fill).Blip.Image!.Value)!;

        // One use each in a:rPr, a:defRPr and a:endParaRPr.
        Assert.AreEqual(3, first.Usages.Count(static usage => usage.Kind == ImageUsageKind.TextFill));
        Assert.AreEqual(3, second.Usages.Count(static usage => usage.Kind == ImageUsageKind.TextFill));
        Assert.IsFalse(run.HasPreserved);

        run.Bold = true;
        using Presentation again = ShapeReadStateClonerTests.SaveAndLoad(deck);
        RunProperties copy = Properties(again);

        Assert.AreEqual(first.Reference.Id, ((PictureFill)copy.Fill!).Blip.Image!.Value.Id);
        Assert.AreEqual(second.Reference.Id, ((PictureFill)((UnderlineFill.Explicit)copy.UnderlineFill!).Fill).Blip.Image!.Value.Id);
    }

    [TestMethod]
    public void ASecondChoice_IsDroppedWithADiagnostic()
    {
        using TextReadHarness harness = new("<a:rPr><a:noFill/>" + Red + "<a:uLnTx/><a:uLn w=\"1\"/></a:rPr>");
        var target = new RunProperties();

        _ = PowerSharp.Formats.Pptx.Text.RunPropertiesReader.Read(harness.Context, harness.Reader, target, PowerSharp.Formats.Pptx.HyperlinkTargets.None, harness.Recorder);
        harness.Finish();

        Assert.AreEqual(Fill.None, target.Fill);
        Assert.AreEqual(new UnderlineLine.FollowText(), target.UnderlineLine);
        Assert.IsFalse(target.HasPreserved);
        Assert.AreEqual(2, harness.Sink.With("PS1103").Count);
    }

    /// <summary>The default text style of the presentation part has no access to images: an element without one is mapped all the same, and one with an image stays as it is.</summary>
    [TestMethod]
    [DataRow("<a:effectLst><a:glow rad=\"63500\"><a:srgbClr val=\"FF0000\"/></a:glow></a:effectLst>", false)]
    [DataRow("<a:effectLst><a:fillOverlay blend=\"over\"><a:blipFill><a:blip r:embed=\"rId7\"/></a:blipFill></a:fillOverlay></a:effectLst>", true)]
    public void WithoutAPart_OnlyAnElementWithAnImageIsKeptAsRawXml(string child, bool isKept)
    {
        using TextReadHarness harness = new("<a:rPr>" + child + "</a:rPr>");
        var target = new RunProperties();

        _ = PowerSharp.Formats.Pptx.Text.RunPropertiesReader.Read(harness.Context, harness.Reader, target, PowerSharp.Formats.Pptx.HyperlinkTargets.None, harness.Recorder);
        harness.Finish();

        Assert.AreEqual(isKept, target.HasPreserved);
        Assert.AreEqual(isKept, target.Effects is null);
        harness.Sink.AssertNone();

        target.Effects = EffectList.Empty;
        Assert.IsFalse(target.HasPreserved, "the member replaces the kept element");
    }

    private static Presentation Load(string children, string attributes = "")
    {
        string inner = children + "<a:latin typeface=\"A\" />";
        return PageRoundTrip.Load(AreaDecks.BuildSlide(
            "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr>" + inner + "</a:defRPr></a:pPr><a:r><a:rPr" + attributes + ">" + inner
            + "</a:rPr><a:t>abc</a:t></a:r><a:endParaRPr>" + inner + "</a:endParaRPr></a:p></p:txBody></p:sp>"));
    }

    private static RunProperties Properties(Presentation deck)
    {
        return ((Run)((AutoShape)deck.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0].Items[0]).Properties;
    }
}
