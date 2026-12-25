// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Export.Pdf.Tests.Fonts;
using PowerSharp.Export.Svg.Lint;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Lint;

/// <summary>PSL2901, PSL2902 and PSL2903, what SVG and EMF files have in another form (T29.15.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SVG-155")]
public sealed class SvgPreflightRuleTests
{
    private static readonly RenderOptions s_fonts = new()
    {
        Fonts = new FontOptions
        {
            Sources = new FontSources { IncludeSystemFonts = false, MemoryFonts = [SyntheticTrueTypeFont.Build()] },
            DefaultRegularFont = "Synth",
        },
    };

    [TestMethod]
    public void EffectsWithoutAFilter_AreCountedByKind()
    {
        using Presentation presentation = ExportDecks.Shapes(2);
        Shape(presentation, 0).Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(5)));
        Assert.IsEmpty(Find(presentation, "PSL2901", Svg()));

        // A shadow that is smaller than its shape is no filter.
        Shape(presentation, 0).Format.Effects = new EffectList(OuterShadow: SmallShadow());
        Shape(presentation, 1).Format.Effects = new EffectList(OuterShadow: SmallShadow());
        LintFinding[] findings = Find(presentation, "PSL2901", Svg());
        Assert.HasCount(2, findings);
        Assert.Contains("1 effects are written as images: outerShadow 1", findings[0].Message);
        Assert.IsEmpty(findings[0].SuggestedOps);
        Assert.Contains("wysiwyg", new SvgEffectsRule().Descriptor.Info.Remediation);
    }

    [TestMethod]
    public void TheModeOfTheRequest_DecidesWhatHappensToEffects()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        Shape(presentation, 0).Format.Effects = new EffectList(OuterShadow: SmallShadow());
        Assert.Contains("left out", Find(presentation, "PSL2901", Svg(SvgExportOptions.Default with { Effects = SvgEffectsMode.Drop })).Single().Message);

        // Images are what the request asks for.
        Assert.IsEmpty(Find(presentation, "PSL2901", Svg(SvgExportOptions.Default with { Effects = SvgEffectsMode.RasterIslands })));
    }

    [TestMethod]
    [Requirement("FR-SVG-069")]
    public void TextThatBecomesOutlines_IsCounted_WithItsLanguages()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        TextBody text = presentation.Slides[0].Shapes.Shapes.AddTextBox(ExportDecks.Box(50, 100, 300, 50), "AB").TextBody!;
        SetFont(text, "en-US");
        LintOptions options = Svg(SvgExportOptions.Default with { Rendering = s_fonts });
        Assert.IsEmpty(Find(presentation, "PSL2902", options));

        // Arabic letters take their form from their neighbors.
        TextBody arabic = presentation.Slides[0].Shapes.Shapes.AddTextBox(ExportDecks.Box(50, 200, 300, 50), "\u0628\u0628").TextBody!;
        SetFont(arabic, "ar-SA");
        LintFinding finding = Find(presentation, "PSL2902", options).Single();
        Assert.Contains("1 runs become outlines", finding.Message);
        Assert.Contains("ar-SA", finding.Message);

        // Outlines are what the request asks for.
        Assert.IsEmpty(Find(presentation, "PSL2902", Svg(SvgExportOptions.Default with { Rendering = s_fonts, Text = SvgTextMode.Outlines })));
    }

    [TestMethod]
    public void GradientInGdiRecords_IsCounted_AndTheModeWithoutThemHasNone()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        var emf = new LintOptions { Profile = "export:emf", OnlyEnabledRules = true };
        Assert.IsEmpty(Find(presentation, "PSL2903", emf));

        // One transparent color stays an outline: only its color is a pixel.
        Shape(presentation, 0).Format.Fill = new SolidFill(ColorSpec.FromSrgb(20, 90, 200).WithAlpha(Ratio.FromPercent(50)));
        Assert.IsEmpty(Find(presentation, "PSL2903", emf));

        Shape(presentation, 0).Format.Fill = new GradientFill(
            [new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(250, 60, 20)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(20, 40, 240))], new LinearShading(Angle.Zero, false), null, TileFlip.None, null);
        LintFinding finding = Find(presentation, "PSL2903", emf).Single();
        Assert.Contains("1 parts", finding.Message);
        Assert.Contains("emfPlusOnly", new EmfGdiFallbackRule().Descriptor.Info.Remediation);

        var plus = new EmfDeckOptions { Emf = EmfExportOptions.Default with { Mode = EmfMode.EmfPlusOnly } };
        Assert.IsEmpty(Find(presentation, "PSL2903", emf with { Export = new ExportLintSettings { Options = plus } }));
        Assert.IsEmpty(Find(presentation, "PSL2903", emf with { Export = new ExportLintSettings { SkipsTrials = true } }));
        Assert.IsEmpty(Find(presentation, "PSL2903", new LintOptions()));
    }

    private static OuterShadow SmallShadow()
    {
        return new OuterShadow(
            ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(4), Length.FromPoints(3), Angle.FromDegrees(45), Ratio.FromPercent(90), Ratio.FromPercent(90), default, default, RectAlignment.Center, true);
    }

    private static AutoShape Shape(Presentation presentation, int slide)
    {
        return (AutoShape)presentation.Slides[slide].Shapes.Shapes[0];
    }

    private static void SetFont(TextBody body, string language)
    {
        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            run.Properties.Latin = new TextFont("Synth");
            run.Properties.ComplexScript = new TextFont("Synth");
            run.Properties.Language = language;
        }
    }

    private static LintOptions Svg(SvgExportOptions? options = null)
    {
        return new LintOptions
        {
            Profile = "export:svg",
            OnlyEnabledRules = true,
            Export = options is null ? null : new ExportLintSettings { Options = new SvgDeckOptions { Svg = options } },
        };
    }

    private static LintFinding[] Find(Presentation presentation, string rule, LintOptions options)
    {
        LintReport report = new DeckLinter(new LintRuleRegistryBuilder().Add(new SvgLintModule()).Build()).Lint(presentation, options);
        Assert.IsFalse(report.Notes.Any(static note => note.Kind == LintNoteKind.RuleFailed), string.Join("; ", report.Notes.Select(static note => note.Message)));
        return [.. report.Findings.Where(finding => finding.RuleId == rule)];
    }
}
