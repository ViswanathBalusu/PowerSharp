// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formatting;

/// <summary>
/// The 3D scene of a shape, group, text body or effect style (<c>a:scene3d</c>, FR-FMT-180, SR-FMT-100): the camera, the light
/// rig and an optional backdrop.
/// </summary>
/// <remarks>
/// The record is immutable and has value equality, so it can be shared between owners (IR-FMT-001). The camera and the light rig
/// are required by the schema and are never <see langword="null"/>; the backdrop is <see langword="null"/> when the file has no
/// <c>a:backdrop</c> child.
/// </remarks>
public sealed record Scene3D
{
    private readonly Camera3D _camera;
    private readonly LightRig3D _lightRig;

    /// <summary>Initializes a scene.</summary>
    /// <param name="camera">The camera (<c>a:camera</c>).</param>
    /// <param name="lightRig">The light rig (<c>a:lightRig</c>).</param>
    /// <param name="backdrop">The backdrop (<c>a:backdrop</c>), or <see langword="null"/> when the file declares none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="camera"/> or <paramref name="lightRig"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:scene3d</c> (ECMA-376 Part 1).</remarks>
    public Scene3D(Camera3D camera, LightRig3D lightRig, Backdrop3D? backdrop)
    {
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(lightRig);
        _camera = camera;
        _lightRig = lightRig;
        Backdrop = backdrop;
    }

    /// <summary>Gets the camera.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:scene3d</c> (ECMA-376 Part 1).</remarks>
    public Camera3D Camera
    {
        get => _camera;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _camera = value;
        }
    }

    /// <summary>Gets the light rig.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:scene3d</c> (ECMA-376 Part 1).</remarks>
    public LightRig3D LightRig
    {
        get => _lightRig;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _lightRig = value;
        }
    }

    /// <summary>Gets the backdrop, or <see langword="null"/> when the file declares none.</summary>
    /// <remarks>Part of the mapping of <c>a:scene3d</c> (ECMA-376 Part 1).</remarks>
    public Backdrop3D? Backdrop { get; init; }

    /// <summary>Deconstructs the scene into its members.</summary>
    /// <param name="camera">The camera.</param>
    /// <param name="lightRig">The light rig.</param>
    /// <param name="backdrop">The backdrop.</param>
    /// <remarks>Part of the mapping of <c>a:scene3d</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out Camera3D camera, out LightRig3D lightRig, out Backdrop3D? backdrop)
    {
        camera = _camera;
        lightRig = _lightRig;
        backdrop = Backdrop;
    }
}
