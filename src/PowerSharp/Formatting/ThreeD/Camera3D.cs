// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// The camera of a 3D scene (<c>a:camera</c>, FR-FMT-181, SR-FMT-101): a preset, an optional field of view, an optional zoom and an
/// optional rotation that overrides the preset's own orientation.
/// </summary>
/// <remarks>
/// <para>
/// Every optional member is kept as declared: a <see langword="null"/> <see cref="FieldOfView"/> means the file has no <c>fov</c>
/// attribute (the preset's own field of view applies), a <see langword="null"/> <see cref="Zoom"/> resolves to 100,000 units
/// (100 percent, SR-FMT-101) and a <see langword="null"/> <see cref="Rotation"/> means the file has no <c>a:rot</c> child.
/// </para>
/// <para>
/// <see cref="PresetCamera.Unknown"/> means the file has a <c>prst</c> token that is not in the schema; then
/// <see cref="RawPresetToken"/> holds that token so that it is written back. For a known preset <see cref="RawPresetToken"/> is
/// <see langword="null"/>. The schema ranges (a field of view from 0 to 10,800,000 units, that is 0 to 180 degrees, and a
/// non-negative zoom) are not checked here: a reader clamps declared values and reports them (spec 10 section 3.4), and the
/// record keeps what it is given. Two cameras are equal when all five members are equal.
/// </para>
/// </remarks>
/// <param name="Preset">The camera preset (<c>prst</c>), or <see cref="PresetCamera.Unknown"/> for a token that is not in the schema.</param>
/// <param name="FieldOfView">The declared field of view (<c>fov</c>, <c>ST_FOVAngle</c>), or <see langword="null"/> when absent.</param>
/// <param name="Zoom">The declared zoom (<c>zoom</c>, <c>ST_PositiveFixedPercentage</c>, 100,000 units is 100 percent), or <see langword="null"/> when absent.</param>
/// <param name="Rotation">The declared rotation (<c>a:rot</c>), or <see langword="null"/> when absent.</param>
/// <param name="RawPresetToken">The token of an unrecognized preset, kept for write-back; <see langword="null"/> when the preset is known.</param>
public sealed record Camera3D(PresetCamera Preset, Angle? FieldOfView, Ratio? Zoom, Rotation3D? Rotation, string? RawPresetToken = null);

/// <summary>
/// A rotation of the camera or of the light rig in 3D (<c>a:rot</c>, <c>CT_SphereCoords</c>, FR-FMT-181): latitude, longitude and
/// revolution as typed angles.
/// </summary>
/// <remarks>
/// The three angles are <c>ST_PositiveFixedAngle</c> values, from 0 up to 21,599,999 units of 1/60,000 degree, and are kept as
/// given. The default value is a rotation of zero in all three axes.
/// </remarks>
/// <param name="Latitude">The latitude (<c>lat</c>).</param>
/// <param name="Longitude">The longitude (<c>lon</c>).</param>
/// <param name="Revolution">The revolution around the viewing axis (<c>rev</c>).</param>
public readonly record struct Rotation3D(Angle Latitude, Angle Longitude, Angle Revolution);
