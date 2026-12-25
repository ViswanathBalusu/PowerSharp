// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Agent.Lint.Fixtures;
using PowerSharp.Rendering.Tests.Fonts;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Export.Lint;

/// <summary>The rules of the export preflight that need the layout: PSL2701, PSL2702 and PSL2705 (T27.23.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-488")]
public sealed class RenderingPreflightRuleTests
{
    private const string Restricted = "Restricted Font";
    private const ushort RestrictedLicense = 0x0002;
    private const ushort PreviewAndPrint = 0x0004;

    [TestMethod]
    [Requirement("FR-XPS-112")]
    [Requirement("FR-SVG-155")]
    [DataRow("export:pdf")]
    [DataRow("export:xps")]
    [DataRow("export:svg")]
    [DataRow("export:emf")]
    public void FontThatMayNotBeEmbedded_IsReported_AndTheThemeFontClearsIt(string profile)
    {
        using var deck = new FontLintDeck(EmbeddingTestFont.Create(Restricted, fsType: RestrictedLicense)) { Options = new LintOptions { Profile = profile } };
        SetThemeFonts(deck.Presentation, FontLintDeck.Main);
        _ = deck.Box("Good text");
        _ = deck.Box("First", Restricted);
        _ = deck.Box("Second", Restricted);

        LintFinding finding = deck.FixAndRecheck("PSL2701");
        Assert.AreEqual("PSL2701", finding.RuleId);
        Assert.Contains(Restricted, finding.Message);
        Assert.Contains("2 places", finding.Message);
        var fix = (FormatTextOperation)finding.SuggestedOps.Single();
        Assert.AreEqual("+mn-lt", fix.Format.Font);
    }

    [TestMethod]
    public void FontWithoutAThemeFontInItsPlace_HasNoFix()
    {
        using var deck = new FontLintDeck(EmbeddingTestFont.Create(Restricted, fsType: RestrictedLicense)) { Options = new LintOptions { Profile = "export:pdf" } };
        SetThemeFonts(deck.Presentation, Restricted);
        _ = deck.Box("Text", Restricted);
        Assert.IsEmpty(deck.Findings("PSL2701").Single().SuggestedOps);
    }

