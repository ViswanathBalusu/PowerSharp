// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// The definitions of the 62 camera presets (FR-FMT-185): rotation, kind of projection and default field of view, authored by the
/// PowerSharp team from measurements of renders of a team-made deck.
/// </summary>
/// <remarks>
/// <para>
/// Coordinates are those of the shape: the origin is the centre of its bounding box, x points right, y points down and z points at
/// the viewer. With latitude a, longitude b and revolution c a point is first turned by the longitude (<c>x' = x cos b - z sin b</c>,
/// <c>z' = x sin b + z cos b</c>), then by the latitude (<c>y' = y cos a + z sin a</c>, <c>z' = z cos a - y sin a</c>), then by the
/// revolution (<c>x' = x cos c + y sin c</c>, <c>y' = y cos c - x sin c</c>, counterclockwise on screen). The projection follows:
/// </para>
/// <list type="bullet">
/// <item><description><see cref="CameraProjection.Orthographic"/>: the point is drawn at (x, y).</description></item>
/// <item><description><see cref="CameraProjection.Oblique"/>: the point is drawn at (x, y) - z * <see cref="CameraPresetDefinition.DepthScale"/> * s,
/// where s is the unit vector along (<see cref="CameraPresetDefinition.SideX"/>, <see cref="CameraPresetDefinition.SideY"/>).</description></item>
/// <item><description><see cref="CameraProjection.Perspective"/>: the point is drawn at e + ((x, y) - e) * d / (d - z), with the eye distance
/// d = <see cref="EyeDistanceScale"/> / tan(field of view / 2). The eye e is the shape centre, except that the legacy perspective presets
/// place it <see cref="LegacyEyeMargin"/> beyond the edge of the shape on the side they are named after.</description></item>
/// </list>
/// <para><see cref="PresetCamera.Unknown"/> (a token that is not in the schema) resolves like <see cref="PresetCamera.OrthographicFront"/>.</para>
/// </remarks>
public static class CameraPresets
{
    // Method (T10.04.04). The deck camera-presets.pptx (written by tools/corpus-decks/GenerateCameraPresetDeck.cs) shows for every
    // preset a picture of 35 discs on a 280 x 200 pt rectangle, once in the plane z = 0 and once raised to z = 60 pt. PowerPoint 16.0
    // build 20625 (32-bit, Office Home & Business 2019 retail) exported its slides at 1920 x 1080 pixels, 2 pixels to the point.
    //
    // - Rotations and fields of view were read from PowerPoint's object model for the preset and rounded to 0.001 degrees, then
    //   confirmed against renders: angles fitted to the disc centres differ by at most 0.14 degrees, fields of view by at most 0.7.
    //   The field of view of a parallel camera has no visible effect; 45 degrees is stored for all of them.
    // - The kind of projection, the oblique shifts, the eye distance and the legacy eye position were fitted to the renders.
    //   Measured shifts per unit of depth were 0.495 to 0.503 (legacy) and 0.298 to 0.301 (oblique), stored as 0.5 and 0.3.
    // - The eye distance scale was measured as 453.9 +- 1.7 pt for shapes from 60 x 40 to 900 x 500 pt and for two slide sizes; it does
    //   not depend on either. It is stored as 16 cm (453.54 pt), a round length within the error: that choice is an assumption.
    // - The legacy eye margin was measured as 98.6 to 98.9 +- 0.4 pt and is stored as 1,250,000 EMU (98.43 pt), the default viewpoint
    //   offset of [MS-ODRAW], which is within the error: that choice is an assumption too.
    //
    // The two numbers behind each preset are the residuals in points, root mean square and largest, between the 2 x 35 disc centres
    // measured in the render of the deck and those computed from the values stored here, with nothing fitted. One pixel of the
    // render is 0.5 pt; most of the residual is the snapping of the picture to whole pixels.
    private static readonly CameraPresetDefinition[] s_definitions =
    [
        Oblique(-1, -1, 0.5),                            // LegacyObliqueTopLeft: 0.24, 0.46
        Oblique(0, -1, 0.5),                             // LegacyObliqueTop: 0.23, 0.42
        Oblique(1, -1, 0.5),                             // LegacyObliqueTopRight: 0.25, 0.46
        Oblique(-1, 0, 0.5),                             // LegacyObliqueLeft: 0.20, 0.45
        Orthographic(0, 0, 0),                           // LegacyObliqueFront: 0.14, 0.40
        Oblique(1, 0, 0.5),                              // LegacyObliqueRight: 0.20, 0.42
        Oblique(-1, 1, 0.5),                             // LegacyObliqueBottomLeft: 0.25, 0.46
        Oblique(0, 1, 0.5),                              // LegacyObliqueBottom: 0.19, 0.41
        Oblique(1, 1, 0.5),                              // LegacyObliqueBottomRight: 0.25, 0.46
        LegacyPerspective(-1, -1),                       // LegacyPerspectiveTopLeft: 0.14, 0.35
        LegacyPerspective(0, -1),                        // LegacyPerspectiveTop: 0.14, 0.28
        LegacyPerspective(1, -1),                        // LegacyPerspectiveTopRight: 0.14, 0.35
        LegacyPerspective(-1, 0),                        // LegacyPerspectiveLeft: 0.19, 0.39
        LegacyPerspective(0, 0),                         // LegacyPerspectiveFront: 0.19, 0.39
        LegacyPerspective(1, 0),                         // LegacyPerspectiveRight: 0.19, 0.39
        LegacyPerspective(-1, 1),                        // LegacyPerspectiveBottomLeft: 0.14, 0.35
        LegacyPerspective(0, 1),                         // LegacyPerspectiveBottom: 0.14, 0.28
        LegacyPerspective(1, 1),                         // LegacyPerspectiveBottomRight: 0.14, 0.35
        Orthographic(0, 0, 0),                           // OrthographicFront: 0.14, 0.40
        Orthographic(324.604, 314.719, 60.162),          // IsometricTopUp: 0.09, 0.24
        Orthographic(324.604, 45.281, 299.838),          // IsometricTopDown: 0.09, 0.25
        Orthographic(35.396, 45.281, 60.162),            // IsometricBottomUp: 0.09, 0.25
        Orthographic(35.396, 314.719, 299.838),          // IsometricBottomDown: 0.09, 0.25
        Orthographic(325, 45, 0),                        // IsometricLeftUp: 0.11, 0.40
        Orthographic(35, 45, 0),                         // IsometricLeftDown: 0.11, 0.41
        Orthographic(35, 315, 0),                        // IsometricRightUp: 0.11, 0.40
        Orthographic(325, 315, 0),                       // IsometricRightDown: 0.11, 0.40
        Orthographic(18, 64, 0),                         // IsometricOffAxis1Left: 0.12, 0.34
        Orthographic(18, 334, 0),                        // IsometricOffAxis1Right: 0.17, 0.35
        Orthographic(301.262, 306.546, 57.643),          // IsometricOffAxis1Top: 0.12, 0.29
        Orthographic(18, 26, 0),                         // IsometricOffAxis2Left: 0.17, 0.35
        Orthographic(18, 296, 0),                        // IsometricOffAxis2Right: 0.12, 0.34
        Orthographic(301.262, 53.454, 302.357),          // IsometricOffAxis2Top: 0.12, 0.28
        Orthographic(342, 64, 0),                        // IsometricOffAxis3Left: 0.12, 0.34
        Orthographic(342, 334, 0),                       // IsometricOffAxis3Right: 0.17, 0.35
        Orthographic(58.738, 306.546, 302.357),          // IsometricOffAxis3Bottom: 0.12, 0.28
        Orthographic(342, 26, 0),                        // IsometricOffAxis4Left: 0.17, 0.35
        Orthographic(342, 296, 0),                       // IsometricOffAxis4Right: 0.12, 0.34
        Orthographic(58.738, 53.454, 57.643),            // IsometricOffAxis4Bottom: 0.12, 0.28
        Oblique(-1, -1, 0.3),                            // ObliqueTopLeft: 0.26, 0.46
        Oblique(0, -1, 0.3),                             // ObliqueTop: 0.19, 0.45
        Oblique(1, -1, 0.3),                             // ObliqueTopRight: 0.24, 0.46
        Oblique(-1, 0, 0.3),                             // ObliqueLeft: 0.24, 0.46
        Oblique(1, 0, 0.3),                              // ObliqueRight: 0.24, 0.46
        Oblique(-1, 1, 0.3),                             // ObliqueBottomLeft: 0.26, 0.46
        Oblique(0, 1, 0.3),                              // ObliqueBottom: 0.19, 0.45
        Oblique(1, 1, 0.3),                              // ObliqueBottomRight: 0.24, 0.46
        Perspective(0, 0, 0, 45),                        // PerspectiveFront: 0.14, 0.32
        Perspective(0, 20, 0, 45),                       // PerspectiveLeft: 0.14, 0.41
        Perspective(0, 340, 0, 45),                      // PerspectiveRight: 0.14, 0.41
        Perspective(340, 0, 0, 45),                      // PerspectiveAbove: 0.11, 0.30
        Perspective(20, 0, 0, 45),                       // PerspectiveBelow: 0.11, 0.30
        Perspective(39.306, 14.338, 341.124, 45),        // PerspectiveAboveLeftFacing: 0.18, 0.45
        Perspective(39.306, 345.662, 18.876, 45),        // PerspectiveAboveRightFacing: 0.18, 0.45
        Perspective(10.396, 43.939, 356.446, 45),        // PerspectiveContrastingLeftFacing: 0.17, 0.40
        Perspective(10.396, 316.061, 3.554, 45),         // PerspectiveContrastingRightFacing: 0.17, 0.41
        Perspective(348.984, 14.293, 2.627, 45),         // PerspectiveHeroicLeftFacing: 0.19, 0.39
        Perspective(348.984, 345.707, 357.373, 45),      // PerspectiveHeroicRightFacing: 0.19, 0.39
        Perspective(8.122, 34.461, 357.091, 80),         // PerspectiveHeroicExtremeLeftFacing: 0.11, 0.35
        Perspective(8.122, 325.539, 2.909, 80),          // PerspectiveHeroicExtremeRightFacing: 0.11, 0.34
        Perspective(309.56, 0, 0, 45),                   // PerspectiveRelaxed: 0.08, 0.19
        Perspective(324.844, 0, 0, 45),                  // PerspectiveRelaxedModerately: 0.17, 0.36
    ];

