// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Equations;

/// <summary>
/// A manual line break in math (<c>m:brk</c>, <c>CT_ManualBreak</c> of ECMA-376 part 1 section 22.1.2.9, spec 19 section 3.3,
/// FR-MTH-006, SR-MTH-023, SR-MTH-051). It sits in the properties of a run or a box.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="AlignAt"/> is the character of the next line that is aligned with the alignment point of the line before
/// (<c>m:alnAt</c>, <c>ST_Integer255</c>), 1 to 255, or <see langword="null"/> when the attribute is absent. The property has no
/// setter, so a break is always valid and a changed one is a new value. The type has value equality.
/// </para>
/// <para>
/// A value outside the range in a file is clamped by the reader with PS1907 (SR-MTH-056); the constructor rejects it with an
/// <see cref="ArgumentOutOfRangeException"/>.
/// </para>
/// </remarks>
/// <param name="AlignAt">The character of the next line that aligns with the alignment point, 1 to 255, or <see langword="null"/> when <c>m:alnAt</c> is absent.</param>
public sealed record MathBreak(int? AlignAt)
{
    /// <summary>The smallest value of <see cref="AlignAt"/> (<c>ST_Integer255</c>).</summary>
    public const int MinimumAlignAt = 1;

    /// <summary>The largest value of <see cref="AlignAt"/> (<c>ST_Integer255</c>).</summary>
    public const int MaximumAlignAt = 255;

    /// <summary>Gets the character of the next line that is aligned with the alignment point (<c>m:alnAt</c>, 1 to 255), or <see langword="null"/> when the attribute is absent.</summary>
    public int? AlignAt { get; } = Validate(AlignAt);

    private static int? Validate(int? alignAt)
    {
        if (alignAt is { } value && (value < MinimumAlignAt || value > MaximumAlignAt))
        {
            throw new ArgumentOutOfRangeException(
                nameof(alignAt),
                value,
                "The alignment character of a manual break (m:alnAt) is " + MinimumAlignAt + " to " + MaximumAlignAt + ".");
        }

        return alignAt;
    }
}
