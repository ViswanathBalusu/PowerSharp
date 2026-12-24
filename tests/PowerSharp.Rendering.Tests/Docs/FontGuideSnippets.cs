// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>Compiles and runs the code of the font and text layout guides of <c>docs/user</c> (T12.26.01, T12.26.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontGuideSnippets
{
    [TestMethod]
    public void TheCodeOfTheGuides_IsTheCodeThatRunsHere()
    {
        GuideDocument.AssertCompiled("configuring-fonts.md", "FontGuideSnippets.cs", "docs/user/fonts");
        GuideDocument.AssertCompiled("containers-and-wasm.md", "FontGuideSnippets.cs", "docs/user/fonts");
        GuideDocument.AssertCompiled("layout-and-fitting.md", "FontGuideSnippets.cs", "docs/user/text");
        GuideDocument.AssertLinks("configuring-fonts.md", "docs/user/fonts");
        GuideDocument.AssertLinks("containers-and-wasm.md", "docs/user/fonts");
        GuideDocument.AssertLinks("layout-and-fitting.md", "docs/user/text");
    }

    [TestMethod]
    public void TheCodeOfTheFontGuides_Runs()
    {
        string fontPath = TestFontFiles.Get("Noto Sans").Path;
        byte[] regular = File.ReadAllBytes(fontPath);
        using var presentation = Presentation.Create();
        TextShape(presentation);
        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);

        Sources(Path.GetDirectoryName(fontPath)!, fontPath);
        ApplyResult added = new OperationEngine(OperationRegistry.Core).ApplyJson(presentation, """{ "ops": [ { "op": "addShape", "parent": "slide:256", "kind": "textBox", "bounds": { "x": 0, "y": 0, "width": "3in", "height": "1in" }, "text": [ { "runs": [ { "text": "Text", "font": "Contoso Sans" } ] } ] } ] }""");
        Assert.AreEqual(ApplyStatus.Applied, added.Status);
        Rules(presentation, regular);
        Server(regular, saved.ToArray());
        Missing(presentation, regular);
    }

    [TestMethod]
    public void TheCodeOfTheLayoutGuide_Runs()
    {
        byte[] regular = File.ReadAllBytes(TestFontFiles.Get("Noto Sans").Path);
        using var fonts = FontProvider.Create(new FontOptions { Sources = new FontSources { MemoryFonts = [regular], IncludeSystemFonts = false }, DefaultRegularFont = "Noto Sans" });
        using var presentation = Presentation.Create();
        TextBody body = TextShape(presentation).TextBody!;

        Measure(body, fonts);
        Autofitting(body, fonts);
        Explain(body, fonts);
        Fit(body, fonts);
    }

    private static AutoShape TextShape(Presentation presentation)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(3), Length.FromInches(1)));
        shape.TextBody!.SetText("Revenue grew in every region, and the north grew the most. The plan for next year follows.");
        return shape;
    }

    private static void Sources(string folder, string file)
    {
        var options = new FontOptions
        {
            Sources = new FontSources
            {
                Folders = [folder],
                Files = [file],
                IncludeSystemFonts = false,
            },
        };
        using var provider = FontProvider.Create(options);
        IReadOnlyList<FontFamilyInfo> families = provider.GetFamilies();

        Assert.AreNotEqual(0, families.Count);
    }

    private static void Rules(Presentation presentation, byte[] regular)
    {
        var options = new FontOptions
        {
            Sources = new FontSources { MemoryFonts = [regular], IncludeSystemFonts = false },
            SubstitutionRules = [new FontSubstitutionRule("Contoso Sans", "Noto Sans")],
            FallbackRules = [new FontFallbackRule(0x0370, 0x03FF, ["Noto Sans"])],
            DefaultRegularFont = "Noto Sans",
        };
        using var provider = FontProvider.Create(options);

        // What was replaced, by what and why, for the text of a presentation.
        IReadOnlyList<FontSubstitutionUse> used = presentation.GetSubstitutions(provider);

        Assert.IsTrue(used.Any(static use => use.Info.RequestedTypeface == "Contoso Sans" && use.Info.UsedFamily == "Noto Sans"));
    }

    private static void Server(byte[] regular, byte[] deck)
    {
        var fonts = new FontOptions
        {
            Sources = new FontSources { MemoryFonts = [regular], IncludeSystemFonts = false },
            DefaultRegularFont = "Noto Sans",
        };
        using var stream = new MemoryStream(deck);
        using var presentation = Presentation.Load(stream, new LoadOptions { Fonts = fonts });
        using var provider = FontProvider.Create(fonts);
        LayoutServices layout = RenderingLayoutServices.Create(provider);

        Assert.IsNotNull(layout);
        Assert.AreEqual(1, presentation.Slides.Count);
    }

    private static void Missing(Presentation presentation, byte[] regular)
    {
        using var provider = FontProvider.Create(new FontOptions { Sources = new FontSources { MemoryFonts = [regular], IncludeSystemFonts = false }, DefaultRegularFont = "Noto Sans" });
        IReadOnlyList<FontSubstitutionUse> substitutions = presentation.GetSubstitutions(provider);
        GlyphCoverageReport coverage = presentation.AnalyzeGlyphCoverage(provider);

        Assert.IsNotNull(substitutions);
        Assert.IsNotNull(coverage);
    }

    private static void Measure(TextBody body, IFontProvider fonts)
    {
        var options = new MeasureOptions { Fonts = fonts };
        TextMeasurement measured = body.MeasureText(options);
        int lines = measured.Paragraphs[0].LineCount;
        bool fits = measured.Overflow.Fits;
        float missing = measured.Overflow.ExcessHeightPt;
        IReadOnlyList<string> columns = body.SplitByColumns(options);

        Assert.IsGreaterThan(0, lines);
        Assert.IsTrue(fits || missing > 0);
        Assert.AreEqual(1, columns.Count);
    }

    private static void Autofitting(TextBody body, IFontProvider fonts)
    {
        body.Properties.Autofit = new Autofit.Normal();
        bool stale = body.IsLayoutDirty;
        body.RecomputeAutofit(new MeasureOptions { Fonts = fonts });
        Autofit? written = body.Properties.Autofit;

        Assert.IsFalse(body.IsLayoutDirty);
        Assert.IsNotNull(written);
    }

    private static void Explain(TextBody body, IFontProvider fonts)
    {
        LayoutExplanation explanation = body.ExplainTextLayout(new MeasureOptions { Fonts = fonts });
        bool fits = explanation.Fits;
        int? firstOverflow = explanation.FirstOverflowParagraph;

        Assert.AreNotEqual(0, explanation.Lines.Count);
        Assert.IsTrue(fits || firstOverflow is not null);
    }

    private static void Fit(TextBody body, IFontProvider fonts)
    {
        Length size = body.FindMaxFontSize(new FitOptions { Fonts = fonts, MinFontSize = Length.FromPoints(8), MaxFontSize = Length.FromPoints(40) });
        TextCapacity capacity = body.EstimateCapacity("The quick brown fox. ", new MeasureOptions { Fonts = fonts });

        Assert.IsGreaterThan(0, size.Emu);
        Assert.IsGreaterThan(0, capacity.Characters);
    }
}