    [TestMethod]
    public void FontsThatMayBeEmbedded_AndRunsWithoutAProfile_FindNothing()
    {
        using var deck = new FontLintDeck(EmbeddingTestFont.Create("Preview", fsType: PreviewAndPrint), EmbeddingTestFont.Create(Restricted, fsType: RestrictedLicense));
        _ = deck.Box("Text", "Preview");
        deck.Options = new LintOptions { Profile = "export:pdf" };
        Assert.IsEmpty(deck.Findings("PSL2701"));

        _ = deck.Box("Text", Restricted);
        Assert.HasCount(1, deck.Findings("PSL2701"));
        deck.Options = LintOptions.Default;
        Assert.IsEmpty(deck.Findings("PSL2701"));

        // The file takes the picture of the slide only.
        deck.Options = new LintOptions { Profile = "export:png" };
        Assert.IsEmpty(deck.Findings("PSL2701"));
    }

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void TransparentParts_AreCounted_WithTheirShareOfTheSlide()
    {
        using var deck = new FontLintDeck { Options = new LintOptions { Profile = "export:pdf:pdfa-1b" } };
        double width = deck.Presentation.SlideSize.Width.ToPoints();
        double height = deck.Presentation.SlideSize.Height.ToPoints();
        AddRectangle(deck, 0, 0, width / 4, height / 2, alpha: 1);
        Assert.IsEmpty(deck.Findings("PSL2702"));

        // A quarter of the slide in two parts that do not touch.
        AddRectangle(deck, 0, 0, width / 4, height / 2, alpha: 0.5);
        AddRectangle(deck, width / 2, height / 2, width / 4, height / 2, alpha: 0.5);
        LintFinding finding = deck.Findings("PSL2702").Single();
        Assert.Contains("2 transparent regions, 25 percent", finding.Message);
        Assert.IsEmpty(finding.SuggestedOps);

        // Parts that overlap are one image.
        AddRectangle(deck, width / 8, 0, width / 2, height, alpha: 0.5);
        Assert.Contains("1 transparent regions", deck.Findings("PSL2702").Single().Message);

        deck.Options = new LintOptions { Profile = "export:pdf:pdfa-2b" };
        Assert.IsEmpty(deck.Findings("PSL2702"));
    }

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void TransparentGradientsAndEffects_AreFoundToo()
    {
        using var deck = new FontLintDeck { Options = new LintOptions { Profile = "export:pdf:pdfa-1a" } };
        AutoShape gradient = AddRectangle(deck, 100, 100, 50, 50, alpha: 1);
        gradient.Format.Fill = new GradientFill(
            [new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(10, 20, 30)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(10, 20, 30).WithAlpha(Ratio.Zero))],
            new LinearShading(Angle.FromDegrees(0), null), null, TileFlip.None, null);
        AddRectangle(deck, 300, 100, 50, 50, alpha: 1).Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(5)));
        Assert.Contains("2 transparent regions", deck.Findings("PSL2702").Single().Message);
    }

    [TestMethod]
    [DataRow(300, 72, true)]
    [DataRow(300, 144, false)]
    [DataRow(0, 72, false)]
    public void PictureWithTooManyPixels_IsReported_WithWhatIsSaved(int sufficient, double size, bool isReported)
    {
        // 600 pixels over 72 points are 600 pixels per inch, and over 144 points 300.
        using var deck = new FontLintDeck
        {
            Options = new LintOptions { Profile = "export:pdf", Export = new ExportLintSettings { SufficientResolution = sufficient } },
        };
        byte[] file = Noise(600);
        ImageReference image = deck.Presentation.Images.Add(file).Reference;
        _ = deck.Slide.Shapes.Shapes.AddPicture(image, FitTestDeck.Bounds(50, 50, size, size));

        LintFinding[] findings = deck.Findings("PSL2705");
        Assert.HasCount(isReported ? 1 : 0, findings);
        if (isReported)
        {
            Assert.Contains("600 pixels per inch", findings[0].Message);
            Assert.Contains(FormattableString.Invariant($"{Math.Round(file.Length * 0.75 / 1024)} KB"), findings[0].Message);
            Assert.IsEmpty(findings[0].SuggestedOps);
        }
    }

    [TestMethod]
    public void HiddenSlides_AreNotLookedAt()
    {
        using var deck = new FontLintDeck(EmbeddingTestFont.Create(Restricted, fsType: RestrictedLicense)) { Options = new LintOptions { Profile = "export:pdf:pdfa-1b" } };
        _ = deck.Box("Text", Restricted);
        AddRectangle(deck, 10, 10, 50, 50, alpha: 0.5);
        deck.Slide.Hidden = true;
        Assert.IsEmpty(deck.Findings("PSL2701"));
        Assert.IsEmpty(deck.Findings("PSL2702"));
        deck.Options = deck.Options with { Export = new ExportLintSettings { IncludeHidden = true } };
        Assert.HasCount(1, deck.Findings("PSL2701"));
        Assert.HasCount(1, deck.Findings("PSL2702"));
    }

    private static AutoShape AddRectangle(FontLintDeck deck, double x, double y, double width, double height, double alpha)
    {
        AutoShape shape = deck.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, FitTestDeck.Bounds(x, y, width, height));
        var color = ColorSpec.FromSrgb(20, 90, 200);
        shape.Format.Fill = new SolidFill(alpha < 1 ? color.WithAlpha(Ratio.FromFraction(alpha)) : color);
        shape.Format.Line = new LineProperties { Fill = new NoFill() };
        shape.Format.Effects = EffectList.Empty;
        return shape;
    }

    private static void SetThemeFonts(Presentation presentation, string family)
    {
        presentation.Masters[0].Theme.Fonts.Major.Latin = new ThemeFont(family);
        presentation.Masters[0].Theme.Fonts.Minor.Latin = new ThemeFont(family);
    }

    private static byte[] Noise(int size)
    {
        using var image = RasterImage.Create(size, size, PixelFormat.Rgba32);
        uint state = 7;
        for (int y = 0; y < size; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < row.Length; x++)
            {
                state = (state * 1_103_515_245) + 12_345;
                row[x] = x % 4 == 3 ? (byte)255 : (byte)(state >> 16);
            }
        }

        using var file = new MemoryStream();
        image.Encode(file, new PngEncoderOptions());
        return file.ToArray();
    }
}
