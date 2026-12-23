// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>What the series of a 3D group share.</summary>
/// <param name="IsHorizontal">Whether bars run from left to right.</param>
/// <param name="GapWidth">The space between two categories in percent of a bar.</param>
/// <param name="GapDepth">The space between two rows in percent of a bar.</param>
/// <param name="HasRows">Whether the series stand one behind the other.</param>
/// <param name="Shape">The shape of the bars.</param>
/// <param name="IsWireframe">Whether a surface is drawn as lines.</param>
internal sealed record ThreeDGroupOptions(bool IsHorizontal = false, int GapWidth = 150, int GapDepth = 150, bool HasRows = true, BarShape Shape = BarShape.Box, bool IsWireframe = false);
