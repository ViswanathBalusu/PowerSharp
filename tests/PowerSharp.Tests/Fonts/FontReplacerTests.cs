// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Fonts;

/// <summary>Tests of replacing typefaces (T12.18.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontReplacerTests
{
    private const string Panose = "020F0502020204030204";

    [TestMethod]
    [Requirement("FR-LYT-395")]
    public void ReplaceFont_RewritesEveryPlaceAndClearsPanose()
    {
        using var presentation = Presentation.Create();
        Run run = AddRun(presentation);
        run.Properties.Latin = new TextFont("Old Face", Panose, 34);
        run.Properties.EastAsian = new TextFont("old face");
        run.Properties.ComplexScript = new TextFont("Other");
        Paragraph paragraph = run.Paragraph!;
        paragraph.Properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Old Face", Panose));
        paragraph.EndProperties.Latin = new TextFont("Old Face");
        presentation.DefaultTextStyle.GetOrCreateLevel(0).DefaultRunProperties.Latin = new TextFont("Old Face");
        presentation.Masters[0].BodyStyle.GetOrCreateLevel(0).DefaultRunProperties.Symbol = new TextFont("Old Face");

        int count = presentation.Fonts.ReplaceFont("Old Face", "New Face");

        Assert.AreEqual(6, count);
        Assert.AreEqual(new TextFont("New Face", null, 34), run.Properties.Latin);
        Assert.AreEqual(new TextFont("New Face"), run.Properties.EastAsian);
        Assert.AreEqual(new TextFont("Other"), run.Properties.ComplexScript);
        Assert.AreEqual(new BulletTypeface.Explicit(new TextFont("New Face")), paragraph.Properties.BulletFont);
        Assert.AreEqual("New Face", paragraph.EndProperties.Latin!.Typeface);
        Assert.AreEqual("New Face", presentation.Masters[0].BodyStyle.GetLevel(0)!.DefaultRunProperties.Symbol!.Typeface);
        Assert.AreEqual(0, presentation.Fonts.ReplaceFont("Old Face", "New Face"));
    }

    [TestMethod]
    [Requirement("FR-LYT-395")]
    public void ReplaceFont_SlotsAndTheme_AreAsTheOptionsSay()
    {
        using var presentation = Presentation.Create();
        Run run = AddRun(presentation);
        run.Properties.Latin = new TextFont("Old");
        run.Properties.EastAsian = new TextFont("Old");
        ThemeFontCollectionUnder(presentation).Latin = ThemeFontCollectionUnder(presentation).Latin with { Typeface = "Old", Panose = Panose };

        Assert.AreEqual(1, presentation.Fonts.ReplaceFont("Old", "New", new FontReplacementOptions { Slots = [FontSlot.EastAsian] }));
        Assert.AreEqual("Old", run.Properties.Latin!.Typeface);
        Assert.AreEqual("Old", ThemeFontCollectionUnder(presentation).Latin.Typeface);

        Assert.AreEqual(2, presentation.Fonts.ReplaceFont("Old", "New", new FontReplacementOptions { IncludeTheme = true }));
        Assert.AreEqual("New", ThemeFontCollectionUnder(presentation).Latin.Typeface);
        Assert.IsNull(ThemeFontCollectionUnder(presentation).Latin.Panose);

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        output.Position = 0;
        using var again = Presentation.Load(output);
        Assert.AreEqual("New", ThemeFontCollectionUnder(again).Latin.Typeface);
        Assert.AreEqual("New", ((Run)((AutoShape)again.Slides[again.Slides.Count - 1].Shapes.Shapes[again.Slides[again.Slides.Count - 1].Shapes.Shapes.Count - 1]).TextBody!.Paragraphs[0].Items[0]).Properties.Latin!.Typeface);
    }

    [TestMethod]
    [Requirement("FR-LYT-395")]
    public void ReplaceFont_Math_IsRewrittenUnlessTurnedOff()
    {
        using var presentation = Presentation.Create();
        Run run = AddRun(presentation);
        var math = new MathRun("x");
        var zone = new MathZone();
        math.GetOrCreateDrawingProperties().Latin = new TextFont("Old");
        zone.Add(math);
        run.Paragraph!.InsertItem(1, MathItem.FromContent(zone));
        var item = (MathItem)run.Paragraph.Items[1];
        var stored = (MathRun)((MathZone)item.Content).Nodes[0];

        Assert.AreEqual(0, presentation.Fonts.ReplaceFont("Old", "New", new FontReplacementOptions { IncludeMath = false }));
        Assert.AreEqual(1, presentation.Fonts.ReplaceFont("Old", "New"));
        Assert.AreEqual("New", stored.DrawingProperties!.Latin!.Typeface);
    }

    [TestMethod]
    [Requirement("FR-LYT-396")]
    public void ReplaceFonts_AppliesTheRulesInOrder()
    {
        using var presentation = Presentation.Create();
        Run run = AddRun(presentation);
        run.Properties.Latin = new TextFont("A");

        int count = presentation.Fonts.ReplaceFonts([new FontSubstitutionRule("A", "B"), new FontSubstitutionRule("B", "C")]);

        Assert.AreEqual(2, count);
        Assert.AreEqual("C", run.Properties.Latin!.Typeface);
    }

    private static ThemeFontCollection ThemeFontCollectionUnder(Presentation presentation)
    {
        return presentation.Masters[0].Theme.Fonts.Minor;
    }

    private static Run AddRun(Presentation presentation)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(default, "text");
        return (Run)shape.TextBody!.Paragraphs[0].Items[0];
    }
}
