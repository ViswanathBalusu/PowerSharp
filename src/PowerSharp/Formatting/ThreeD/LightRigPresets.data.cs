// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// The shading definitions of the 27 light rigs (FR-FMT-186): ambient light and the directions and intensities of the lights, authored
/// by the PowerSharp team from measurements of renders of team-made decks.
/// </summary>
/// <remarks>
/// <para>
/// The directions are given for <see cref="LightRigDirection.Top"/>. Any other direction turns the rig clockwise on screen about the z
/// axis by <see cref="GetDirectionAngle"/>. An <c>a:rot</c> child of the rig replaces that turn: with R the rotation that
/// <see cref="CameraPresets"/> describes for its angles, a surface of normal n is lit as a surface of normal R n is lit without it. The
/// lights are fixed to the scene: a camera rotation does not move them relative to the shape.
/// </para>
/// <para><see cref="LightRigType.Unknown"/> (a token that is not in the schema) resolves like <see cref="LightRigType.ThreePoint"/>.</para>
/// </remarks>
public static class LightRigPresets
{
    // Method (T10.04.05). Decks of hemispheres (circles with a circle bevel of their own radius, so that every normal of the front
    // occurs and is known) were rendered by PowerPoint 16.0 build 20625 (32-bit, Office Home & Business 2019 retail). Rig and material
    // were separated by varying one at a time: the matte material, which adds no highlight, gives the ambient light and the diffuse
    // lights of a rig, with the rig also turned by a:rot so that light from behind shows; a black plastic surface gives its highlights.
    // Directions and intensities were fitted to the renders by least squares. Intensities are relative to the matte material, whose
    // responses are 1 by definition: only products of a rig value and a material value can be measured.
    //
    // Negative lights are fitted values, not errors: surfaces turned away from the front get darker than the ambient light with the
    // legacy flat and normal rigs and with soft. The legacy rigs of one family share their intensities, and their directions are round
    // ones such as (-1, -1, 0.2); both were chosen after the separate fits agreed to 0.01. In legacyFlat1, legacyNormal1 and legacyHarsh1
    // the two front lights have the same direction, so that only their sum was measured: how it is divided between them is estimated
    // from the other rigs of the family and from the highlight, which only the first light makes.
    //
    // The two numbers before each rig are root mean square residuals of color values from 0 to 1. The first is that of the matte
    // surfaces the diffuse values were fitted to. The second is that of balls with random colors, materials, directions and rotations
    // that were not used in any fit of diffuse values or materials, computed from these tables and those of MaterialPresets.
    private static readonly LightRigDefinition[] s_definitions =
    [
        // LegacyFlat1: 0.0062, 0.0043.
        new(
            0.585,
            Light(0, 0, 1, 0.58, 0.58),
            Light(0, 0, 1, 0.29, 0),
            Light(0, 0, -1, -0.29, 0)),

        // LegacyFlat2: 0.0049, 0.0041.
        new(
            0.585,
            Light(-1, -1, 0.2, 0.58, 0.58),
            Light(1, 0, 0.2, 0.29, 0),
            Light(-1, 0, -0.2, -0.29, 0)),

        // LegacyFlat3: 0.0050, 0.0043.
        new(
            0.585,
            Light(-1, 0, 0.2, 0.58, 0.58),
            Light(1, 0, 0.2, 0.29, 0),
            Light(-1, 0, -0.2, -0.29, 0)),

        // LegacyFlat4: 0.0050, 0.0038.
        new(
            0.585,
            Light(-1, 1, 0.2, 0.58, 0.58),
            Light(1, 0, 0.2, 0.29, 0),
            Light(-1, 0, -0.2, -0.29, 0)),

        // LegacyNormal1: 0.0056, 0.0049.
        new(
            0.326,
            Light(0, 0, 1, 0.672, 0.672),
            Light(0, 0, 1, 0.184, 0),
            Light(0, 0, -1, -0.184, 0)),

        // LegacyNormal2: 0.0048, 0.0040.
        new(
            0.326,
            Light(-1, -1, 0.2, 0.672, 0.672),
            Light(1, 0, 0.2, 0.184, 0),
            Light(-1, 0, -0.2, -0.184, 0)),

        // LegacyNormal3: 0.0049, 0.0048.
        new(
            0.326,
            Light(-1, 0, 0.2, 0.672, 0.672),
            Light(1, 0, 0.2, 0.184, 0),
            Light(-1, 0, -0.2, -0.184, 0)),

        // LegacyNormal4: 0.0050, 0.0041.
        new(
            0.326,
            Light(-1, 1, 0.2, 0.672, 0.672),
            Light(1, 0, 0.2, 0.184, 0),
            Light(-1, 0, -0.2, -0.184, 0)),

        // LegacyHarsh1: 0.0068, 0.0065.
        new(
            0.047,
            Light(0, 0, 1, 0.798, 0.798),
            Light(0, 0, 1, 0.22, 0)),

        // LegacyHarsh2: 0.0055, 0.0050.
        new(
            0.047,
            Light(-1, -1, 0.2, 0.798, 0.798),
            Light(1, 0, 0.2, 0.22, 0)),

        // LegacyHarsh3: 0.0053, 0.0050.
        new(
            0.047,
            Light(-1, 0, 0.2, 0.798, 0.798),
            Light(1, 0, 0.2, 0.22, 0)),

        // LegacyHarsh4: 0.0055, 0.0046.
        new(
            0.047,
            Light(-1, 1, 0.2, 0.798, 0.798),
            Light(1, 0, 0.2, 0.22, 0)),

        // ThreePoint: 0.0058, 0.0070.
        new(
            0,
            Light(-0.283, 0.567, -0.774, 0.989, 0.989),
            Light(-0.267, -0.648, 0.713, 1.13, 1.13),
            Light(0.253, 0.847, 0.467, 0.491, 0.491)),

        // Balanced: 0.0057, 0.0069.
        new(
            0.124,
            Light(0.762, 0.092, -0.641, 0.496, 0.496),
            Light(-0.405, 0.528, 0.747, 1.046, 1.046),
            Light(0.344, -0.938, 0.041, 0.997, 0.997)),

        // Soft: 0.0049, 0.0048. The highlight is twice as strong as the diffuse light.
        new(
            0.69,
            Light(0.247, -0.687, 0.684, 0.401, 0.801),
            Light(-0.247, 0.687, -0.684, -0.401, 0)),

        // Harsh: 0.0057, 0.0049.
        new(
            0.271,
            Light(-0.673, 0.671, 0.312, 0.878, 0.878),
            Light(-0.734, -0.594, 0.33, 0.879, 0.879)),

        // Flood: 0.0064, 0.0071.
        new(
            0.124,
            Light(-0.763, 0.57, 0.305, 1.093, 1.093),
            Light(-0.959, -0.237, 0.158, 1.094, 1.094),
            Light(0.138, -0.898, 0.418, 0.547, 0.547)),

        // Contrasting: 0.0038, 0.0057. The lights make highlights only; matte surfaces are evenly lit.
        new(
            1,
            Light(-1, 0, 0, 0, 1),
            Light(1, 0, 0, 0, 1)),

        // Morning: 0.0070, 0.0056.
        new(
            0,
            Light(0.969, -0.183, -0.167, new LightIntensity(0.894, 0.83, 0.712), new LightIntensity(0.894, 0.83, 0.712)),
            Light(-0.62, 0.668, 0.412, new LightIntensity(0.878, 0.838, 0.813), default),
            Light(-0.457, -0.27, 0.848, new LightIntensity(0.447, 0.442, 0.373), default),
            Light(-0.723, 0.664, 0.191, new LightIntensity(0.675, 0.654, 0.599), new LightIntensity(0.675, 0.654, 0.599))),

        // Sunrise: 0.0070, 0.0052.
        new(
            0,
            Light(-0.623, 0.667, 0.409, new LightIntensity(0.807, 0.696, 0.627), default),
            Light(0.969, -0.182, -0.17, new LightIntensity(1.489, 1.298, 0.975), default),
            Light(-0.457, -0.269, 0.848, new LightIntensity(0.448, 0.448, 0.361), default),
            Light(-0.724, 0.662, 0.191, new LightIntensity(0.671, 0.631, 0.524), new LightIntensity(0.671, 0.631, 0.524))),

        // Sunset: 0.0062, 0.0048.
        new(
            0,
            Light(-0.722, 0.665, 0.193, new LightIntensity(0.665, 0.14, 0.144), new LightIntensity(0.665, 0.14, 0.144)),
            Light(0.89, -0.425, -0.163, new LightIntensity(0.746, 0.675, 0.383), default),
            Light(-0.622, 0.667, 0.41, new LightIntensity(0.771, 0.633, 0.518), default),
            Light(-0.357, 0.102, 0.928, new LightIntensity(0.444, 0.433, 0.314), default)),

        // Chilly: 0.0064, 0.0057.
        new(
            0.102,
            Light(-0.722, 0.665, 0.19, new LightIntensity(0.327, 0.336, 0.342), new LightIntensity(0.327, 0.336, 0.342)),
            Light(0.8, -0.577, -0.166, new LightIntensity(0.408, 0.448, 0.479), new LightIntensity(0.408, 0.448, 0.479)),
            Light(-0.153, -0.354, 0.923, 0.447, 0),
            Light(-0.613, 0.674, 0.413, new LightIntensity(1.008, 0.999, 1.123), default)),

        // Freezing: 0.0069, 0.0066.
        new(
            0,
            Light(-0.622, 0.667, 0.41, new LightIntensity(0.642, 0.627, 0.891), default),
            Light(0.968, -0.183, -0.17, new LightIntensity(0.952, 1.169, 1.343), new LightIntensity(0.952, 1.169, 1.343)),
            Light(-0.455, -0.269, 0.849, new LightIntensity(0.359, 0.451, 0.449), default),
            Light(-0.722, 0.665, 0.189, new LightIntensity(0.522, 0.563, 0.659), new LightIntensity(0.522, 0.563, 0.659))),

        // Flat: 0.0038, 0.0141. The lights make highlights only. Their intensities are estimated: the highlights are
        // saturated, and four lights leave a residual of 0.030 on black surfaces.
        new(
            1,
            Light(-0.755, 0.642, 0.131, 0, 2.55),
            Light(-0.675, 0.665, 0.319, 0, 0.985),
            Light(0.86, 0.003, -0.51, default, new LightIntensity(2.02, 2.42, 2.73)),
            Light(-0.163, -0.954, 0.253, 0, 0.825)),

        // TwoPoint: 0.0056, 0.0052.
        new(
            0.248,
            Light(-0.405, 0.526, 0.748, 0.831, 0.831),
            Light(0.24, -0.894, 0.38, 0.292, 0.292)),

        // Glow: 0.0057, 0.0050.
        new(
            0.99,
            Light(-1, 0, 0, 0.995, 0.995),
            Light(1, 0, 0, 0.695, 0.695)),

        // BrightRoom: 0.0057, 0.0055. The last light makes highlights only, the others make none.
        new(
            1.492,
            Light(-1, 0, 0, 0.993, 0),
            Light(1, 0, 0, 0.494, 0),
            Light(0, 0, 1, -0.505, 0),
            Light(-0.185, 0.822, 0.539, 0, 1)),
    ];

