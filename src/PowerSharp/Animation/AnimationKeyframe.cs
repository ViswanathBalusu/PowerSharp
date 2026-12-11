// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>
/// One keyframe of an animate behavior (<c>p:tav</c>, <c>CT_TLTimeAnimateValue</c>, spec 20 section 3.5, FR-ANI-063, SR-ANI-063): a
/// position in the simple duration, the value there and, for the formula calculation mode, the formula that gives the value.
/// </summary>
/// <remarks>
/// The keyframe is immutable and compares by value. The order of the keyframes of a behavior is enforced by <see cref="KeyframeList"/>,
/// not by the keyframe. The formula is kept as the file has it; <see cref="Formulas.AnimationFormula.Parse(string)"/> reads it when
/// the engine needs it.
/// </remarks>
/// <param name="Time">The position as a fraction of the simple duration, or indefinite, which holds the value of the previous keyframe (FR-ANI-413).</param>
/// <param name="Value">The value at <paramref name="Time"/> (<c>p:val</c>), or <see langword="null"/> when the keyframe has none.</param>
/// <param name="Formula">The raw text of the formula (<c>fmla</c>), or <see langword="null"/> when the attribute is absent.</param>
public sealed record AnimationKeyframe(KeyTime Time, AnimVariant? Value = null, string? Formula = null);
