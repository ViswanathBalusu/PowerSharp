// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>The soft edge effect of a shape (<c>a:softEdge</c>, FR-FMT-125, SR-FMT-069): the edge fades out over the radius.</summary>
/// <param name="Radius">The radius of the fade (<c>rad</c>, <c>ST_PositiveCoordinate</c>, required in the schema; a file that omits it reads as 0).</param>
/// <remarks>Maps to <c>a:softEdge</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record SoftEdge(Length Radius);
