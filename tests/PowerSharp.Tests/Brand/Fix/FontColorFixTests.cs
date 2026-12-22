// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Brand;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Brand.Fixtures;

namespace PowerSharp.Tests.Brand.Fix;

/// <summary>The font and color fixes of <c>applyBrandKit</c> (T40.16.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-103")]
public sealed class FontColorFixTests
{
    private const string Kit = """{ "allowedFonts": [ "Contoso Display", "Contoso Text" ], "palette": [ "accent1", "#FF0000" ] }""";

    private static ApplyBrandKitOperation Operation(string kit = Kit)
    {
        return new ApplyBrandKitOperation { Kit = JsonElement.Parse(kit) };
    }

    private static Run FirstRun(Shape shape)
    {
        return (Run)((AutoShape)shape).TextBody!.Paragraphs[0].Items[0];
    }

    [TestMethod]
    public void Fonts_AreReplacedByTheThemeFontOfTheRole()
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        var title = (AutoShape)BrandDeckBuilder.Title(slide);
        title.TextBody!.SetText("Head");
        AutoShape box = slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(10, 200, 200, 50), "body");
        FirstRun(title).Properties.Latin = new TextFont("Comic Sans MS");
        FirstRun(box).Properties.Latin = new TextFont("Comic Sans MS");

        _ = BrandDeckBuilder.ApplyAll(presentation, [Operation()]);

        Assert.AreEqual("+mj-lt", FirstRun(title).Properties.Latin!.Typeface);
        Assert.AreEqual("+mn-lt", FirstRun(box).Properties.Latin!.Typeface);
        Assert.IsEmpty(BrandDeckBuilder.Lint(presentation, new BrandKit(["Contoso Display", "Contoso Text"], [], default, default, [], [])));
    }

    [TestMethod]
    public void ColorsWithinTheTolerance_SnapAndFartherOnesStayWithAWarning()
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        AutoShape near = slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(10, 200, 200, 50), "a");
        near.Format.Fill = new SolidFill(ColorSpec.FromSrgb(254, 0, 0));
        ColorF accent = slide.GetEffectiveTheme().Resolve(ColorSpec.FromScheme(SchemeColor.Accent1));
        AutoShape themed = slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(10, 300, 200, 50), "b");
        themed.Format.Fill = new SolidFill(ColorSpec.FromSrgb((byte)((accent.R * 255) + 0.5f), (byte)((accent.G * 255) + 0.5f), (byte)((accent.B * 255) + 0.5f)));
        AutoShape far = slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(10, 400, 200, 50), "c");
        far.Format.Fill = new SolidFill(ColorSpec.FromSrgb(0, 255, 0));

        ApplyResult result = BrandDeckBuilder.ApplyAll(presentation, [Operation()]);

        Assert.AreEqual(ColorSpec.FromSrgb(255, 0, 0), ((SolidFill)near.Format.Fill!).Color);
        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Accent1), ((SolidFill)themed.Format.Fill!).Color);
        Assert.AreEqual(ColorSpec.FromSrgb(0, 255, 0), ((SolidFill)far.Format.Fill!).Color);
        OperationDiagnostic warning = result.Operations[0].Diagnostics.Single(d => d.Code == "PSA4013");
        StringAssert.Contains(warning.Message, "PSL4002", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void TheSuggestedOperation_ClearsAColorBeyondTheTolerance()
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        AutoShape box = slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(10, 200, 200, 50), "a");
        box.Format.Fill = new SolidFill(ColorSpec.FromSrgb(0, 255, 0));
        var kit = new BrandKit([], [ColorSpec.FromSrgb(255, 0, 0)], default, default, [], []);

        LintFinding finding = BrandDeckBuilder.Lint(presentation, kit).Single(static f => f.Values.Any(static v => v.Text == "fill"));
        _ = BrandDeckBuilder.ApplyAll(presentation, finding.SuggestedOps);

        Assert.AreEqual(ColorSpec.FromSrgb(255, 0, 0), ((SolidFill)box.Format.Fill!).Color);
        Assert.IsFalse(BrandDeckBuilder.Lint(presentation, kit).Any(static f => f.Values.Any(static v => v.Text == "fill")));
    }
}
