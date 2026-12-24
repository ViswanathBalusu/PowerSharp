// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer.Losses;

/// <summary>What the formatting of shapes and text loses in ODF (T23.18.02, FR-ODP-401 to FR-ODP-404): one fixture for each feature, with its code and its element.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-401")]
public sealed class OdfFormattingLossTests
{
    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(255, 0, 0);
    private static readonly ColorSpec s_blue = ColorSpec.FromSrgb(0, 0, 255);

    private static GradientStop Stop(double percent, ColorSpec color)
    {
        return new GradientStop(Ratio.FromPercent(percent), color);
    }

    private static ConversionReport Preview(Action<AutoShape> change, OdfExtensions extensions = OdfExtensions.None)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromCentimeters(1), Length.FromCentimeters(1), Length.FromCentimeters(4), Length.FromCentimeters(3)), "Text");
        change(shape);
        var collector = new ConversionReportCollector();
        presentation.Save(Stream.Null, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { Extensions = extensions, ReportCollector = collector } });
        return collector.Report!;
    }

    private static void AssertLoses(string code, Action<AutoShape> change, OdfExtensions extensions = OdfExtensions.None, LossSeverity atLeast = LossSeverity.Minor)
    {
        ConversionReport plain = Preview(static _ => { }, extensions);
        ConversionReport report = Preview(change, extensions);

        Assert.IsFalse(plain.Losses.Any(loss => loss.Code == code), "without the feature: " + plain.ToJson());
        ConversionLoss? found = report.Losses.FirstOrDefault(loss => loss.Code == code);
        Assert.IsNotNull(found, report.ToJson());
        Assert.IsGreaterThanOrEqualTo((int)atLeast, (int)found.Severity);
    }

    [TestMethod]
    public void Effects_WithoutAForm_ArePS2342()
    {
        AssertLoses("PS2342", static shape => shape.Format.Effects = new EffectList(InnerShadow: new InnerShadow(s_red, Length.FromPoints(3))));
        AssertLoses("PS2342", static shape => shape.Format.Effects = new EffectList(Glow: new Glow(s_red, Length.FromPoints(3))));
        AssertLoses("PS2342", static shape => shape.Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(3))));
    }

    [TestMethod]
    public void GlowAndSoftEdge_WithTheExtensions_AreKept()
    {
        ConversionReport report = Preview(
            static shape => shape.Format.Effects = new EffectList(Glow: new Glow(s_red, Length.FromPoints(3)), SoftEdge: new SoftEdge(Length.FromPoints(3))),
            OdfExtensions.LibreOffice);

        Assert.IsFalse(report.Losses.Any(static loss => loss.Code == "PS2342"), report.ToJson());
    }

    [TestMethod]
    [Requirement("FR-ODP-402")]
    public void Gradients_ThatAreApproximated_ArePS2343()
    {
        AssertLoses("PS2343", static shape => shape.Format.Fill = Fill.LinearGradient(Angle.Zero, Stop(0, s_red), Stop(30, s_blue), Stop(100, s_red)));
    }

    [TestMethod]
    [Requirement("FR-ODP-402")]
    public void Patterns_BecomeTiles_ArePS2344()
    {
        AssertLoses("PS2344", static shape => shape.Format.Fill = Fill.Pattern(PresetPattern.Percent5, s_red, s_blue), atLeast: LossSeverity.Info);
    }

    [TestMethod]
    [Requirement("FR-ODP-403")]
    public void Lines_ThatAreApproximated_ArePS2345()
    {
        var solid = new SolidFill(s_red);
        AssertLoses("PS2345", shape => shape.Format.Line = new LineProperties(width: Length.FromPoints(6), compound: CompoundLine.Double, fill: solid));
        AssertLoses("PS2345", static shape => shape.Format.Line = new LineProperties(width: Length.FromPoints(6), fill: Fill.LinearGradient(Angle.Zero, Stop(0, s_red), Stop(100, s_blue))));
        AssertLoses("PS2345", shape => shape.Format.Line = new LineProperties(width: Length.FromPoints(6), fill: solid, dash: new CustomDash([new DashStop(Ratio.FromPercent(100), Ratio.FromPercent(100)), new DashStop(Ratio.FromPercent(300), Ratio.FromPercent(100)), new DashStop(Ratio.FromPercent(500), Ratio.FromPercent(100))])));
    }

    [TestMethod]
    [Requirement("FR-ODP-404")]
    public void Text_ThatIsApproximated_IsPS2346()
    {
        AssertLoses("PS2346", static shape => ((Run)shape.TextBody!.Paragraphs[0].Items[0]).Properties.Fill = Fill.LinearGradient(Angle.Zero, Stop(0, s_red), Stop(100, s_blue)));
        AssertLoses("PS2346", static shape => shape.TextBody!.Properties.Autofit = new Autofit.Normal(Ratio.FromPercent(70), Ratio.FromPercent(10)));
        AssertLoses("PS2346", static shape => shape.TextBody!.Properties.VerticalType = VerticalTextKind.WordArtVerticalRtl);
    }
}
