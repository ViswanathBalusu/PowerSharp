// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Refs;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Fonts;

/// <summary>The used fonts of a presentation (T12.18.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-390")]
public sealed class UsedFontsTests
{
    private static UsedFont? Find(Presentation presentation, string typeface, FontSlot slot)
    {
        return presentation.Fonts.GetUsedFonts().SingleOrDefault(font => font.Typeface == typeface && font.Slot == slot);
    }

    [TestMethod]
    public void ThemeReferences_AreResolvedToTheThemeTypeface()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        RefFixtures.TextShape shape = RefFixtures.AddTextShape(slide);
        Run run = shape.EnsureTextBody().Paragraphs[0].AppendRun("abc");
        run.Properties.Latin = TextFont.FromTheme(ThemeFontRef.MajorLatin);
        string major = slide.GetEffectiveTheme().Fonts.Major.Latin.Typeface;

        UsedFont? used = Find(presentation, major, FontSlot.Latin);

        Assert.IsNotNull(used);
        Assert.IsGreaterThanOrEqualTo(3, used.CharacterCount);
        Assert.Contains(ElementRef.Of(slide).Append(RefStep.Shape(shape.Id)), used.Refs);
        Assert.IsFalse(presentation.Fonts.GetUsedFonts().Any(font => font.Typeface.StartsWith('+')));
    }

    [TestMethod]
    public void EastAsianRuns_CountInTheEastAsianSlot()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Run run = RefFixtures.AddTextShape(slide).EnsureTextBody().Paragraphs[0].AppendRun("ab\u65E5\u672C\u8A9E");
        run.Properties.Latin = new TextFont("Contoso Sans");
        run.Properties.EastAsian = new TextFont("Contoso Mincho");

        Assert.AreEqual(2, Find(presentation, "Contoso Sans", FontSlot.Latin)!.CharacterCount);
        Assert.AreEqual(3, Find(presentation, "Contoso Mincho", FontSlot.EastAsian)!.CharacterCount);
        Assert.IsNull(Find(presentation, "Contoso Mincho", FontSlot.Latin));
    }

    [TestMethod]
    public void ABulletInASymbolFont_IsCountedForThatFont()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Paragraph paragraph = RefFixtures.AddTextShape(slide).EnsureTextBody().Paragraphs[0];
        _ = paragraph.AppendRun("item");
        paragraph.Properties.Bullet = new Bullet.Character("\u00A7");
        paragraph.Properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Wingdings", charset: 2));

        UsedFont? used = Find(presentation, "Wingdings", FontSlot.Symbol);

        Assert.IsNotNull(used);
        Assert.AreEqual(1, used.CharacterCount);
    }

    [TestMethod]
    public void ABulletOfAParagraphWithoutText_IsListedButNotCounted()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Paragraph paragraph = RefFixtures.AddTextShape(slide).EnsureTextBody().Paragraphs[0];
        paragraph.Properties.Bullet = new Bullet.Character("*");
        paragraph.Properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Contoso Dingbats"));

        Assert.AreEqual(0, Find(presentation, "Contoso Dingbats", FontSlot.Latin)!.CharacterCount);
    }

    [TestMethod]
    public void UnusedThemeFonts_AreListedWithoutCharacters()
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        // The East Asian and complex-script theme fonts format no text of the template.
        master.Theme.Fonts.Major.ComplexScript = new ThemeFont("Contoso Unused");

        UsedFont? used = Find(presentation, "Contoso Unused", FontSlot.ComplexScript);

        Assert.IsNotNull(used);
        Assert.AreEqual(0, used.CharacterCount);
        Assert.Contains(ElementRef.Of(master), used.Refs);
    }
    [TestMethod]
    public void NamesThatDifferInCase_AreOneFont()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Paragraph paragraph = RefFixtures.AddTextShape(slide).EnsureTextBody().Paragraphs[0];
        paragraph.AppendRun("ab").Properties.Latin = new TextFont("Contoso Sans");
        paragraph.AppendRun("cd").Properties.Latin = new TextFont("CONTOSO SANS");

        Assert.AreEqual(4, Find(presentation, "Contoso Sans", FontSlot.Latin)!.CharacterCount);
    }
}