    /// <summary>Gets the number of rigs in the table, 27; <see cref="LightRigType.Unknown"/> is not one of them.</summary>
    /// <remarks>Part of the mapping of ST_LightRigType (ECMA-376 Part 1).</remarks>
    public static int Count => s_definitions.Length;

    /// <summary>Gets the definition of a rig.</summary>
    /// <param name="rig">The rig.</param>
    /// <returns>The definition; that of <see cref="LightRigType.ThreePoint"/> for <see cref="LightRigType.Unknown"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rig"/> is not a defined member of <see cref="LightRigType"/>.</exception>
    /// <remarks>Part of the mapping of ST_LightRigType (ECMA-376 Part 1).</remarks>
    public static LightRigDefinition Get(LightRigType rig)
    {
        LineValidation.RequireDefined(rig, nameof(rig));
        return s_definitions[(int)(rig == LightRigType.Unknown ? LightRigType.ThreePoint : rig)];
    }

    /// <summary>
    /// Gets the angle by which a direction turns a rig, clockwise on screen from <see cref="LightRigDirection.Top"/>. The eight directions
    /// were measured with six rigs; they are multiples of 45 degrees.
    /// </summary>
    /// <param name="direction">The direction.</param>
    /// <returns>The angle, from 0 to 315 degrees; 0 for <see cref="LightRigDirection.Unknown"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="direction"/> is not a defined member of <see cref="LightRigDirection"/>.</exception>
    /// <remarks>Part of the mapping of ST_LightRigType (ECMA-376 Part 1).</remarks>
    public static Angle GetDirectionAngle(LightRigDirection direction)
    {
        LineValidation.RequireDefined(direction, nameof(direction));
        int eighths = direction switch
        {
            LightRigDirection.TopRight => 1,
            LightRigDirection.Right => 2,
            LightRigDirection.BottomRight => 3,
            LightRigDirection.Bottom => 4,
            LightRigDirection.BottomLeft => 5,
            LightRigDirection.Left => 6,
            LightRigDirection.TopLeft => 7,
            _ => 0,
        };
        return new Angle(eighths * (Angle.FullCircleUnits / 8));
    }

    private static RigLight Light(double x, double y, double z, double diffuse, double specular)
    {
        return Light(x, y, z, new LightIntensity(diffuse, diffuse, diffuse), new LightIntensity(specular, specular, specular));
    }

    private static RigLight Light(double x, double y, double z, LightIntensity diffuse, LightIntensity specular)
    {
        double length = Math.Sqrt((x * x) + (y * y) + (z * z));
        return new RigLight(x / length, y / length, z / length, diffuse, specular);
    }
}
