// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>
/// The light rig of a 3D scene (<c>a:lightRig</c>, FR-FMT-182, SR-FMT-102): a rig type, the direction it lights from and an
/// optional rotation.
/// </summary>
/// <remarks>
/// <para>
/// A <see langword="null"/> <see cref="Rotation"/> means the file has no <c>a:rot</c> child. <see cref="LightRigType.Unknown"/>
/// and <see cref="LightRigDirection.Unknown"/> mean the file has a token that is not in the schema; then
/// <see cref="RawRigToken"/> or <see cref="RawDirectionToken"/> holds that token so that it is written back. For a known value the
/// raw token is <see langword="null"/>. Two rigs are equal when all five members are equal.
/// </para>
/// </remarks>
/// <param name="Rig">The rig type (<c>rig</c>), or <see cref="LightRigType.Unknown"/> for a token that is not in the schema.</param>
/// <param name="Direction">The direction (<c>dir</c>), or <see cref="LightRigDirection.Unknown"/> for a token that is not in the schema.</param>
/// <param name="Rotation">The declared rotation (<c>a:rot</c>), or <see langword="null"/> when absent.</param>
/// <param name="RawRigToken">The token of an unrecognized rig type, kept for write-back; <see langword="null"/> when the rig type is known.</param>
/// <param name="RawDirectionToken">The token of an unrecognized direction, kept for write-back; <see langword="null"/> when the direction is known.</param>
public sealed record LightRig3D(
    LightRigType Rig,
    LightRigDirection Direction,
    Rotation3D? Rotation,
    string? RawRigToken = null,
    string? RawDirectionToken = null);
