// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

/// <summary>
/// The named quick 3D presets (FR-FMT-189): bevels that are seen from the front, views that turn a flat shape, and solid shapes. Each preset has a <see cref="Scene3D"/>, and those that change the
/// surface of the shape have a <see cref="Shape3D"/> too. The names and values are team-authored.
/// </summary>
/// <remarks>Maps to the scene and the shape properties of DrawingML (<c>a:scene3d</c>, <c>a:sp3d</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public static class QuickThreeDPresets
{
    private static Table? s_table;

    /// <summary>Gets the names, in a fixed order.</summary>
    /// <remarks>Part of the mapping of the 3D properties of DrawingML (<c>a:scene3d</c>, <c>a:sp3d</c>) (ECMA-376 Part 1).</remarks>
    public static IReadOnlyList<string> Names => Presets.Names;

    private static Table Presets => LazyInitializer.EnsureInitialized(ref s_table, static () => new Table(Create()));

    /// <summary>Gets the 3D properties of a preset.</summary>
    /// <param name="name">A name of <see cref="Names"/>.</param>
    /// <param name="scene">The camera and the light, or <see langword="null"/> when there is no such preset.</param>
    /// <param name="shape">The bevels, the extrusion, the contour and the material, or <see langword="null"/> when the preset only turns the shape or there is no such preset.</param>
    /// <returns><see langword="true"/> when there is such a preset.</returns>
    /// <remarks>Part of the mapping of the 3D properties of DrawingML (<c>a:scene3d</c>, <c>a:sp3d</c>) (ECMA-376 Part 1).</remarks>
    public static bool TryGet(string name, [NotNullWhen(true)] out Scene3D? scene, out Shape3D? shape)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!Presets.Lookup.TryGetValue(name, out Preset? preset))
        {
            scene = null;
            shape = null;
            return false;
        }

        scene = preset.Scene;
        shape = preset.Shape;
        return true;
    }

    private static Preset[] Create()
    {
        var edge = ColorSpec.FromScheme(SchemeColor.Background1);
        return
        [
            // Seen from the front: the surface changes and the outline stays.
            new("softBevel", Front(LightRigType.Soft, LightRigDirection.Top), Solid(PresetMaterial.Matte, Bevel(BevelPreset.SoftRound, 5, 3))),
            new("crispBevel", Front(LightRigType.ThreePoint, LightRigDirection.TopLeft), Solid(PresetMaterial.Plastic, Bevel(BevelPreset.Angle, 3, 3))),
            new("pillow", Front(LightRigType.BrightRoom, LightRigDirection.Top), Solid(PresetMaterial.Plastic, Bevel(BevelPreset.Convex, 14, 7))),
            new("pressedInset", Front(LightRigType.Balanced, LightRigDirection.TopLeft), Solid(PresetMaterial.Matte, Bevel(BevelPreset.RelaxedInset, 6, 4))),
            new("metalPlate", Front(LightRigType.Contrasting, LightRigDirection.TopRight), Solid(PresetMaterial.Metal, Bevel(BevelPreset.HardEdge, 4, 2)) with { ContourWidth = Length.FromPoints(0.75), ContourColor = edge }),
            new("glassTile", Front(LightRigType.Flood, LightRigDirection.TopLeft), Solid(PresetMaterial.Clear, Bevel(BevelPreset.Circle, 7, 5))),

            // Turned: only the view changes, so these go with groups too.
            new("isometricLeft", View(PresetCamera.IsometricLeftDown, LightRigDirection.TopRight), null),
            new("isometricRight", View(PresetCamera.IsometricRightUp, LightRigDirection.TopLeft), null),
            new("isometricFloor", View(PresetCamera.IsometricTopUp, LightRigDirection.Top), null),
            new("perspectiveTilt", View(PresetCamera.PerspectiveFront, LightRigDirection.Top, 40, Turn(310, 0, 0)), null),
            new("perspectiveLeft", View(PresetCamera.PerspectiveFront, LightRigDirection.TopRight, 55, Turn(0, 28, 0)), null),
            new("perspectiveRight", View(PresetCamera.PerspectiveFront, LightRigDirection.TopLeft, 55, Turn(0, 332, 0)), null),

            // Turned and solid.
            new("isometricBlock", View(PresetCamera.IsometricOffAxis1Left, LightRigDirection.TopRight), Solid(PresetMaterial.Matte, null) with { ExtrusionHeight = Length.FromPoints(28) }),
            new("obliqueBlock", View(PresetCamera.ObliqueTopRight, LightRigDirection.TopLeft), Solid(PresetMaterial.WarmMatte, null) with { ExtrusionHeight = Length.FromPoints(36) }),
            new("raisedCard", View(PresetCamera.PerspectiveFront, LightRigDirection.TopLeft, 35, Turn(340, 20, 0)), Solid(PresetMaterial.SoftEdge, Bevel(BevelPreset.Circle, 2, 2)) with { ExtrusionHeight = Length.FromPoints(6), Z = Length.FromPoints(10) }),
        ];
    }

    private static Scene3D Front(LightRigType rig, LightRigDirection direction)
    {
        return new Scene3D(new Camera3D(PresetCamera.OrthographicFront, null, null, null), new LightRig3D(rig, direction, null), null);
    }

    private static Scene3D View(PresetCamera camera, LightRigDirection direction, int? fieldOfView = null, Rotation3D? rotation = null)
    {
        Angle? field = fieldOfView is { } degrees ? Angle.FromDegrees(degrees) : null;
        return new Scene3D(new Camera3D(camera, field, null, rotation), new LightRig3D(LightRigType.Balanced, direction, null), null);
    }

    private static Rotation3D Turn(int latitude, int longitude, int revolution)
    {
        return new Rotation3D(Angle.FromDegrees(latitude), Angle.FromDegrees(longitude), Angle.FromDegrees(revolution));
    }

    private static Shape3D Solid(PresetMaterial material, Bevel3D? top)
    {
        return new Shape3D(null, null, null, material, top, null, null, null);
    }

    private static Bevel3D Bevel(BevelPreset preset, int width, int height)
    {
        return new Bevel3D(Length.FromPoints(width), Length.FromPoints(height), preset);
    }

    private sealed record Preset(string Name, Scene3D Scene, Shape3D? Shape);

    private sealed class Table(Preset[] presets)
    {
        public IReadOnlyList<string> Names { get; } = [.. presets.Select(static preset => preset.Name)];

        public FrozenDictionary<string, Preset> Lookup { get; } = presets.ToFrozenDictionary(static preset => preset.Name, StringComparer.Ordinal);
    }
}
