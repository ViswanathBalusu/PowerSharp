// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Formatting;

/// <summary>Hatches (T23.07.03, FR-ODP-165, table 5.5 of spec 23).</summary>
[TestClass]
public sealed class HatchMapperTests
{
    private static AutoShape Read(OdfReadRun run, string hatch, string more = "")
    {
        return OdfFormatRun.Read(
            run, "draw:fill=\"hatch\" draw:fill-hatch-name=\"h\" " + more, "<draw:hatch draw:name=\"h\" draw:color=\"#ff0000\" " + hatch + "/>");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-165")]
    [DataRow("single", "0deg", "0.1mm", PresetPattern.DarkHorizontal)]
    [DataRow("single", "0deg", "0.5mm", PresetPattern.Horizontal)]
    [DataRow("single", "0deg", "0.51mm", PresetPattern.LightHorizontal)]
    [DataRow("single", "45deg", "0.1mm", PresetPattern.DarkUpwardDiagonal)]
    [DataRow("single", "45deg", "0.3mm", PresetPattern.UpwardDiagonal)]
    [DataRow("single", "45deg", "2mm", PresetPattern.LightUpwardDiagonal)]
    [DataRow("single", "90deg", "0.05mm", PresetPattern.DarkVertical)]
    [DataRow("single", "90deg", "0.11mm", PresetPattern.Vertical)]
    [DataRow("single", "90deg", "1mm", PresetPattern.LightVertical)]
    [DataRow("single", "135deg", "0.1mm", PresetPattern.DarkDownwardDiagonal)]
    [DataRow("single", "135deg", "0.5mm", PresetPattern.DownwardDiagonal)]
    [DataRow("single", "135deg", "1mm", PresetPattern.LightDownwardDiagonal)]
    [DataRow("single", "20deg", "1mm", PresetPattern.LightHorizontal)]
    [DataRow("single", "25deg", "1mm", PresetPattern.LightUpwardDiagonal)]
    [DataRow("single", "170deg", "1mm", PresetPattern.LightHorizontal)]
    [DataRow("single", "225deg", "1mm", PresetPattern.LightUpwardDiagonal)]
    [DataRow("single", "359deg", "1mm", PresetPattern.LightHorizontal)]
    [DataRow("double", "0deg", "0.1mm", PresetPattern.SmallGrid)]
    [DataRow("double", "90deg", "0.5mm", PresetPattern.Cross)]
    [DataRow("double", "0deg", "1mm", PresetPattern.LargeGrid)]
    [DataRow("double", "45deg", "1mm", PresetPattern.DiagonalCross)]
    [DataRow("triple", "0deg", "1mm", PresetPattern.DiagonalCross)]
    [DataRow("triple", "45deg", "0.1mm", PresetPattern.DiagonalCross)]
    public void Hatches_BecomeTheNearestPattern(string style, string angle, string distance, PresetPattern expected)
    {
        using var run = new OdfReadRun();
        var fill = (PatternFill)Read(run, "draw:style=\"" + style + "\" draw:rotation=\"" + angle + "\" draw:distance=\"" + distance + "\"").Format.Fill!;
        Assert.AreEqual(expected, fill.Pattern);
        Assert.AreEqual(ColorSpec.FromSrgb(new Rgb24(255, 0, 0)), fill.Foreground);
        Assert.IsNull(fill.Background);
        Assert.AreEqual("PS2305 PS2315", string.Join(' ', run.ShapeCodes), "the hatch is kept, and the pattern is an approximation");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-165")]
    [DataRow("draw:fill-hatch-solid=\"true\"", true)]
    [DataRow("draw:fill-hatch-solid=\"false\"", false)]
    public void TheColorBehindTheLines_IsThereOnlyWhenTheHatchIsSolid(string solid, bool expected)
    {
        using var run = new OdfReadRun();
        var fill = (PatternFill)Read(run, "draw:style=\"single\" draw:distance=\"1mm\"", "draw:fill-color=\"#00ff00\" " + solid).Format.Fill!;
        Assert.AreEqual(expected ? ColorSpec.FromSrgb(new Rgb24(0, 255, 0)) : null, fill.Background);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-165")]
    [Requirement("FR-ODP-171")]
    public void ARotationInTenths_IsReadForLibreOffice()
    {
        using var run = new OdfReadRun(generator: OdfGenerator.Parse("LibreOffice/26.8.0.1$Windows_X86_64 LibreOffice_project/0"));
        Assert.AreEqual(PresetPattern.LightUpwardDiagonal, ((PatternFill)Read(run, "draw:style=\"single\" draw:rotation=\"450\" draw:distance=\"1mm\"").Format.Fill!).Pattern);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-165")]
    public void TheHatch_IsKeptWithTheShape()
    {
        using var run = new OdfReadRun();
        AutoShape shape = Read(run, "draw:style=\"single\" draw:rotation=\"30deg\" draw:distance=\"1mm\"");
        Assert.IsTrue(shape.Preserved.Any(static c => c.LocalName == "hatch"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-165")]
    public void TheHatchOfAPageBackground_IsKeptWithTheSlide()
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles("<draw:hatch draw:name=\"h\" draw:style=\"double\" draw:color=\"#ff0000\" draw:distance=\"1mm\"/>", OdfReadRun.Master);
        _ = run.ReadContent(
            "<draw:page draw:name=\"p\" draw:master-page-name=\"Default\" draw:style-name=\"dp1\"/>",
            "<style:style style:name=\"dp1\" style:family=\"drawing-page\"><style:drawing-page-properties draw:fill=\"hatch\" draw:fill-hatch-name=\"h\"/></style:style>");
        Slide slide = run.Presentation.Slides[0];
        Assert.AreEqual(PresetPattern.LargeGrid, ((PatternFill)((BackgroundProperties)slide.Background.Properties!).Fill).Pattern);
        Assert.IsTrue(slide.Preserved.Any(static p => p.LocalName == "hatch"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-165")]
    public void EveryPatternOfTheTable_IsReadBackFromItsHatch()
    {
        int count = 0;
        foreach (PresetPattern pattern in Enum.GetValues<PresetPattern>())
        {
            if (HatchPatternTable.TryGetHatch(pattern, out OdfHatchStyle style, out Angle angle, out Length distance))
            {
                count++;
                Assert.AreEqual(pattern, HatchPatternTable.Find(style, angle, HatchPatternTable.DensityOf(distance)));
            }
        }

        // Twelve single hatches, three grids and the diagonal cross.
        Assert.AreEqual(16, count);
    }
}
