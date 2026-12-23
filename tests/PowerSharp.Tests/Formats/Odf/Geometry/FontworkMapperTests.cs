// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Geometry;

/// <summary>Fontwork (T23.06.05, FR-ODP-146): the 24 names that LibreOffice writes, and where the format of the shape goes.</summary>
[TestClass]
public sealed class FontworkMapperTests
{
    private const string Style =
        "<style:style style:name=\"g\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"solid\" draw:fill-color=\"#ff0000\" draw:stroke=\"solid\" svg:stroke-width=\"0.1cm\" svg:stroke-color=\"#0000ff\"/></style:style>";

    private static AutoShape Read(OdfReadRun run, string geometry)
    {
        return EnhancedGeometryRun.Read(
            run,
            EnhancedGeometryRun.Shape(geometry, text: "<text:p>Hello</text:p>").Replace("<draw:custom-shape ", "<draw:custom-shape draw:style-name=\"g\" ", StringComparison.Ordinal),
            Style);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-146")]
    [DataRow("plain-text", TextWarpPreset.Plain)]
    [DataRow("stop", TextWarpPreset.Stop)]
    [DataRow("triangle-up", TextWarpPreset.Triangle)]
    [DataRow("triangle-down", TextWarpPreset.TriangleInverted)]
    [DataRow("chevron-up", TextWarpPreset.Chevron)]
    [DataRow("chevron-down", TextWarpPreset.ChevronInverted)]
    [DataRow("arch-up-curve", TextWarpPreset.ArchUp)]
    [DataRow("arch-down-curve", TextWarpPreset.ArchDown)]
    [DataRow("circle-curve", TextWarpPreset.Circle)]
    [DataRow("open-circle-curve", TextWarpPreset.Button)]
    [DataRow("arch-up-pour", TextWarpPreset.ArchUpPour)]
    [DataRow("arch-down-pour", TextWarpPreset.ArchDownPour)]
    [DataRow("circle-pour", TextWarpPreset.CirclePour)]
    [DataRow("open-circle-pour", TextWarpPreset.ButtonPour)]
    [DataRow("curve-up", TextWarpPreset.CurveUp)]
    [DataRow("curve-down", TextWarpPreset.CurveDown)]
    [DataRow("wave", TextWarpPreset.Wave1)]
    [DataRow("inflate", TextWarpPreset.Inflate)]
    [DataRow("fade-right", TextWarpPreset.FadeRight)]
    [DataRow("fade-left", TextWarpPreset.FadeLeft)]
    [DataRow("fade-up", TextWarpPreset.FadeUp)]
    [DataRow("fade-down", TextWarpPreset.FadeDown)]
    [DataRow("slant-up", TextWarpPreset.SlantUp)]
    [DataRow("slant-down", TextWarpPreset.SlantDown)]
    public void EveryName_IsItsWarp(string name, TextWarpPreset expected)
    {
        using var run = new OdfReadRun();
        AutoShape shape = Read(run, "draw:type=\"fontwork-" + name + "\" draw:text-path=\"true\" draw:enhanced-path=\"M 0 0 L 21600 0 N M 0 21600 L 21600 21600 N\"");
        TextBodyProperties properties = shape.TextBody!.Properties;
        Assert.AreEqual(expected, properties.Warp!.Preset);
        Assert.IsTrue(properties.FromWordArt);
        Assert.AreEqual(TextWrapping.None, properties.Wrap);
        Assert.AreEqual(PresetShape.Rectangle, ((PresetGeometry)shape.Geometry!).Preset);
        Assert.AreEqual("PS2305", string.Join(' ', run.ShapeCodes), "only the kept element is reported");
        Assert.Contains(name, EnhancedGeometryRun.Preserved(shape));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-146")]
    public void Table_HasTheNamesOfThisTest()
    {
        Assert.AreEqual(24, OdfPresetTable.Rows.Count(static r => r.Warp is not null));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-146")]
    public void FormatOfTheShape_MovesToTheLetters()
    {
        using var run = new OdfReadRun();
        AutoShape shape = Read(run, "draw:type=\"fontwork-plain-text\" draw:text-path=\"true\" draw:text-path-same-letter-heights=\"true\"");
        RunProperties letters = shape.TextBody!.Paragraphs[0].Runs.First().Properties;
        Assert.AreEqual("FF0000", ((SolidFill)letters.Fill!).Color.Srgb.ToHex().TrimStart('#'), ignoreCase: true);
        Assert.AreEqual("0000FF", ((SolidFill)letters.Outline!.Fill!).Color.Srgb.ToHex().TrimStart('#'), ignoreCase: true);
        Assert.IsTrue(letters.NormalizeHeight);
        Assert.IsInstanceOfType<NoFill>(shape.Format.Fill);
        Assert.IsInstanceOfType<NoFill>(shape.Format.Line!.Fill);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-146")]
    public void AngleModifier_IsInDegrees()
    {
        using var run = new OdfReadRun();
        AutoShape shape = Read(run, "draw:type=\"fontwork-arch-up-curve\" draw:text-path=\"true\" draw:modifiers=\"180\"");
        Assert.AreEqual(180 * 60_000, shape.TextBody!.Properties.Warp!.Adjustments.Single().Formula.A.Literal);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-146")]
    public void FontworkName_WithoutTextPath_IsAShape()
    {
        using var run = new OdfReadRun();
        AutoShape shape = Read(run, "draw:type=\"fontwork-plain-text\" draw:enhanced-path=\"M 0 0 L 21600 0 21600 21600 Z N\"");
        Assert.IsInstanceOfType<CustomGeometry>(shape.Geometry);
        Assert.IsNull(shape.TextBody!.Properties.Warp);
        Assert.IsInstanceOfType<SolidFill>(shape.Format.Fill);
    }
}
