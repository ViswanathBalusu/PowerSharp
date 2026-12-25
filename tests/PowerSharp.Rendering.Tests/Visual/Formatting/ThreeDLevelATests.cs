// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>Bevels, contours and materials seen from the front (T10.14.04): the presets on three outlines, then contours of three widths and the materials.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-FMT-010")]
[Requirement("RR-FMT-036")]
[Requirement("RR-FMT-038")]
public sealed class ThreeDLevelATests
{
    internal static readonly VisualFixture Fixture = new("bevels", "Formatting", CreateDeck, 0.90) { Scope = ScoreScope.Shape };

    private static readonly PresetShape[] s_outlines = [PresetShape.Rectangle, PresetShape.RoundRectangle, PresetShape.Ellipse];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Pages_LookAsExpected(int page)
    {
        Fixture.AssertExpected(page);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Shapes_LookAsInPowerPoint()
    {
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        Slide bevels = AddSlide(deck);
        BevelPreset[] presets = [.. Enum.GetValues<BevelPreset>().Where(static preset => preset != BevelPreset.Unknown)];
        for (int i = 0; i < presets.Length; i++)
        {
            double y = 20 + (i / 4 * 172);
            double x = 20 + (i % 4 * 235);
            AddLabel(bevels, x, y, 200, presets[i].ToString());
            for (int outline = 0; outline < s_outlines.Length; outline++)
            {
                AutoShape shape = AddShape(bevels, $"{presets[i]} {s_outlines[outline]}", s_outlines[outline], x + (outline * 73), y + 20, 62, 110, Blue);
                shape.Format.Scene3D = Front(LightRigType.ThreePoint);
                shape.Format.Shape3D = Format(presets[i], 14, 10, 0, PresetMaterial.WarmMatte);
            }
        }

        Slide others = AddSlide(deck);
        double[] contours = [1, 3, 6];
        for (int i = 0; i < contours.Length; i++)
        {
            AddLabel(others, 20 + (i * 310), 14, 200, $"Contour of {contours[i]} pt");
            for (int outline = 0; outline < s_outlines.Length; outline++)
            {
                AutoShape shape = AddShape(others, $"contour {contours[i]} {s_outlines[outline]}", s_outlines[outline], 30 + (i * 310) + (outline * 95), 40, 72, 90, Orange);
                shape.Format.Scene3D = Front(LightRigType.ThreePoint);
                shape.Format.Shape3D = Format(outline == 1 ? BevelPreset.Circle : null, 8, 8, contours[i], PresetMaterial.Matte);
            }
        }

        PresetMaterial[] materials = [.. Enum.GetValues<PresetMaterial>().Where(static material => material is not PresetMaterial.Unknown)];
        for (int i = 0; i < materials.Length; i++)
        {
            double x = 20 + (i % 5 * 186);
            double y = 160 + (i / 5 * 124);
            AddLabel(others, x, y, 160, materials[i].ToString());
            AutoShape shape = AddShape(others, $"material {materials[i]}", PresetShape.RoundRectangle, x, y + 18, 150, 82, Green);
            shape.Format.Scene3D = Front(LightRigType.Balanced);
            shape.Format.Shape3D = Format(BevelPreset.Circle, 12, 8, 0, materials[i]);
        }

        return deck;
    }

    private static Scene3D Front(LightRigType rig)
    {
        return new Scene3D(new Camera3D(PresetCamera.OrthographicFront, null, null, null), new LightRig3D(rig, LightRigDirection.Top, null), null);
    }

    private static Shape3D Format(BevelPreset? bevel, double width, double height, double contour, PresetMaterial material)
    {
        return new Shape3D(
            null,
            null,
            contour > 0 ? Length.FromPoints(contour) : null,
            material,
            bevel is null ? null : new Bevel3D(Length.FromPoints(width), Length.FromPoints(height), bevel),
            null,
            null,
            contour > 0 ? ColorSpec.FromSrgb(0x28, 0x38, 0x80) : null);
    }
}
