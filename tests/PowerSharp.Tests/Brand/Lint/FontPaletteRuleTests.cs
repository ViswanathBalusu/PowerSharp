// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Brand.Lint;

/// <summary>The brand rules PSL4001 and PSL4002 (T40.16.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-102")]
[Requirement("FR-ENH-910")]
public sealed class FontPaletteRuleTests
{
    private static (Presentation Presentation, AutoShape Shape) NewDeck(string text)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(default, text);
        return (presentation, shape);
    }

    private static Run FirstRun(AutoShape shape)
    {
        return (Run)shape.TextBody!.Paragraphs[0].Items[0];
    }

    private static BrandKit Kit(string[] fonts, params ColorSpec[] palette)
    {
        return new BrandKit(fonts, palette, Length.Zero, Length.Zero, [], []);
    }

    private static List<LintFinding> Run(Presentation presentation, BrandKit? kit)
    {
        return [.. new DeckLinter().Lint(presentation, new LintOptions { BrandKit = kit }).Findings.Where(static f => f.RuleId.StartsWith("PSL40", System.StringComparison.Ordinal))];
    }

    private static object? Value(LintFinding finding, string name)
    {
        LintValue value = finding.Values.Single(v => v.Name == name);
        return value.Number is { } number ? number : value.Text;
    }

    [TestMethod]
    public void WithoutAKit_NothingIsReported()
    {
        (Presentation presentation, AutoShape shape) = NewDeck("abc");
        FirstRun(shape).Properties.Latin = new TextFont("Comic Sans MS");

        Assert.IsEmpty(Run(presentation, null));
    }

    [TestMethod]
    public void AFontOutsideTheKit_IsReportedForItsRunAndSlot()
    {
        (Presentation presentation, AutoShape shape) = NewDeck("abc \u65E5\u672C");
        Run run = FirstRun(shape);
        run.Properties.Latin = new TextFont("Comic Sans MS");
        run.Properties.EastAsian = new TextFont("MS Mincho");

        List<LintFinding> findings = Run(presentation, Kit(["ms mincho"]));

        LintFinding finding = findings.Single();
        Assert.AreEqual("PSL4001", finding.RuleId);
        Assert.AreEqual("Comic Sans MS", Value(finding, "font"));
        Assert.AreEqual("latin", Value(finding, "slot"));
        Assert.AreEqual(ElementRef(run), finding.Ref.ToString());

        // Both allowed: nothing. The East Asian slot alone disallowed: one finding for it.
        Assert.IsEmpty(Run(presentation, Kit(["Comic Sans MS", "MS Mincho"])));
        Assert.AreEqual("eastAsian", Value(Run(presentation, Kit(["Comic Sans MS"])).Single(), "slot"));
    }

    [TestMethod]
    public void AColorOutsideTheTolerance_IsReportedWithTheNearestColor()
    {
        (Presentation presentation, AutoShape shape) = NewDeck("abc");
        shape.Format.Fill = new SolidFill(ColorSpec.FromSrgb(0, 255, 0));

        // CIEDE2000 of sRGB green and red is 86.61; of green and blue 83.19 (computed from the CIEDE2000 formula).
        LintFinding finding = Run(presentation, Kit([], ColorSpec.FromSrgb(255, 0, 0), ColorSpec.FromSrgb(0, 0, 255))).Single(static f => f.Values.Any(static v => v.Text == "fill"));

        Assert.AreEqual("PSL4002", finding.RuleId);
        Assert.AreEqual("#00FF00", Value(finding, "color"));
        Assert.AreEqual("#0000FF", Value(finding, "nearest"));
        Assert.AreEqual(83.19, (double)Value(finding, "deltaE")!, 0.05);
    }

    [TestMethod]
    public void PaletteColorsAndThemeColors_AreNotReported()
    {
        (Presentation presentation, AutoShape shape) = NewDeck("abc");
        BrandKit kit = Kit([], ColorSpec.FromSrgb(10, 20, 30));
        shape.Format.Fill = new SolidFill(ColorSpec.FromScheme(SchemeColor.Accent2));
        shape.Style = new ShapeStyleReference { Font = new FontReference(ThemeFontCollectionIndex.Minor, ColorSpec.FromSrgb(10, 20, 31)) };

        Assert.IsEmpty(Run(presentation, kit));
    }

    [TestMethod]
    public void ATextColor_IsReportedForItsRun()
    {
        (Presentation presentation, AutoShape shape) = NewDeck("abc");
        shape.Style = new ShapeStyleReference { Font = new FontReference(ThemeFontCollectionIndex.Minor, ColorSpec.FromSrgb(255, 0, 255)) };

        LintFinding finding = Run(presentation, Kit([], ColorSpec.FromSrgb(10, 20, 30))).Single(static f => f.Values.Any(static v => v.Text == "text"));

        Assert.AreEqual("#FF00FF", Value(finding, "color"));
        Assert.AreEqual(ElementRef(FirstRun(shape)), finding.Ref.ToString());
    }
    private static string ElementRef(Run run)
    {
        return PowerSharp.AgentInterface.ElementRef.Of(run).ToString();
    }
}
