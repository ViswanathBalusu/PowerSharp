// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Geometry;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Geometry;

/// <summary>What <c>draw:type</c> stands for (T23.06.01, FR-ODP-140, FR-ODP-141, SR-ODP-020), and the shape that comes of it.</summary>
[TestClass]
public sealed class CustomShapeTypeResolverTests
{
    private const string Triangle = "draw:enhanced-path=\"M 0 0 L 21600 0 21600 21600 Z N\"";

    private static CustomShapeResolution Resolve(string? type, params double[] modifiers)
    {
        return CustomShapeTypeResolver.Resolve(type, modifiers, Length.FromCentimeters(4), Length.FromCentimeters(2));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("SR-ODP-020")]
    public void Table_IsTotal()
    {
        Assert.HasCount(OdfPresetTable.Rows.Count, OdfPresetTable.Rows.Select(static r => r.Name).Distinct().ToArray());
        foreach (OdfPresetRow row in OdfPresetTable.Rows)
        {
            Assert.IsTrue(row.Preset is null ^ row.Warp is null, row.Name + " is a shape or a warp");
            Assert.AreEqual(row.Name.StartsWith("fontwork-", StringComparison.Ordinal), row.Warp is not null, row.Name);
            CustomShapeResolution resolution = Resolve(row.Name);
            Assert.IsTrue(resolution.IsKnown, row.Name);
            Assert.AreEqual(row.Preset, resolution.Preset?.Preset, row.Name);
            Assert.AreEqual(row.IsExact, resolution.IsExact, row.Name);

            // Every guide is one that the preset has.
            if (resolution.Preset is { } preset)
            {
                string[] names = [.. preset.DescribeAdjustments().Select(static a => a.Name)];
                Assert.IsTrue(preset.Adjustments.All(g => names.Contains(g.Name)), row.Name);
            }
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-140")]
    [DataRow("rectangle", PresetShape.Rectangle)]
    [DataRow("ellipse", PresetShape.Ellipse)]
    [DataRow("isosceles-triangle", PresetShape.Triangle)]
    [DataRow("star5", PresetShape.Star5)]
    [DataRow("flowchart-decision", PresetShape.FlowChartDecision)]
    [DataRow("mso-spt4", PresetShape.Diamond)]
    [DataRow("ooxml-gear6", PresetShape.Gear6)]
    public void Type_NamesAPreset(string type, PresetShape expected)
    {
        Assert.AreEqual(expected, Resolve(type).Preset!.Preset);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-140")]
    public void OoxmlModifiers_AreTheAdjustValuesInOrder()
    {
        PresetGeometry arrow = Resolve("ooxml-rightArrow", 40_000, 60_000.4, 7).Preset!;
        Assert.AreEqual(40_000, arrow.GetAdjustment("adj1"));
        Assert.AreEqual(60_000, arrow.GetAdjustment("adj2"));
        Assert.HasCount(2, arrow.Adjustments);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-140")]
    public void BinaryModifiers_CountIn21600ths()
    {
        // 3,600 of 21,600 is a sixth of the shorter side; the preset counts in 100,000ths.
        Assert.AreEqual(16_667, Resolve("round-rectangle", 3600).Preset!.GetAdjustment("adj"));
        Assert.AreEqual(16_667, Resolve("mso-spt2", 3600).Preset!.GetAdjustment("adj"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-140")]
    [DataRow(null, true)]
    [DataRow("", true)]
    [DataRow("non-primitive", true)]
    [DataRow("ooxml-non-primitive", true)]
    [DataRow("ooxml-noSuchShape", false)]
    [DataRow("mso-spt9999", false)]
    [DataRow("mso-spt-1", false)]
    [DataRow("col-60da8460", false)]
    [DataRow("Rectangle", false)]
    public void OtherTypes_UseThePath(string? type, bool known)
    {
        CustomShapeResolution resolution = Resolve(type);
        Assert.IsNull(resolution.Preset);
        Assert.IsNull(resolution.Warp);
        Assert.AreEqual(known, resolution.IsKnown);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-141")]
    public void ExactPreset_IsAPreset_EvenWithAPath()
    {
        using var run = new OdfReadRun();
        AutoShape shape = EnhancedGeometryRun.Read(run, EnhancedGeometryRun.Shape("draw:type=\"rectangle\" " + Triangle));
        Assert.AreEqual(PresetShape.Rectangle, ((PresetGeometry)shape.Geometry!).Preset);
        Assert.AreEqual(0, run.ShapeCodes.Length);
        Assert.IsEmpty(shape.Preserved);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-141")]
    public void ApproximatePreset_UsesThePath_AndKeepsTheName()
    {
        OdfPresetRow row = OdfPresetTable.Rows.First(static r => !r.IsExact);
        using var run = new OdfReadRun();
        AutoShape shape = EnhancedGeometryRun.Read(run, EnhancedGeometryRun.Shape("draw:type=\"" + row.Name + "\" " + Triangle));
        Assert.IsInstanceOfType<CustomGeometry>(shape.Geometry);
        EnhancedGeometryRun.AreSame([(0, 0), (1, 0), (1, 1), (0, 0)], EnhancedGeometryRun.Flatten(shape), 1e-6);
        Assert.AreEqual("PS2305", string.Join(' ', run.ShapeCodes), "only the kept element is reported");
        Assert.Contains(row.Name, EnhancedGeometryRun.Preserved(shape));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-141")]
    public void ApproximatePreset_WithoutAPath_IsThePreset()
    {
        OdfPresetRow row = OdfPresetTable.Rows.First(static r => !r.IsExact);
        using var run = new OdfReadRun();
        AutoShape shape = EnhancedGeometryRun.Read(run, EnhancedGeometryRun.Shape("draw:type=\"" + row.Name + "\""));
        Assert.AreEqual(row.Preset, ((PresetGeometry)shape.Geometry!).Preset);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-141")]
    public void UnknownType_UsesThePath_KeepsTheName_AndIsReported()
    {
        using var run = new OdfReadRun();
        AutoShape shape = EnhancedGeometryRun.Read(run, EnhancedGeometryRun.Shape("draw:type=\"col-60da8460\" " + Triangle));
        Assert.IsInstanceOfType<CustomGeometry>(shape.Geometry);
        Assert.AreEqual(1, run.Count("PS2313"));
        Assert.Contains("col-60da8460", EnhancedGeometryRun.Preserved(shape));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-141")]
    public void ShapeWithoutGeometry_IsARectangle()
    {
        using var run = new OdfReadRun();
        AutoShape shape = EnhancedGeometryRun.Read(run, "<draw:custom-shape svg:x=\"1cm\" svg:y=\"2cm\" svg:width=\"4cm\" svg:height=\"2cm\"><text:p>Hello</text:p></draw:custom-shape>");
        Assert.AreEqual(PresetShape.Rectangle, ((PresetGeometry)shape.Geometry!).Preset);
        Assert.AreEqual("Hello", OdfReadRun.Text(shape));
    }
}
