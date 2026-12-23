// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Import.Pdf.Tests.Fixtures.TaggedFile;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of titles and bodies in placeholders (T31.21.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-281")]
[Requirement("SR-IMP-012")]
public sealed class SemanticPlaceholderTests
{
    private static readonly TagNode s_none = E("Document");

    // The placeholders with their texts, and the other text boxes.
    private static string Describe(byte[] file, SlideLayoutType layout = SlideLayoutType.SingleObject, bool isOn = true)
    {
        using var presentation = Presentation.Create();
        return string.Join('|', Add(presentation, file, layout, isOn).Shapes.Shapes.OfType<AutoShape>()
            .Where(static shape => !string.IsNullOrEmpty(shape.TextBody?.GetPlainText())).Select(static shape => $"{shape.Placeholder?.Type.ToString() ?? "-"}:{shape.TextBody!.GetPlainText().ReplaceLineEndings("/")}"));
    }

    private static Slide Add(Presentation presentation, byte[] file, SlideLayoutType layout = SlideLayoutType.SingleObject, bool isOn = true)
    {
        var options = new PdfImportOptions { SemanticPlaceholders = isOn, Layout = presentation.Masters[0].Layouts.First(item => item.LayoutType == layout) };
        return ImportFile(presentation, file, options).Slides[0];
    }

    [TestMethod]
    [DataRow(true, "Title:Big|Object:some text")]
    [DataRow(false, "-:Big|-:some text")]
    public void ATitleAndTheOnlyOtherText_GoIntoPlaceholders(bool isOn, string expected)
    {
        Assert.AreEqual(expected, Describe(Create(Show(null, 10, 260, "Big", 20) + Show(null, 10, 150, "some text"), s_none), isOn: isOn));
    }

    [TestMethod]
    [DataRow(12.9, 260, "-:Big|-:text")]
    [DataRow(13.1, 260, "Title:Big|Object:text")]
    [DataRow(20, 180, "-:Big|-:text")]
    public void TheSizeAndThePlace_MakeATitle(double size, double y, string expected)
    {
        Assert.AreEqual(expected, Describe(Create(Show(null, 10, y, "Big", size) + Show(null, 10, 100, "text"), s_none)));
    }

    [TestMethod]
    public void FourLinesAndArtifacts_AreNoTitle()
    {
        string lines = string.Concat(Enumerable.Range(0, 4).Select(static i => Show(null, 10, 280 - (18 * i), "Big", 16)));
        Assert.DoesNotContain("Title", Describe(Create(lines + Show(null, 10, 100, "text"), s_none)));
        Assert.DoesNotContain("Title", Describe(Create("/Artifact BMC " + Show(null, 10, 260, "Big", 16) + "EMC " + Show(null, 10, 100, "text"), s_none)));
    }

    [TestMethod]
    public void TheTopmostOfTwo_IsTheTitle()
    {
        Assert.AreEqual("Title:High|-:some text|-:Low", Describe(Create(Show(null, 200, 240, "Low", 16) + Show(null, 10, 280, "High", 16) + Show(null, 10, 100, "some") + Show(null, 10, 88, "text"), s_none)));
    }

    [TestMethod]
    public void MoreThanOneOtherText_StaysInTextBoxes()
    {
        Assert.AreEqual("Title:Big|-:one|-:two", Describe(Create(Show(null, 10, 260, "Big", 20) + Show(null, 10, 150, "one") + Show(null, 200, 150, "two"), s_none)));
    }

    [TestMethod]
    [DataRow("Title")]
    [DataRow("H1")]
    public void TheStructure_NamesTheTitle(string type)
    {
        byte[] file = Create(Show(0, 10, 260, "Big", 30) + Show(1, 10, 100, "small", 8), E("Document", E("P", 0), E(type, 1)));
        Assert.AreEqual("Object:Big|Title:small", Describe(file));
    }

    [TestMethod]
    public void ALayoutWithoutTitle_ChangesNothing()
    {
        Assert.AreEqual("-:Big|-:text", Describe(Create(Show(null, 10, 260, "Big", 20) + Show(null, 10, 150, "text"), s_none), SlideLayoutType.Blank));
    }

    [TestMethod]
    public void TheLookAndThePlace_StayThoseOfThePage()
    {
        byte[] file = Create(Show(null, 10, 260, "Big", 20) + Show(null, 10, 150, "text"), s_none);
        using var first = Presentation.Create();
        using var second = Presentation.Create();
        AutoShape[] plain = [.. Add(first, file, isOn: false).Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.IsTextBox)];
        Slide slide = Add(second, file);
        AutoShape[] filled = [.. slide.Shapes.Shapes.OfType<AutoShape>()];
        Assert.HasCount(2, filled.Where(static shape => shape.Placeholder?.Type is PlaceholderType.Title or PlaceholderType.Object), "The empty ones are gone.");
        for (int i = 0; i < plain.Length; i++)
        {
            AutoShape shape = filled.Single(shape => shape.TextBody?.GetPlainText() == plain[i].TextBody!.GetPlainText());
            Assert.AreEqual(plain[i].GetEffectiveFrame().Value, shape.GetEffectiveFrame().Value);
            Assert.AreEqual(Format(plain[i]), Format(shape));
        }

        static string Format(AutoShape shape)
        {
            EffectiveParagraphProperties paragraph = shape.TextBody!.Paragraphs[0].GetEffective();
            EffectiveRunProperties run = shape.TextBody.Paragraphs[0].Runs.First().GetEffective();
            EffectiveTextBodyProperties body = shape.TextBody.GetEffective();
            return string.Join(' ', paragraph.Alignment, paragraph.MarginLeft, paragraph.Indent, paragraph.LineSpacing, paragraph.SpaceBefore, paragraph.SpaceAfter, paragraph.Bullet, run.Size, run.Bold,
                run.Italic, run.Caps, run.Spacing, body.Anchor, body.Wrap, body.InsetLeft, body.InsetTop, body.Autofit, body.VerticalType);
        }
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void TheLinter_FindsTheTitle(bool isOn, bool isMissing)
    {
        using var presentation = Presentation.Create();
        _ = Add(presentation, Create(Show(null, 10, 260, "Big", 20) + Show(null, 10, 150, "text"), s_none), isOn: isOn);
        Assert.AreEqual(isMissing, new DeckLinter().Lint(presentation).Findings.Any(static finding => finding.RuleId == "PSL3801"));
    }
}