    /// <summary>
    /// Gets the length that fixes the eye distance of a perspective camera: the distance is this length divided by the tangent of half
    /// the field of view, whatever the size of the shape and of the slide.
    /// </summary>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public static Length EyeDistanceScale { get; } = new(5_760_000);

    /// <summary>Gets how far beyond the edge of the shape the eye of a legacy perspective preset lies, on the side the preset is named after.</summary>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public static Length LegacyEyeMargin { get; } = new(1_250_000);

    /// <summary>Gets the number of presets in the table, 62; <see cref="PresetCamera.Unknown"/> is not one of them.</summary>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public static int Count => s_definitions.Length;

    /// <summary>Gets the definition of a preset.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns>The definition; that of <see cref="PresetCamera.OrthographicFront"/> for <see cref="PresetCamera.Unknown"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is not a defined member of <see cref="PresetCamera"/>.</exception>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public static CameraPresetDefinition Get(PresetCamera preset)
    {
        LineValidation.RequireDefined(preset, nameof(preset));
        return s_definitions[(int)(preset == PresetCamera.Unknown ? PresetCamera.OrthographicFront : preset)];
    }

    private static CameraPresetDefinition Orthographic(double latitude, double longitude, double revolution)
    {
        return new CameraPresetDefinition(Turn(latitude, longitude, revolution), CameraProjection.Orthographic, Angle.FromDegrees(45), 0, 0, 0);
    }

    private static CameraPresetDefinition Oblique(int sideX, int sideY, double depthScale)
    {
        return new CameraPresetDefinition(default, CameraProjection.Oblique, Angle.FromDegrees(45), sideX, sideY, depthScale);
    }

    private static CameraPresetDefinition LegacyPerspective(int sideX, int sideY)
    {
        return new CameraPresetDefinition(default, CameraProjection.Perspective, Angle.FromDegrees(65), sideX, sideY, 0);
    }

    private static CameraPresetDefinition Perspective(double latitude, double longitude, double revolution, double fieldOfView)
    {
        return new CameraPresetDefinition(Turn(latitude, longitude, revolution), CameraProjection.Perspective, Angle.FromDegrees(fieldOfView), 0, 0, 0);
    }

    private static Rotation3D Turn(double latitude, double longitude, double revolution)
    {
        return new Rotation3D(Angle.FromDegrees(latitude), Angle.FromDegrees(longitude), Angle.FromDegrees(revolution));
    }
}
