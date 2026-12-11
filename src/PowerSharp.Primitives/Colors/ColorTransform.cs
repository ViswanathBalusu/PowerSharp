// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// One color transform: its kind and its value in <see cref="Ratio"/> units, <see cref="Angle"/> units or 0
/// (FR-CORE-135, FR-CORE-160). The constructor stores any value; out-of-range values are clamped only when resolved.
/// </summary>
/// <param name="Kind">The kind of transform.</param>
/// <param name="Value">The value in the units of the kind: 1/100,000 for ratios, 1/60,000 degree for angles, 0 for transforms without a value.</param>
/// <remarks>
/// INTERIM: created by T04.03.01 only because <see cref="ColorSpec"/> needs the type; T04.03.04 owns this file and
/// adds the factories, <c>RatioValue</c>, <c>AngleValue</c>, <c>HasValue</c>, <c>IsInSchemaRange</c> and <c>ElementName</c>.
/// </remarks>
public readonly record struct ColorTransform(ColorTransformKind Kind, int Value);
