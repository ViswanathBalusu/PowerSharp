// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.AgentInterface.History;
using PowerSharp.Formatting;
using PowerSharp.Equations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>
/// Reading of the shape-level <c>mc:AlternateContent</c> around math (T19.04.01, SR-MTH-004, SR-MTH-005, SR-MTH-008). The slides are written out here in the form of spec 19 section 6.2.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-004")]
[Requirement("SR-MTH-005")]
[Requirement("SR-MTH-008")]
public sealed class MathWrapperReadTests
{
    private const string PS1902 = "PS1902";

    [TestMethod]
    public void AWrappedShape_IsReadFromTheChoice_WithItsFallbackTiedToIt()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Block(MathDeck.Shape(MathDeck.Zone), MathDeck.PictureFallback()), out RecordingDiagnosticsSink sink);

        MathItem item = MathDeck.Items(deck).Single();
        var fraction = (MathFraction)((MathZone)item.Content).Nodes.Single();
        Assert.AreEqual("a", OmmlReadHarness.TextOf(fraction.Numerator));
        Assert.AreEqual("b", OmmlReadHarness.TextOf(fraction.Denominator));
        AlternateContentInfo? block = deck.Slides[0].Shapes.Descendants().Single().AlternateContent;
        Assert.IsNotNull(block);
        Assert.IsFalse(block.IsFallbackSelected);
        Assert.AreEqual(ShapeKind.TextBox, block.FallbackKind);
        Assert.AreEqual("a14", block.RequiredNamespaces.Single().Prefix);
        Assert.IsNotNull(item.Xml);
        Assert.DoesNotContain(PS1902, sink.Codes.Select(static code => code.ToString()));
    }

    [TestMethod]
    public void MathInABareShape_IsRead_AndReportedOncePerShape()
    {
        using Presentation deck = MathDeck.Load(
            MathDeck.Shape(MathDeck.Zone + MathDeck.Zone) + MathDeck.Shape(MathDeck.Zone, 3) + MathDeck.Shape("<a:r><a:t>x</a:t></a:r>", 4) + MathDeck.Block(MathDeck.Shape(MathDeck.Zone, 5), MathDeck.PictureFallback(5)),
            out RecordingDiagnosticsSink sink);

        Assert.HasCount(4, MathDeck.Items(deck));
        Assert.AreEqual(2, sink.Codes.Count(static code => code.ToString() == PS1902));
    }

    [TestMethod]
    public void AnEditInTheEquation_EndsTheUseOfItsXml_AndAnUndoRestoresIt()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Block(MathDeck.Shape(MathDeck.Zone + MathDeck.Zone), MathDeck.PictureFallback()), out _);
        MathItem[] items = MathDeck.Items(deck);
        PresentationHistory history = deck.EnableHistory(HistoryOptions.Default);
        var fraction = (MathFraction)((MathZone)items[0].Content).Nodes.Single();

        // Looking at the lazy properties changes nothing.
        _ = fraction.ControlProperties;
        _ = fraction.Numerator.ControlProperties;
        Assert.IsNotNull(items[0].Xml);

        ((MathRun)fraction.Numerator.Nodes.Single()).Text = "c";
        Assert.IsNull(items[0].Xml);
        Assert.IsNotNull(items[1].Xml);

        _ = history.Undo();
        Assert.IsNotNull(items[0].Xml);
        _ = history.Redo();
        Assert.IsNull(items[0].Xml);
    }

    [TestMethod]
    public void FormattingARunOfTheEquation_EndsTheUseOfItsXml()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Shape(MathDeck.Zone), out _);
        MathItem item = MathDeck.Items(deck).Single();
        var fraction = (MathFraction)((MathZone)item.Content).Nodes.Single();

        fraction.ControlProperties!.Bold = true;

        Assert.IsNull(item.Xml);
    }

    [TestMethod]
    public void RunPropertiesInMath_KeepWhatTheModelDoesNotHold()
    {
        const string Extension = "<a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:thing v=\"1\"/></a:ext></a:extLst>";
        using Presentation deck = MathDeck.Load(
            MathDeck.Shape("<a14:m><m:oMath xmlns:m=\"" + OmmlReadHarness.M + "\"><m:r><a:rPr lang=\"en-US\" x:y=\"z\"><a:blipFill><a:blip r:embed=\"rId10\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>"
                + "<a:latin typeface=\"Cambria Math\"/>" + Extension + "</a:rPr><m:t>x</m:t></m:r></m:oMath></a14:m>"),
            out _);

        var run = (MathRun)((MathZone)MathDeck.Items(deck).Single().Content).Nodes.Single();

        Assert.IsInstanceOfType<PictureFill>(run.DrawingProperties!.Fill);
        Assert.HasCount(1, run.DrawingProperties.Preserved.Where(static payload => payload.Kind == PreservedKind.Extension));
        Assert.HasCount(1, run.DrawingProperties.Preserved.Where(static payload => payload.Kind == PreservedKind.Attribute));
    }

    [TestMethod]
    public void AnUneditedEquation_IsWrittenAsItWasRead_WhenItsSlideChanges()
    {
        string block = MathDeck.Block(MathDeck.Shape("<a14:m  ><m:oMath xmlns:m=\"" + OmmlReadHarness.M + "\"><m:sSup><m:e><m:r><m:t>a</m:t></m:r></m:e><m:sup/></m:sSup><m:future m:val='1'/></m:oMath></a14:m>"), MathDeck.PictureFallback());
        using Presentation deck = MathDeck.Load(block, out _);
        deck.Slides[0].Name = "changed";

        XElement saved = MathDeck.Tree(MathDeck.Save(deck));

        MathDeck.AssertSame(MathDeck.Parse(block), saved.Elements(XName.Get("AlternateContent", MathDeck.Mc)).Single());
    }

    [TestMethod]
    public void AnEditedEquation_IsWrittenFromTheModel()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Block(MathDeck.Shape(MathDeck.Zone + MathDeck.Zone), MathDeck.PictureFallback()), out _);
        var fraction = (MathFraction)((MathZone)MathDeck.Items(deck)[0].Content).Nodes.Single();
        fraction.Kind = MathFractionKind.Skewed;

        XElement[] written = [.. MathDeck.Tree(MathDeck.Save(deck)).Descendants(XName.Get("m", OmmlReadHarness.A14))];

        MathDeck.AssertSame(
            MathDeck.Parse("<a14:m><m:oMath><m:f><m:fPr><m:type m:val=\"skw\"/></m:fPr><m:num><m:r><m:t>a</m:t></m:r></m:num><m:den><m:r><m:t>b</m:t></m:r></m:den></m:f></m:oMath></a14:m>"),
            written[0]);
        MathDeck.AssertSame(MathDeck.Parse(MathDeck.Zone), written[1]);
    }
}
