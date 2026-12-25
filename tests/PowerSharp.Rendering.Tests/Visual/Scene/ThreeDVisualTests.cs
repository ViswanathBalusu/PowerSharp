// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Fonts;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Scene;

/// <summary>
/// The approximations of 3D shapes (T24.06.08): a flat and an extruded shape below the cameras of every family, depth and contour, every bevel on an extruded shape, and 3D text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SCN-009")]
[Requirement("FR-SCN-185")]
[Requirement("FR-SCN-186")]
[Requirement("FR-SCN-187")]
[Requirement("FR-SCN-146")]
public sealed class ThreeDVisualTests
{
    internal static readonly VisualFixture Fixture = new("3d-shapes", "Scene", CreateDeck, 0.85) { Scope = ScoreScope.Shape, Margin = 30 };

    // Two or more of each family: isometric, isometric off axis, oblique, perspective, and the three legacy ones.
    private static readonly PresetCamera[] s_cameras =
    [
        PresetCamera.OrthographicFront, PresetCamera.IsometricTopUp, PresetCamera.IsometricLeftDown, PresetCamera.IsometricRightUp, PresetCamera.IsometricOffAxis1Left, PresetCamera.IsometricOffAxis2Top,
        PresetCamera.ObliqueTopLeft, PresetCamera.ObliqueBottomRight, PresetCamera.ObliqueRight, PresetCamera.LegacyObliqueTopRight, PresetCamera.LegacyObliqueBottomLeft, PresetCamera.LegacyPerspectiveTopLeft,
        PresetCamera.PerspectiveFront, PresetCamera.PerspectiveLeft, PresetCamera.PerspectiveAbove, PresetCamera.PerspectiveRelaxed, PresetCamera.PerspectiveHeroicRightFacing, PresetCamera.PerspectiveContrastingLeftFacing,
    ];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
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

    /// <summary>The approximation is reported once for a page with many such shapes, and not for a page whose shapes are only turned.</summary>
    [TestMethod]
    [DataRow(1, 0)]
    [DataRow(2, 1)]
    [DataRow(3, 1)]
    [DataRow(4, 1)]
    public void TheApproximation_IsReportedOncePerPage(int page, int expected)
    {
        using Presentation deck = Fixture.Load();
        var sink = new RecordingDiagnosticsSink();
        using var session = RenderSession.Create(deck, new RenderOptions { Fonts = TestFonts.Options, Diagnostics = sink });

        _ = session.BuildPage(session.GetPages(PageSelection.AllSlides)[page - 1]);

        Assert.AreEqual(expected, sink.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS2403"));
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        Cameras(AddSlide(deck), depth: 0);
        Cameras(AddSlide(deck), depth: 24);
        Bevels(AddSlide(deck));
        Text(AddSlide(deck));
        return deck;
    }

    private static void Cameras(Slide slide, double depth)
    {
        for (int i = 0; i < s_cameras.Length; i++)
        {
            double x = 40 + (i % 6 * 152);
            double y = 30 + (i / 6 * 172);
            AddLabel(slide, x - 25, y - 18, 145, s_cameras[i].ToString(), 7.5);
            AutoShape shape = AddShape(slide, s_cameras[i].ToString(), i % 2 == 0 ? PresetShape.Rectangle : PresetShape.RoundRectangle, x, y + 22, 90, 66, Blue);
            if (depth == 0)
            {
                shape.Format.Line = Line(2);
            }

            shape.Format.Scene3D = Scene(s_cameras[i]);
            shape.Format.Shape3D = depth > 0 ? new Shape3D(null, Length.FromPoints(depth), null, PresetMaterial.Matte, null, null, Orange, null) : null;
        }
    }

    private static void Bevels(Slide slide)
    {
        BevelPreset[] presets = [.. Enum.GetValues<BevelPreset>().Where(static preset => preset != BevelPreset.Unknown)];
        for (int i = 0; i < presets.Length; i++)
        {
            double x = 40 + (i % 4 * 230);
            double y = 26 + (i / 4 * 125);
            AddLabel(slide, x, y - 16, 160, presets[i].ToString());
            AutoShape shape = AddShape(slide, "bevel " + presets[i], i % 3 == 2 ? PresetShape.Ellipse : PresetShape.RoundRectangle, x, y + 12, 130, 76, Green);
            shape.Format.Scene3D = Scene(PresetCamera.ObliqueTopRight);
            shape.Format.Shape3D = new Shape3D(null, Length.FromPoints(14), null, PresetMaterial.WarmMatte, new Bevel3D(Length.FromPoints(12), Length.FromPoints(8), presets[i]), null, null, null);
        }

        // Depth, contour and bevel together, and a hole.
        (PresetShape Preset, double Contour)[] others = [(PresetShape.Donut, 0), (PresetShape.Donut, 2), (PresetShape.Star5, 0), (PresetShape.Plus, 3)];
        for (int i = 0; i < others.Length; i++)
        {
            double x = 40 + (i * 230);
            AddLabel(slide, x, 400, 200, $"{others[i].Preset}, contour {others[i].Contour} pt");
            AutoShape shape = AddShape(slide, $"solid {i + 1} {others[i].Preset}", others[i].Preset, x, 422, 96, 96, Orange);
            shape.Format.Scene3D = Scene(i % 2 == 0 ? PresetCamera.IsometricTopUp : PresetCamera.ObliqueBottomRight);
            shape.Format.Shape3D = new Shape3D(
                null, Length.FromPoints(18), others[i].Contour > 0 ? Length.FromPoints(others[i].Contour) : null, PresetMaterial.Plastic, new Bevel3D(Length.FromPoints(5), Length.FromPoints(4), BevelPreset.Circle), null, null, others[i].Contour > 0 ? Ink : null);
        }
    }

    private static void Text(Slide slide)
    {
        (string Name, PresetCamera Camera, Shape3D Format)[] texts =
        [
            ("deep", PresetCamera.ObliqueTopRight, new Shape3D(null, Length.FromPoints(12), null, PresetMaterial.Matte, null, null, Orange, null)),
            ("isometric", PresetCamera.IsometricTopUp, new Shape3D(null, Length.FromPoints(16), null, PresetMaterial.Matte, null, null, Orange, null)),
            ("beveled", PresetCamera.OrthographicFront, new Shape3D(null, null, null, PresetMaterial.WarmMatte, new Bevel3D(Length.FromPoints(3), Length.FromPoints(3), BevelPreset.Circle), null, null, null)),
            ("outlined", PresetCamera.OrthographicFront, new Shape3D(null, null, Length.FromPoints(2), PresetMaterial.Matte, null, null, null, Orange)),
        ];
        for (int i = 0; i < texts.Length; i++)
        {
            double x = 50 + (i % 2 * 450);
            double y = 60 + (i / 2 * 250);
            AddLabel(slide, x, y - 30, 200, texts[i].Name);
            AutoShape shape = AddText(slide, "text " + texts[i].Name, x, y, 380, 130, "Depth", 88, frame: false);
            SetText(shape.TextBody!, 88, Blue);
            shape.TextBody!.Paragraphs[0].Runs.First().Properties.Bold = true;
            shape.TextBody.Properties.Scene3D = Scene(texts[i].Camera);
            shape.TextBody.Properties.Text3D = new Text3DSpec.Extruded(texts[i].Format);
        }
    }

    private static Scene3D Scene(PresetCamera camera)
    {
        return new Scene3D(new Camera3D(camera, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
    }
}
